using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WattWidget
{
    /// <summary>What this computer is made of and how hot its parts may get. Everything is found out, nothing is asked.</summary>
    public class Hardware
    {
        public string CpuName = "", GpuName = "";
        public double CpuMax = 100;          // the temperature at which the processor protects itself
        public bool CpuRunsAtMax;            // made to work right at that temperature under full load
        public double GpuMax = double.NaN;   // the same for the graphics card, from its driver
        public bool Laptop, DiscreteGpu;
        public bool HasCpuTemp;              // some program shares the processor temperature
        public bool SensorPossible;          // the widget could read it itself, see CpuSensor
        public bool StrongCpu { get { return Regex.IsMatch(CpuName, @"i9-|Ultra 9|Ryzen 9|Threadripper"); } }

        const double CpuMargin = 5, GpuMargin = 6, UnknownGpuLimit = 87, HottestGpuLimit = 95;

        public static Hardware Detect()
        {
            var h = new Hardware { Laptop = PowerDeterminePlatformRoleEx(2) == 2 };
            string name, id;
            Cpu(out name, out id);
            h.SetCpu(name, id);
            h.SensorPossible = CpuSensor.Supported(id);
            return h;
        }

        public static void Cpu(out string name, out string id)
        {
            name = id = "";
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (k == null) return;
                name = k.GetValue("ProcessorNameString") as string ?? "";
                id = k.GetValue("Identifier") as string ?? "";
            }
        }

        [DllImport("powrprof.dll")] static extern int PowerDeterminePlatformRoleEx(int version); // 1 = desktop, 2 = mobile

        /// <param name="name">For example "13th Gen Intel(R) Core(TM) i5-13600K"</param>
        /// <param name="id">For example "Intel64 Family 6 Model 183 Stepping 1"</param>
        public void SetCpu(string name, string id)
        {
            CpuName = CleanCpu(name);
            int family = Part(id, "Family"), model = Part(id, "Model");
            if (id.StartsWith("AMD", StringComparison.OrdinalIgnoreCase))
            {
                bool x3d = name.Contains("X3D");
                CpuRunsAtMax = Laptop || family >= 25;
                if (Laptop) CpuMax = 105;
                else if (family == 25 && model == 33) CpuMax = name.Contains("5600X") && !x3d ? 95 : 90; // Ryzen 5000
                else if (family == 25 && model == 97) CpuMax = x3d ? 89 : 95;                            // Ryzen 7000
                else CpuMax = name.Contains("2700X") ? 85 : 95;
            }
            else
            {
                bool ultra = name.Contains("Ultra");
                CpuRunsAtMax = Laptop || Regex.IsMatch(name, @"i9-1[2-4]\d{3}K|Ultra 9");
                CpuMax = ultra ? (Laptop ? 110 : 105) : 100;
            }
        }

        /// <summary>
        /// When it is time for an alarm. A processor that is made to run at its maximum is only in trouble if it gets
        /// that hot without real work: then the cooler is not doing its job.
        /// </summary>
        public double CpuLimit(double load)
        {
            return CpuRunsAtMax && !(load < 40) ? CpuMax + 1 : CpuMax - CpuMargin;
        }

        public double GpuLimit
        {
            get { return double.IsNaN(GpuMax) ? UnknownGpuLimit : Math.Min(HottestGpuLimit, GpuMax - GpuMargin); }
        }

        static int Part(string id, string what)
        {
            Match m = Regex.Match(id, what + @" (\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        public static string CleanCpu(string s)
        {
            s = Regex.Replace(s, @"\((R|TM|C)\)|^\d+th Gen |\bIntel\b|\bAMD\b|\bCPU\b|@.*$|\d+-Core Processor|\bProcessor\b|\b(with|w/) Radeon.*$", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        public static string CleanGpu(string s)
        {
            s = Regex.Replace(s, @"\((R|TM)\)|\bNVIDIA\b|\bAMD\b|\bIntel\b", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }
    }

    /// <summary>
    /// The main graphics card as Windows itself sees it. This is where Task Manager takes the GPU temperature from:
    /// it needs no admin rights and works with NVIDIA, AMD and Intel drivers alike.
    /// </summary>
    public class GraphicsAdapter : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public uint Handle, LuidLow; public int LuidHigh; public uint Sources; public int Move; }
        [StructLayout(LayoutKind.Sequential)] struct List { public uint Count; public IntPtr Adapters; }
        [StructLayout(LayoutKind.Sequential)] struct Query { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }

        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref List list);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query query);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);

        const int SegmentSize = 3, RegistryInfo = 8, AdapterType = 15, PerfData = 62, PerfCaps = 63;
        const int SoftwareDevice = 4, HybridIntegrated = 32;

        uint handle;
        public string Name = "";
        public bool Discrete;
        public double MaxTemp = double.NaN;
        public string Luid = ""; // as written in the names of the "GPU Engine" counters

        /// <summary>Opens the adapter with the most memory of its own, or returns null if there is none yet.</summary>
        public static GraphicsAdapter Open()
        {
            var list = new List();
            if (D3DKMTEnumAdapters2(ref list) != 0 || list.Count == 0) return null;
            int size = Marshal.SizeOf(typeof(Info));
            GraphicsAdapter best = null;
            long bestMemory = -1;
            list.Adapters = Marshal.AllocHGlobal(size * (int)list.Count);
            try
            {
                if (D3DKMTEnumAdapters2(ref list) != 0) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var a = (Info)Marshal.PtrToStructure(list.Adapters + i * size, typeof(Info));
                    byte[] type = Ask(a.Handle, AdapterType, 4), segment = Ask(a.Handle, SegmentSize, 24), info = Ask(a.Handle, RegistryInfo, 2080);
                    int flags = type == null ? SoftwareDevice : BitConverter.ToInt32(type, 0);
                    long memory = segment == null ? 0 : BitConverter.ToInt64(segment, 0);
                    if ((flags & SoftwareDevice) != 0 || info == null || memory <= bestMemory) { D3DKMTCloseAdapter(ref a.Handle); continue; }

                    if (best != null) best.Dispose();
                    bestMemory = memory;
                    string name = System.Text.Encoding.Unicode.GetString(info, 0, 520);
                    int end = name.IndexOf('\0');
                    best = new GraphicsAdapter { handle = a.Handle, Name = end < 0 ? name : name.Substring(0, end) };
                    best.Discrete = (flags & HybridIntegrated) == 0 && IsDiscrete(best.Name, memory);
                    best.Luid = "luid_0x" + a.LuidHigh.ToString("X8") + "_0x" + a.LuidLow.ToString("X8");
                    byte[] caps = Ask(a.Handle, PerfCaps, 40);
                    double max = caps == null ? 0 : BitConverter.ToUInt32(caps, 28) / 10.0;
                    if (max >= 70 && max <= 125) best.MaxTemp = max;
                }
            }
            finally { Marshal.FreeHGlobal(list.Adapters); }
            return best;
        }

        public static bool IsDiscrete(string name, long memory)
        {
            if (memory < 1L << 30) return false;
            // Built-in Radeon graphics can be given gigabytes too, but has no model line in its name.
            return !name.Contains("Radeon") || Regex.IsMatch(name, @"\b(RX|VII|Pro|R9|R7|HD)\b", RegexOptions.IgnoreCase);
        }

        /// <summary>False when the driver was restarted and the adapter has to be opened again.</summary>
        public bool Read(out double temp)
        {
            temp = double.NaN;
            byte[] d = Ask(handle, PerfData, 64);
            if (d == null) return Ask(handle, AdapterType, 4) != null; // still there, it just does not tell: old drivers, virtual machines
            double t = BitConverter.ToUInt32(d, 56) / 10.0;
            if (t > 0 && t < 150) temp = t; // 0 = the driver does not report it
            return true;
        }

        static byte[] Ask(uint adapter, int type, int size)
        {
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                var bytes = new byte[size];
                Marshal.Copy(bytes, 0, p, size);
                var q = new Query { Adapter = adapter, Type = type, Data = p, Size = (uint)size };
                if (D3DKMTQueryAdapterInfo(ref q) != 0) return null;
                Marshal.Copy(p, bytes, 0, size);
                return bytes;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public void Dispose()
        {
            if (handle != 0) D3DKMTCloseAdapter(ref handle);
            handle = 0;
        }
    }
}
