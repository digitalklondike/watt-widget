using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace WattWidget
{
    /// <summary>One reading. NaN means "the sensor is not available".</summary>
    public class Sample
    {
        public double CpuLoad = double.NaN, CpuTemp = double.NaN, CpuWatts = double.NaN;
        public double GpuLoad = double.NaN, GpuTemp = double.NaN, GpuWatts = double.NaN;
        public double GpuMaxWatts = double.NaN; // the card's own power limit
        public double CpuLimit = 95, GpuLimit = 87; // alarm temperatures, from Hardware
        public bool DiscreteGpu = true, Laptop;
        public double BatteryWatts = double.NaN;    // measured, when a laptop runs on its battery
        public bool Rough;                          // some of the watts had to be guessed from the load
        public bool CpuTempRough;                   // from a sensor near the processor, not inside it
        public bool CpuBusy;                        // working hard for a while, see Alerts
        public double WallWatts = double.NaN; // estimate, see PowerModel
        public double PsuLoad = double.NaN;   // 0..1 of the rated output
        public double DcWatts = double.NaN;   // what the power supply gives to the parts
        public double RamUsedGb = double.NaN, RamTotalGb = double.NaN;
        public double RamLoad { get { return RamUsedGb / RamTotalGb * 100; } }
        public Level Cpu, Gpu, Psu, Ram;      // filled in by Alerts
        public LoadedProgram CpuBy, GpuBy;    // the program that loads it most, once it gets hot
    }

    /// <summary>
    /// Wall power is calculated, not measured: ordinary power supplies report nothing to Windows.
    /// CPU and GPU watts are real readings; the rest of the PC is a constant; PSU losses follow the 80 PLUS grade.
    /// </summary>
    public static class PowerModel
    {
        const double CpuVrmEfficiency = 0.90; // the CPU sensor sits after the motherboard's converters

        static readonly double[] LoadPoints = { 0.02, 0.05, 0.10, 0.20, 0.50, 1.00 };

        static double[] Curve(string grade)
        {
            switch (grade)
            {
                case "Bronze":   return new[] { 0.62, 0.74, 0.81, 0.86, 0.89, 0.85 };
                case "Platinum": return new[] { 0.68, 0.81, 0.88, 0.92, 0.94, 0.91 };
                case "Titanium": return new[] { 0.72, 0.85, 0.90, 0.94, 0.96, 0.93 };
                default:         return new[] { 0.66, 0.79, 0.86, 0.90, 0.92, 0.89 }; // Gold
            }
        }

        public static double Efficiency(string grade, double load)
        {
            double[] c = Curve(grade);
            if (load <= LoadPoints[0]) return c[0];
            for (int i = 1; i < c.Length; i++)
                if (load <= LoadPoints[i])
                {
                    double t = (load - LoadPoints[i - 1]) / (LoadPoints[i] - LoadPoints[i - 1]);
                    return c[i - 1] + (c[i] - c[i - 1]) * t;
                }
            return c[c.Length - 1];
        }

        const double DesktopBase = 45, LaptopBase = 12, AdapterEfficiency = 0.88;

        public static void Apply(Sample s, Settings cfg)
        {
            if (!double.IsNaN(s.BatteryWatts)) { s.WallWatts = s.BatteryWatts; return; }

            double cpu = s.CpuWatts, gpu = s.GpuWatts;
            if (double.IsNaN(cpu)) { cpu = GuessCpu(s.CpuLoad, Processors.Count, s.Laptop); s.Rough = true; }
            if (!s.DiscreteGpu) gpu = 0; // built-in graphics are already part of the processor's watts
            else if (double.IsNaN(gpu)) { gpu = GuessGpu(s.GpuLoad, s.Laptop); s.Rough = true; }
            if (double.IsNaN(cpu) || double.IsNaN(gpu)) return; // nothing to go by

            double dc = cpu / CpuVrmEfficiency + gpu + (s.Laptop ? LaptopBase : DesktopBase);
            if (s.Laptop) { s.WallWatts = dc / AdapterEfficiency; return; }
            s.DcWatts = dc;
            s.PsuLoad = dc / cfg.PsuWatts;
            s.WallWatts = dc / Efficiency(cfg.PsuGrade, s.PsuLoad);
        }

        // For machines without power sensors: from idle to a typical maximum, in step with the load.
        public static double GuessCpu(double load, int threads, bool laptop)
        {
            double max = laptop ? 45 : Math.Max(65, Math.Min(200, threads * 7.5)), idle = laptop ? 4 : 15;
            return idle + (max - idle) * load / 100;
        }

        public static double GuessGpu(double load, bool laptop)
        {
            double max = laptop ? 80 : 200, idle = laptop ? 3 : 12;
            return idle + (max - idle) * load / 100;
        }
    }

    /// <summary>
    /// Asks several sources for each figure and takes the first that answers, so no single brand or program is required.
    /// </summary>
    public class SensorReader : IDisposable
    {
        public readonly Hardware Hardware = Hardware.Detect();
        readonly Pdh pdh = new Pdh();
        readonly Nvml nvml = new Nvml();
        readonly Adl adl = new Adl();
        readonly ThermalZones zones = new ThermalZones();
        GraphicsAdapter gpu;
        GpuEngines engines;
        int retryIn;
        bool enginesRead; // in this round: their load is a difference between two readings, so once is enough

        public Sample Read()
        {
            enginesRead = false;
            var s = new Sample { Laptop = Hardware.Laptop };
            pdh.Read(out s.CpuLoad, out s.CpuWatts);
            ReadGpu(s);
            Memory.Read(out s.RamUsedGb, out s.RamTotalGb);
            if (s.Laptop) s.BatteryWatts = Battery.DischargeWatts();

            Dictionary<string, double> ab = Afterburner.Read();
            double limit;
            s.CpuTemp = SharedTemperature.Read(SharedTemperature.MapName, out limit);
            if (limit >= 60 && limit <= 125) Hardware.CpuMax = limit;
            if (double.IsNaN(s.CpuTemp)) s.CpuTemp = CpuTemperature(ab);
            if (double.IsNaN(s.CpuLoad)) s.CpuLoad = Get(ab, "CPU usage");
            if (double.IsNaN(s.CpuWatts)) s.CpuWatts = Get(ab, "CPU power");
            if (double.IsNaN(s.GpuLoad)) s.GpuLoad = Get(ab, "GPU1 usage", "GPU usage");
            if (double.IsNaN(s.GpuTemp)) s.GpuTemp = Get(ab, "GPU1 temperature", "GPU temperature");
            if (double.IsNaN(s.GpuWatts)) s.GpuWatts = Get(ab, "GPU1 power", "GPU power");
            if (double.IsNaN(s.CpuTemp)) CoreTemp.Read(s, Hardware, CoreTemp.MapName);
            if (double.IsNaN(s.CpuTemp)) HwInfo.Read(s, HwInfo.MapName);

            Hardware.HasCpuTemp = !double.IsNaN(s.CpuTemp);
            if (!Hardware.HasCpuTemp)
            {
                s.CpuTemp = zones.Read(s.CpuLoad);
                s.CpuTempRough = !double.IsNaN(s.CpuTemp);
            }
            s.CpuLimit = Hardware.CpuLimit(s.CpuLoad);
            s.GpuLimit = Hardware.GpuLimit;
            return s;
        }

        void ReadGpu(Sample s)
        {
            // Right after logon the driver may not be up yet, and an update restarts it: look again every 10 readings.
            if (gpu == null && retryIn-- <= 0)
            {
                retryIn = 10;
                gpu = GraphicsAdapter.Open();
                if (gpu != null)
                {
                    Hardware.GpuName = Hardware.CleanGpu(gpu.Name);
                    Hardware.GpuMax = gpu.MaxTemp;
                    Hardware.DiscreteGpu = gpu.Discrete;
                }
            }
            s.DiscreteGpu = Hardware.DiscreteGpu;

            string name = gpu == null ? "" : gpu.Name;
            if (gpu == null || name.Contains("NVIDIA"))
            {
                nvml.Read(name, out s.GpuLoad, out s.GpuTemp, out s.GpuWatts);
                s.GpuMaxWatts = nvml.MaxWatts;
                if (!double.IsNaN(s.GpuLoad)) s.DiscreteGpu = true;
                if (double.IsNaN(Hardware.GpuMax)) Hardware.GpuMax = nvml.MaxTemp;
            }
            else if (gpu.Discrete && name.Contains("Radeon")) adl.Read(name, out s.GpuLoad, out s.GpuTemp, out s.GpuWatts);

            if (gpu == null) return;
            double temp;
            if (!gpu.Read(out temp))
            {
                gpu.Dispose();
                gpu = null;
                if (engines != null) engines.Dispose();
                engines = null;
                return;
            }
            if (double.IsNaN(s.GpuTemp)) s.GpuTemp = temp;
            if (double.IsNaN(s.GpuLoad))
            {
                if (engines == null) engines = new GpuEngines(gpu.Luid);
                s.GpuLoad = engines.Read();
                enginesRead = true;
            }
        }

        /// <summary>Load of the graphics card by process. Null at the first call, there is nothing to compare with yet. Never at the same time as Read.</summary>
        public Dictionary<int, double> GpuByProcess()
        {
            if (gpu == null) return null;
            if (engines == null) engines = new GpuEngines(gpu.Luid);
            if (!enginesRead) engines.Read();
            enginesRead = true;
            return engines.ByProcess;
        }

        static double CpuTemperature(Dictionary<string, double> ab)
        {
            double t = Get(ab, "CPU temperature");
            if (!double.IsNaN(t)) return t;
            for (int i = 1; i <= 128; i++) // no package sensor: take the hottest core
            {
                double c = Get(ab, "CPU" + i + " temperature");
                if (!double.IsNaN(c) && (double.IsNaN(t) || c > t)) t = c;
            }
            return t;
        }

        static double Get(Dictionary<string, double> d, params string[] names)
        {
            double v;
            foreach (string n in names) if (d.TryGetValue(n, out v)) return v;
            return double.NaN;
        }

        public void Dispose()
        {
            pdh.Dispose();
            zones.Dispose();
            nvml.Dispose();
            if (engines != null) engines.Dispose();
            if (gpu != null) gpu.Dispose();
        }
    }

    /// <summary>Core Temp's shared memory. It also knows the exact limit of the processor.</summary>
    public static class CoreTemp
    {
        public const string MapName = "CoreTempMappingObjectEx";

        public static void Read(Sample s, Hardware hw, string mapName)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.Read))
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    uint cores = view.ReadUInt32(1536) * Math.Max(1, view.ReadUInt32(1540)), max = view.ReadUInt32(1024);
                    bool fahrenheit = view.ReadByte(2684) != 0, belowMax = view.ReadByte(2685) != 0;
                    if (cores == 0 || cores > 256) return;
                    if (max >= 60 && max <= 125) hw.CpuMax = max;
                    double hottest = double.NaN;
                    for (int i = 0; i < cores; i++)
                    {
                        double t = view.ReadSingle(1544 + i * 4);
                        if (belowMax) t = max - t;
                        if (fahrenheit) t = (t - 32) / 1.8;
                        if (t > 0 && t < 150 && !(t <= hottest)) hottest = t;
                    }
                    s.CpuTemp = hottest;
                    if (double.IsNaN(s.CpuWatts) && view.ReadUInt32(2688) >= 2 && view.ReadByte(2687) != 0) s.CpuWatts = view.ReadSingle(3204);
                }
            }
            catch (Exception) { /* Core Temp is not running */ }
        }
    }

    /// <summary>HWiNFO's shared memory (has to be switched on in its settings).</summary>
    public static class HwInfo
    {
        public const string MapName = @"Global\HWiNFO_SENS_SM2";
        const uint Signature = 0x53695748; // 'SiWH'

        public static void Read(Sample s, string mapName)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.Read))
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    if (view.ReadUInt32(0) != Signature) return;
                    long start = view.ReadUInt32(32), size = view.ReadUInt32(36), count = view.ReadUInt32(40);
                    if (size < 316 || count > 20000) return;
                    var name = new byte[128];
                    for (long i = 0; i < count; i++)
                    {
                        long at = start + i * size;
                        if (at + size > view.Capacity) break;
                        uint type = view.ReadUInt32(at); // 1 = temperature, 5 = power
                        if (type != 1 && type != 5) continue;
                        view.ReadArray(at + 12, name, 0, name.Length);
                        string label = Encoding.ASCII.GetString(name, 0, Math.Max(0, Array.IndexOf(name, (byte)0)));
                        double value = view.ReadDouble(at + 284);
                        if (type == 1 && double.IsNaN(s.CpuTemp) && (label == "CPU Package" || label.StartsWith("CPU (Tctl")) && value > 0 && value < 150) s.CpuTemp = value;
                        if (type == 5 && double.IsNaN(s.CpuWatts) && label == "CPU Package Power" && value > 0) s.CpuWatts = value;
                    }
                }
            }
            catch (Exception) { /* HWiNFO is not running or does not share its sensors */ }
        }
    }

    /// <summary>On battery a laptop measures its whole consumption itself.</summary>
    static class Battery
    {
        [StructLayout(LayoutKind.Sequential)]
        struct State
        {
            public byte AcOnLine, Present, Charging, Discharging, Spare1, Spare2, Spare3, Tag;
            public uint MaxCapacity, Remaining;
            public int Rate;
            public uint EstimatedTime, Alert1, Alert2;
        }

        [DllImport("powrprof.dll")]
        static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out State state, uint size);

        public static double DischargeWatts()
        {
            State b;
            if (CallNtPowerInformation(5, IntPtr.Zero, 0, out b, (uint)Marshal.SizeOf(typeof(State))) != 0) return double.NaN;
            return b.Present != 0 && b.AcOnLine == 0 && b.Rate < 0 && b.Rate > -500000 ? -b.Rate / 1000.0 : double.NaN;
        }
    }

    /// <summary>A Windows performance counter with many instances, by English name, so it works on any Windows language.</summary>
    class CounterList : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);

        const uint FormatDouble = 0x200, MoreData = 0x800007D2;
        IntPtr query, counter;

        public CounterList(string path)
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            if (PdhAddEnglishCounterW(query, path, IntPtr.Zero, out counter) != 0) counter = IntPtr.Zero;
            PdhCollectQueryData(query);
        }

        /// <summary>Instance names and values, or null when this Windows does not have the counter.</summary>
        public List<KeyValuePair<string, double>> Read()
        {
            if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0) return null;
            uint size = 0, count;
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out count, IntPtr.Zero) != MoreData || size == 0) return null;
            IntPtr items = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out count, items) != 0) return null;
                var list = new List<KeyValuePair<string, double>>((int)count);
                for (int i = 0; i < count; i++) // name pointer, status, value: 24 bytes
                {
                    IntPtr at = items + i * 24;
                    if (Marshal.ReadInt32(at, 8) > 1) continue;
                    list.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(at)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(at, 16))));
                }
                return list;
            }
            finally { Marshal.FreeHGlobal(items); }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = counter = IntPtr.Zero;
        }
    }

    /// <summary>GPU load for any brand: the busiest engine of the card, the way Task Manager counts it.</summary>
    class GpuEngines : IDisposable
    {
        readonly CounterList counters;

        /// <summary>From the last reading: for each process the engine it uses most. Null when the reading before it was long ago.</summary>
        public Dictionary<int, double> ByProcess;
        DateTime lastRead;

        public GpuEngines(string luid) { counters = new CounterList(@"\GPU Engine(*" + luid + @"*)\Utilization Percentage"); }

        public double Read()
        {
            ByProcess = null;
            List<KeyValuePair<string, double>> items = counters.Read();
            if (items == null) return double.NaN;
            bool fresh = DateTime.UtcNow - lastRead < TimeSpan.FromSeconds(5);
            lastRead = DateTime.UtcNow;
            var sums = new Dictionary<string, double>();
            var byProcess = new Dictionary<int, double>();
            double busiest = 0;
            foreach (KeyValuePair<string, double> item in items)
            {
                string name = item.Key;
                int from = name.IndexOf("_eng_"), to = name.IndexOf("_engtype");
                if (from < 0 || to < from) continue;
                string engine = name.Substring(from, to - from);
                double sum, load = item.Value, most;
                sums.TryGetValue(engine, out sum);
                sums[engine] = sum += load;
                busiest = Math.Max(busiest, sum);
                int pid; // pid_1234_luid_...
                if (load <= 0 || !int.TryParse(name.Substring(4, Math.Max(0, name.IndexOf('_', 4) - 4)), out pid)) continue;
                if (!byProcess.TryGetValue(pid, out most) || load > most) byProcess[pid] = load;
            }
            if (fresh) ByProcess = byProcess;
            return Math.Min(100, busiest);
        }

        public void Dispose() { counters.Dispose(); }
    }

    /// <summary>
    /// The computer's own temperature zones, the last resort for the processor. Most laptops have real ones; many desktops
    /// have a dummy that always says 28 degrees. So a zone is believed only after it has moved, and no longer
    /// if it stays cool while the processor works hard: then it measures something else.
    /// </summary>
    public class ThermalZones : IDisposable
    {
        class Zone { public double Min = double.MaxValue, Max = double.MinValue; public int CoolAtWork; public bool Wrong; }

        const double Moved = 3, Lowest = 20, Highest = 115, WorkLoad = 70, CoolBelow = 45;
        const int Patience = 20; // readings

        readonly Dictionary<string, Zone> zones = new Dictionary<string, Zone>();
        CounterList exact, plain;

        public double Read(double cpuLoad)
        {
            if (exact == null) exact = new CounterList(@"\Thermal Zone Information(*)\High Precision Temperature"); // tenths of a kelvin
            List<KeyValuePair<string, double>> now = exact.Read();
            double scale = 0.1;
            if (now == null || now.Count == 0)
            {
                if (plain == null) plain = new CounterList(@"\Thermal Zone Information(*)\Temperature");
                now = plain.Read();
                scale = 1;
            }
            if (now == null) return double.NaN;
            var celsius = new List<KeyValuePair<string, double>>();
            foreach (KeyValuePair<string, double> z in now) celsius.Add(new KeyValuePair<string, double>(z.Key, z.Value * scale - 273.15));
            return Choose(celsius, cpuLoad);
        }

        /// <summary>The zone named after the processor, otherwise the hottest one that can be believed.</summary>
        public double Choose(List<KeyValuePair<string, double>> celsius, double cpuLoad)
        {
            double best = double.NaN;
            bool named = false;
            foreach (KeyValuePair<string, double> item in celsius)
            {
                double t = item.Value;
                if (!(t >= Lowest && t <= Highest)) continue;
                Zone z;
                if (!zones.TryGetValue(item.Key, out z)) zones[item.Key] = z = new Zone();
                z.Min = Math.Min(z.Min, t);
                z.Max = Math.Max(z.Max, t);
                z.CoolAtWork = cpuLoad >= WorkLoad && t < CoolBelow ? z.CoolAtWork + 1 : 0;
                if (z.CoolAtWork >= Patience) z.Wrong = true;
                if (z.Wrong || z.Max - z.Min < Moved) continue;
                bool cpu = item.Key.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0;
                if (double.IsNaN(best) || cpu && !named || cpu == named && t > best) { best = t; named = cpu; }
            }
            return best;
        }

        public void Dispose()
        {
            if (exact != null) exact.Dispose();
            if (plain != null) plain.Dispose();
        }
    }

    /// <summary>AMD driver library: load, temperature and watts of a Radeon card.</summary>
    class Adl
    {
        delegate IntPtr Allocate(int size);
        static readonly Allocate allocate = Marshal.AllocHGlobal; // must stay alive while the library is in use

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int ADL2_Main_Control_Create(Allocate callback, int connectedOnly, out IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int count);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int size);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapter, IntPtr data);

        const int InfoSize = 1572, NameAt = 280, LogSize = 4 + 256 * 8;
        const int EdgeTemp = 8, Activity = 19, AsicPower = 23, BoardPower = 73;

        IntPtr context;
        int adapter = -1, retryIn;
        bool missing;

        void Open(string cardName)
        {
            if (missing || retryIn-- > 0) return;
            retryIn = 10;
            int count;
            if (context == IntPtr.Zero && ADL2_Main_Control_Create(allocate, 1, out context) != 0) { context = IntPtr.Zero; return; }
            if (ADL2_Adapter_NumberOfAdapters_Get(context, out count) != 0 || count <= 0) return;
            IntPtr info = Marshal.AllocHGlobal(InfoSize * count);
            try
            {
                Marshal.Copy(new byte[InfoSize * count], 0, info, InfoSize * count);
                if (ADL2_Adapter_AdapterInfo_Get(context, info, InfoSize * count) != 0) return;
                for (int i = 0; i < count && adapter < 0; i++)
                    if (Marshal.PtrToStringAnsi(info + i * InfoSize + NameAt).Trim() == cardName.Trim()) adapter = Marshal.ReadInt32(info, i * InfoSize + 4);
            }
            finally { Marshal.FreeHGlobal(info); }
        }

        public void Read(string cardName, out double load, out double temp, out double watts)
        {
            load = temp = watts = double.NaN;
            try
            {
                if (adapter < 0) Open(cardName);
                if (adapter < 0) return;
                IntPtr p = Marshal.AllocHGlobal(LogSize);
                try
                {
                    var d = new byte[LogSize];
                    Marshal.Copy(d, 0, p, LogSize);
                    if (ADL2_New_QueryPMLogData_Get(context, adapter, p) != 0) return;
                    Marshal.Copy(p, d, 0, LogSize);
                    Parse(d, out load, out temp, out watts);
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            catch (DllNotFoundException) { missing = true; }
            catch (EntryPointNotFoundException) { missing = true; adapter = -1; } // a very old driver
        }

        public static void Parse(byte[] d, out double load, out double temp, out double watts)
        {
            load = Value(d, Activity);
            temp = Value(d, EdgeTemp);
            watts = Value(d, BoardPower);
            if (double.IsNaN(watts)) watts = Value(d, AsicPower);
        }

        static double Value(byte[] d, int sensor)
        {
            return BitConverter.ToInt32(d, 4 + sensor * 8) != 0 ? BitConverter.ToInt32(d, 8 + sensor * 8) : double.NaN;
        }
    }

    static class Memory
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Status
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Status s);

        public static void Read(out double usedGb, out double totalGb)
        {
            usedGb = totalGb = double.NaN;
            var s = new Status { Length = (uint)Marshal.SizeOf(typeof(Status)) };
            if (!GlobalMemoryStatusEx(ref s)) return;
            const double Gb = 1024.0 * 1024 * 1024;
            totalGb = s.TotalPhys / Gb;
            usedGb = (s.TotalPhys - s.AvailPhys) / Gb;
        }
    }

    /// <summary>MSI Afterburner publishes its sensors in shared memory that needs no admin rights.</summary>
    static class Afterburner
    {
        const uint Signature = 0x4D41484D; // 'MAHM'
        public static string MapName = "MAHMSharedMemory"; // changed in tests

        public static Dictionary<string, double> Read()
        {
            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read))
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    if (view.ReadUInt32(0) != Signature) return result;
                    long header = view.ReadUInt32(8), count = view.ReadUInt32(12), size = view.ReadUInt32(16);
                    if (size < 1304 || count > 4096) return result;
                    var name = new byte[260];
                    for (long i = 0; i < count; i++)
                    {
                        long at = header + i * size;
                        if (at + size > view.Capacity) break;
                        view.ReadArray(at, name, 0, name.Length);
                        int end = Array.IndexOf(name, (byte)0);
                        if (end <= 0) continue;
                        float value = view.ReadSingle(at + 1300);
                        if (float.IsNaN(value) || value >= float.MaxValue || value < 0) continue; // FLT_MAX = no data
                        result[Encoding.ASCII.GetString(name, 0, end)] = value;
                    }
                }
            }
            catch (Exception) { /* Afterburner is not running */ }
            return result;
        }
    }

    /// <summary>Windows performance counters by English name, so they work on any Windows language.</summary>
    class Pdh : IDisposable
    {
        [StructLayout(LayoutKind.Explicit, Size = 16)]
        struct CounterValue
        {
            [FieldOffset(0)] public uint Status;
            [FieldOffset(8)] public double Value;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        const uint FormatDouble = 0x200;
        IntPtr query, load;
        readonly CounterList power = new CounterList(@"\Energy Meter(*_PKG)\Power"); // one per processor chip
        readonly CpuTimes times = new CpuTimes();

        public Pdh()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            // The same counter Task Manager shows.
            load = Add(@"\Processor Information(_Total)\% Processor Utility");
            PdhCollectQueryData(query);
        }

        IntPtr Add(string path)
        {
            IntPtr c;
            return PdhAddEnglishCounterW(query, path, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero;
        }

        public void Read(out double cpuLoad, out double cpuWatts)
        {
            cpuLoad = cpuWatts = double.NaN;
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0) cpuLoad = Value(load);
            double simple = times.Read();
            if (double.IsNaN(cpuLoad)) cpuLoad = simple; // the counters of this Windows are damaged, which is not rare
            if (cpuLoad > 100) cpuLoad = 100; // turbo pushes this counter over 100
            List<KeyValuePair<string, double>> chips = power.Read();
            if (chips == null) return;
            double milliwatts = 0;
            foreach (KeyValuePair<string, double> chip in chips) milliwatts += chip.Value;
            if (milliwatts > 0) cpuWatts = milliwatts / 1000;
        }

        static double Value(IntPtr counter)
        {
            CounterValue v;
            if (counter == IntPtr.Zero || PdhGetFormattedCounterValue(counter, FormatDouble, IntPtr.Zero, out v) != 0 || v.Status > 1)
                return double.NaN;
            return v.Value;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
            power.Dispose();
        }
    }

    /// <summary>Processor load from the plain system clock. It needs no performance counters.</summary>
    public class CpuTimes
    {
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        long idleBefore, totalBefore;

        /// <summary>Percent since the previous call; NaN at the first one.</summary>
        public double Read()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return double.NaN;
            long total = kernel + user, spent = total - totalBefore, rest = idle - idleBefore; // kernel time includes idle time
            bool first = totalBefore == 0;
            totalBefore = total;
            idleBefore = idle;
            return first || spent <= 0 ? double.NaN : Math.Max(0, Math.Min(100, 100.0 * (spent - rest) / spent));
        }
    }

    public static class Processors
    {
        [DllImport("kernel32.dll")] static extern uint GetActiveProcessorCount(ushort group);

        /// <summary>All of them: .NET itself sees no more than 64.</summary>
        public static readonly int Count = Math.Max(Environment.ProcessorCount, (int)GetActiveProcessorCount(0xFFFF));
    }

    /// <summary>NVIDIA driver library.</summary>
    class Nvml : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Utilization { public uint Gpu, Memory; }

        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization u);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);

        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr device, out uint milliwatts);

        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperatureThreshold(IntPtr device, int type, out uint temp);
        const int MaxOperating = 3;

        public double MaxWatts = double.NaN, MaxTemp = double.NaN;
        IntPtr device;
        bool ready;
        int retryIn;

        string openedFor = "";

        /// <summary>With several NVIDIA cards the figures must come from the one the widget is about.</summary>
        static uint IndexOf(string cardName)
        {
            uint count;
            if (cardName == "" || nvmlDeviceGetCount_v2(out count) != 0) return 0;
            for (uint i = 0; i < count; i++)
            {
                IntPtr d;
                var name = new StringBuilder(96);
                if (nvmlDeviceGetHandleByIndex_v2(i, out d) == 0 && nvmlDeviceGetName(d, name, 96) == 0
                    && Hardware.CleanGpu(name.ToString()) == Hardware.CleanGpu(cardName)) return i;
            }
            return 0;
        }

        void Open(string cardName)
        {
            // The driver may not be up yet right after logon, or may have been updated: retry every 10 readings.
            if (retryIn-- > 0) return;
            retryIn = 10;
            try
            {
                if (nvmlInit_v2() != 0) return;
                if (nvmlDeviceGetHandleByIndex_v2(IndexOf(cardName), out device) == 0)
                {
                    ready = true;
                    openedFor = cardName;
                    uint limit;
                    if (nvmlDeviceGetPowerManagementDefaultLimit(device, out limit) == 0) MaxWatts = limit / 1000.0;
                    if (nvmlDeviceGetTemperatureThreshold(device, MaxOperating, out limit) == 0 && limit >= 70) MaxTemp = limit;
                }
                else nvmlShutdown();
            }
            catch (DllNotFoundException) { retryIn = int.MaxValue; }
            catch (EntryPointNotFoundException) { retryIn = int.MaxValue; }
        }

        public void Read(string cardName, out double load, out double temp, out double watts)
        {
            load = temp = watts = double.NaN;
            if (ready && cardName != openedFor && cardName != "") { Dispose(); retryIn = 0; }
            if (!ready) Open(cardName);
            if (!ready) return;
            Utilization u; uint t, p;
            if (nvmlDeviceGetUtilizationRates(device, out u) == 0) load = u.Gpu;
            if (nvmlDeviceGetTemperature(device, 0, out t) == 0) temp = t;
            if (nvmlDeviceGetPowerUsage(device, out p) == 0) watts = p / 1000.0;
            if (double.IsNaN(load) && double.IsNaN(temp) && double.IsNaN(watts)) Dispose();
        }

        public void Dispose()
        {
            if (ready) nvmlShutdown();
            ready = false;
        }
    }
}
