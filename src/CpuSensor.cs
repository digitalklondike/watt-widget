using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WattWidget
{
    /// <summary>
    /// The temperature sensor inside the processor. Only a driver may read it, so this part runs as a small service
    /// with the open PawnIO driver, and only if the user has turned it on. The driver's own signed modules decide
    /// which registers may be touched; this code asks for the temperature and nothing else.
    /// </summary>
    public class CpuSensor : IDisposable
    {
        const uint LoadBinary = 41394u << 16 | 0x821 << 2, Execute = 41394u << 16 | 0x841 << 2;
        const int NameLength = 32;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);

        readonly SafeFileHandle device;
        readonly bool amd;
        readonly double amdOffset;
        readonly Mutex pci; // hardware monitors agree to take turns with this one

        CpuSensor(SafeFileHandle device, bool amd, string cpuName)
        {
            this.device = device;
            this.amd = amd;
            if (!amd) return;
            amdOffset = AmdOffset(cpuName);
            try { pci = new Mutex(false, @"Global\Access_PCI"); }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Intel since 2011 and every Ryzen.</summary>
        /// <param name="id">For example "Intel64 Family 6 Model 183 Stepping 1"</param>
        public static bool Supported(string id)
        {
            Match m = Regex.Match(id, @"^(Intel|AMD)64 Family (\d+)");
            if (!m.Success) return false;
            int family = int.Parse(m.Groups[2].Value);
            return m.Groups[1].Value == "AMD" ? family >= 0x17 && family <= 0x1A : family == 6;
        }

        /// <summary>Null when the driver is not there or does not know this processor.</summary>
        public static CpuSensor Open(string id, string cpuName)
        {
            if (!Supported(id)) return null;
            bool amd = id.StartsWith("AMD");
            SafeFileHandle h = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); return null; }
            byte[] module = Module(amd ? "AMDFamily17.bin" : "IntelMSR.bin");
            int n;
            if (DeviceIoControl(h, LoadBinary, module, module.Length, null, 0, out n, IntPtr.Zero)) return new CpuSensor(h, amd, cpuName);
            h.Dispose();
            return null;
        }

        static byte[] Module(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        bool Ask(string function, long argument, out ulong value)
        {
            var input = new byte[NameLength + 8];
            Encoding.ASCII.GetBytes(function, 0, function.Length, input, 0);
            BitConverter.GetBytes(argument).CopyTo(input, NameLength);
            var output = new byte[8];
            int n;
            bool ok = DeviceIoControl(device, Execute, input, input.Length, output, 8, out n, IntPtr.Zero) && n == 8;
            value = BitConverter.ToUInt64(output, 0);
            return ok;
        }

        /// <summary>Degrees Celsius and, if the processor tells it, the temperature at which it protects itself.</summary>
        public double Read(out double limit)
        {
            limit = double.NaN;
            ulong v, target;
            if (!amd)
            {
                if (!Ask("ioctl_read_msr", 0x1A2, out target) || !Ask("ioctl_read_msr", 0x1B1, out v)) return double.NaN;
                return Intel(target, v, out limit);
            }
            bool turn = false;
            try
            {
                try { turn = pci == null || pci.WaitOne(50); }
                catch (AbandonedMutexException) { turn = true; }
                return turn && Ask("ioctl_read_smn", 0x59800, out v) ? Amd((uint)v, amdOffset) : double.NaN;
            }
            finally { if (turn && pci != null) pci.ReleaseMutex(); }
        }

        /// <summary>Intel tells how many degrees are left to the limit.</summary>
        public static double Intel(ulong target, ulong status, out double limit)
        {
            limit = double.NaN;
            int max = (int)(target >> 16 & 0xFF), left = (int)(status >> 16 & 0x7F);
            if (max < 60 || max > 125) return double.NaN; // a virtual machine
            limit = max;
            return Plausible(max - left);
        }

        /// <summary>As in the k10temp driver of Linux.</summary>
        public static double Amd(uint value, double offset)
        {
            double t = (value >> 21) * 0.125;
            if ((value & 0x80000) != 0 || (value & 0x30000) == 0x30000) t -= 49;
            return Plausible(t - offset);
        }

        /// <summary>The first Ryzens report more than the real temperature, to make the fans start earlier.</summary>
        public static double AmdOffset(string cpuName)
        {
            if (Regex.IsMatch(cpuName, @"Ryzen \d 1[678]00X")) return 20;
            if (cpuName.Contains("2700X")) return 10;
            return Regex.IsMatch(cpuName, @"Threadripper (19|29)\d\d") ? 27 : 0;
        }

        static double Plausible(double t) { return t > 0 && t <= 125 ? t : double.NaN; }

        public void Dispose()
        {
            device.Dispose();
            if (pci != null) pci.Dispose();
        }
    }

    /// <summary>Where the service leaves the temperature. Everybody may read it, only the service may write.</summary>
    public static class SharedTemperature
    {
        public const string MapName = @"Global\WattWidgetSensor";
        const int Size = 64, Signature = 0x31545757; // 'WWT1'
        static readonly TimeSpan Fresh = TimeSpan.FromSeconds(6);

        public static MemoryMappedFile Create(string name)
        {
            var rights = new MemoryMappedFileSecurity();
            rights.AddAccessRule(new AccessRule<MemoryMappedFileRights>(WindowsIdentity.GetCurrent().User, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
            rights.AddAccessRule(new AccessRule<MemoryMappedFileRights>(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), MemoryMappedFileRights.Read, AccessControlType.Allow));
            return MemoryMappedFile.CreateNew(name, Size, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, rights, HandleInheritability.None);
        }

        public static void Write(MemoryMappedFile map, double celsius, double limit)
        {
            using (var v = map.CreateViewAccessor())
            {
                v.Write(0, Signature);
                v.Write(16, celsius);
                v.Write(24, limit);
                v.Write(8, DateTime.UtcNow.Ticks);
            }
        }

        public static double Read(string name, out double limit)
        {
            limit = double.NaN;
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
                using (var v = map.CreateViewAccessor(0, Size, MemoryMappedFileAccess.Read))
                {
                    if (v.ReadInt32(0) != Signature || DateTime.UtcNow - new DateTime(v.ReadInt64(8), DateTimeKind.Utc) > Fresh) return double.NaN;
                    limit = v.ReadDouble(24);
                    return v.ReadDouble(16);
                }
            }
            catch (Exception) { return double.NaN; } // not turned on
        }
    }

    /// <summary>Reads the sensor once a second. It takes no commands from anybody.</summary>
    public class SensorService : ServiceBase
    {
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Thread thread;

        public SensorService() { ServiceName = SensorSetup.ServiceName; CanShutdown = true; }

        protected override void OnStart(string[] args)
        {
            thread = new Thread(Work) { IsBackground = true };
            thread.Start();
        }

        protected override void OnStop()
        {
            stop.Set();
            if (thread != null) thread.Join(3000);
        }

        protected override void OnShutdown() { OnStop(); }

        void Work()
        {
            string id, name;
            Hardware.Cpu(out name, out id);
            CpuSensor sensor = null;
            int failures = 0;
            MemoryMappedFile shared = null;
            while (shared == null) // after a restart the widget may still be looking at the old one for a moment
                try { shared = SharedTemperature.Create(SharedTemperature.MapName); }
                catch (IOException) { if (stop.WaitOne(300)) return; }
            using (MemoryMappedFile map = shared)
                do
                {
                    if (sensor == null) sensor = CpuSensor.Open(id, name); // right after the start the driver may not be up yet
                    double limit = double.NaN, t = sensor == null ? double.NaN : sensor.Read(out limit);
                    SharedTemperature.Write(map, t, limit);
                    failures = double.IsNaN(t) ? failures + 1 : 0;
                    if (failures > 5 && sensor != null) { sensor.Dispose(); sensor = null; } // the driver was updated or restarted
                }
                while (!stop.WaitOne(failures > 5 ? 10000 : 1000));
            if (sensor != null) sensor.Dispose();
        }
    }

    /// <summary>
    /// Turns the service on and off. Needs administrator rights, so the widget starts a second copy of itself for it
    /// and Windows asks the user. The service runs from Program Files, where no ordinary program can replace its file.
    /// </summary>
    public static class SensorSetup
    {
        public const string ServiceName = "WattWidgetSensor", TurnOnArgument = "--sensor-on", TurnOffArgument = "--sensor-off", ServiceArgument = "--sensor";
        public const int Done = 0, Failed = 1, NoDownload = 2, NoReading = 3, Declined = 1223;
        const string Title = "Watt Widget: processor temperature";

        // The driver's official installer, exactly this file and no other.
        const string DriverUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
        const string DriverHash = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";

        static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), System32 = Environment.SystemDirectory;
        static readonly string Folder = Path.Combine(Programs, "Watt Widget Sensor"), Exe = Path.Combine(Folder, "WattWidgetSensor.exe"), DriverSetup = Path.Combine(Folder, "PawnIO_setup.exe");
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\", OwnKey = Uninstall + ServiceName, DriverKey = Uninstall + "PawnIO";

        public static bool Installed { get { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + ServiceName)) return k != null; } }
        public static bool DriverInstalled { get { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(DriverKey)) return k != null; } }

        static bool DriverByUs { get { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(OwnKey)) return k != null && (int)k.GetValue("DriverByUs", 0) == 1; } }

        /// <summary>Windows asks for permission; returns one of the results above. Takes a while, so not for the window's thread.</summary>
        public static int Ask(bool on)
        {
            try
            {
                var start = new ProcessStartInfo(Setup.ThisExe, on ? TurnOnArgument : TurnOffArgument) { UseShellExecute = true, Verb = "runas" };
                using (Process p = Process.Start(start)) { p.WaitForExit(); return p.ExitCode; }
            }
            catch (Win32Exception e) { return e.NativeErrorCode == Declined ? Declined : Failed; }
        }

        static bool Elevated { get { using (WindowsIdentity me = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); } }

        // ---------- in the copy with administrator rights ----------

        public static int TurnOn()
        {
            if (!Elevated) return Ask(true);
            bool driverByUs = false;
            try { return TurnOn(ref driverByUs); }
            catch (Exception e) { Log.Once(e); Remove(driverByUs); return Failed; }
        }

        static int TurnOn(ref bool driverByUs)
        {
            string name, id;
            Hardware.Cpu(out name, out id);
            if (!CpuSensor.Supported(id)) return NoReading;
            Directory.CreateDirectory(Folder);
            if (!DriverInstalled)
            {
                string setup = DriverSetup;
                try
                {
                    using (var web = new WebClient()) { web.Headers["User-Agent"] = "WattWidget"; web.DownloadFile(DriverUrl, setup); }
                    string hash;
                    using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(setup))).Replace("-", "");
                    if (hash != DriverHash) { Remove(false); return NoDownload; }
                }
                catch (WebException) { Remove(false); return NoDownload; }
                int result = Run(setup, "-install -silent");
                File.Delete(setup);
                if (result != 0 && result != 3010) { Remove(false); return Failed; }
                driverByUs = true;
            }
            else driverByUs = DriverByUs;

            StopService();
            byte[] me = File.ReadAllBytes(Setup.ThisExe);
            if (!string.Equals(Setup.ThisExe, Exe, StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(Exe, me);
            string command = "binPath= \"\\\"" + Exe + "\\\" " + ServiceArgument + "\" start= auto DisplayName= \"" + Title + "\"";
            if (Sc((Installed ? "config " : "create ") + ServiceName + " " + command) != 0) { Remove(driverByUs); return Failed; }
            Sc("description " + ServiceName + " \"Reads the processor temperature for Watt Widget. Turn it off in the settings of the widget.\"");
            Sc("privs " + ServiceName + " SeChangeNotifyPrivilege/SeCreateGlobalPrivilege"); // all the others are given up
            Sc("failure " + ServiceName + " reset= 86400 actions= restart/5000/restart/60000//");
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(OwnKey))
            {
                k.SetValue("DisplayName", Title);
                k.SetValue("DisplayVersion", Setup.ThisVersion.ToString(3));
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("Publisher", "digitalklondike");
                k.SetValue("URLInfoAbout", Setup.Site);
                k.SetValue("UninstallString", "\"" + Exe + "\" " + TurnOffArgument);
                k.SetValue("DriverByUs", driverByUs ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", me.Length / 1024, RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            Sc("start " + ServiceName);
            double limit;
            for (int i = 0; i < 40; i++)
            {
                if (!double.IsNaN(SharedTemperature.Read(SharedTemperature.MapName, out limit))) return Done;
                Thread.Sleep(250);
            }
            Remove(driverByUs); // no use on this computer, so nothing is left behind
            return NoReading;
        }

        public static int TurnOff()
        {
            if (!Elevated) return Ask(false);
            Remove(DriverByUs);
            return Installed ? Failed : Done;
        }

        /// <param name="driverToo">Only if this program has installed it: others may need it.</param>
        static void Remove(bool driverToo)
        {
            StopService();
            if (Installed) Sc("delete " + ServiceName);
            string uninstaller = Path.Combine(Programs, @"PawnIO\uninstall.exe");
            if (driverToo && File.Exists(uninstaller)) Run(uninstaller, "-uninstall -silent");
            Registry.LocalMachine.DeleteSubKey(OwnKey, false);
            if (!Directory.Exists(Folder)) return;
            File.Delete(DriverSetup); // left when the download broke off
            if (!string.Equals(Setup.ThisExe, Exe, StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 20 && File.Exists(Exe); i++)
                    try { File.Delete(Exe); }
                    catch (UnauthorizedAccessException) { Thread.Sleep(250); } // the service is still closing
                    catch (IOException) { Thread.Sleep(250); }
                try { Directory.Delete(Folder); }
                catch (IOException) { }
                return;
            }
            // Started from Windows Settings: a running program cannot delete its own file, the command line does it a moment later.
            string command = "for /l %i in (1,1,30) do if exist \"" + Exe + "\" (del /q \"" + Exe + "\" 2>nul & \"" + System32 + "\\ping.exe\" -n 2 127.0.0.1 >nul) & rd \"" + Folder + "\"";
            Process.Start(new ProcessStartInfo(Path.Combine(System32, "cmd.exe"), "/d /s /c \"" + command + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = System32 });
        }

        static void StopService()
        {
            if (!Installed) return;
            using (var s = new ServiceController(ServiceName))
                try
                {
                    if (s.Status == ServiceControllerStatus.Stopped) return;
                    s.Stop();
                    s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                }
                catch (InvalidOperationException) { }
                catch (System.ServiceProcess.TimeoutException) { }
        }

        static int Sc(string arguments) { return Run(Path.Combine(System32, "sc.exe"), arguments); }

        static int Run(string file, string arguments)
        {
            var start = new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = System32 };
            using (Process p = Process.Start(start)) { p.WaitForExit(); return p.ExitCode; }
        }
    }
}
