using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WattWidget
{
    public enum Part { None, Cpu, Gpu }

    /// <summary>One process. The start time tells it from a later one that got the same number.</summary>
    public struct Proc
    {
        public int Pid;
        public long Started;
        public double Load;
    }

    /// <summary>One program as a person sees it: all processes of Chrome are one Chrome.</summary>
    public class LoadedProgram
    {
        public string Key, Name;
        public double Load; // percent of the whole processor or graphics card
        public bool CanClose; // false: a part of Windows, this widget, or a program run as administrator
        public List<Proc> Processes = new List<Proc>();
        public List<IntPtr> Windows = new List<IntPtr>(); // from front to back
        public List<Proc> WindowOwners = new List<Proc>();
    }

    /// <summary>Finds out which programs load the processor and the graphics card. Reads nothing until asked.</summary>
    public class ProgramList
    {
        [DllImport("ntdll.dll")] static extern uint NtQuerySystemInformation(int what, IntPtr buffer, int size, out int needed);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder path, ref int size);
        const uint Terminate = 0x1, QueryLimited = 0x1000, TooSmall = 0xC0000004;

        class Info { public int Pid, Parent; public long Started, Used; public string File; }
        class Known { public long Started; public string Path; public bool MayEnd; }

        static readonly string WindowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        static readonly int Me = Process.GetCurrentProcess().Id;
        static readonly TimeSpan Forget = TimeSpan.FromSeconds(5); // older figures say nothing about now
        // These work for the program that started them, so they are counted as a part of it.
        static readonly HashSet<string> Helpers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "msedgewebview2.exe", "conhost.exe", "OpenConsole.exe" };

        // Parts of Windows with names that say nothing
        static readonly Dictionary<string, string> Parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "System", "Windows" }, { "dwm", "Windows" }, { "csrss", "Windows" }, { "svchost", "Windows" }, { "lsass", "Windows" }, { "services", "Windows" }, { "winlogon", "Windows" },
            { "wininit", "Windows" }, { "smss", "Windows" }, { "Registry", "Windows" }, { "Memory Compression", "Windows" }, { "MsMpEng", "Windows Defender" }
        };

        readonly Dictionary<int, Known> known = new Dictionary<int, Known>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, double> cpuShown = new Dictionary<string, double>(), gpuShown = new Dictionary<string, double>();
        Dictionary<int, Info> before;
        long beforeAt;
        IntPtr buffer;
        int size;

        /// <summary>All programs, the busiest first. Null: not known yet, there was nothing to compare with.</summary>
        public List<LoadedProgram> Cpu { get; private set; }
        public List<LoadedProgram> Gpu { get; private set; }

        /// <summary>Takes a look. The figures are the difference from the previous look, so the first one brings none.</summary>
        /// <param name="gpu">Load of the graphics card by process; null when it is not known or not needed.</param>
        public void Read(bool wantCpu, bool wantGpu, Dictionary<int, double> gpu)
        {
            long at = Stopwatch.GetTimestamp();
            double seconds = (at - beforeAt) / (double)Stopwatch.Frequency;
            if (before != null && seconds < 0.3) return; // too close together to mean anything
            Dictionary<int, Info> old = seconds > Forget.TotalSeconds ? null : before, now = Snapshot();
            before = now;
            beforeAt = at;
            if (old == null) { cpuShown.Clear(); gpuShown.Clear(); }
            List<KeyValuePair<IntPtr, int>> windows = old == null ? null : AppWindows.All();

            Cpu = !wantCpu || old == null ? null : Group(now, windows, cpuShown, p =>
            {
                Info was;
                long used = old.TryGetValue(p.Pid, out was) && was.Started == p.Started ? p.Used - was.Used : p.Used;
                return used / 1e7 / seconds / Processors.Count * 100;
            });
            Gpu = !wantGpu || old == null || gpu == null ? null : Group(now, windows, gpuShown, p =>
            {
                double load;
                return gpu.TryGetValue(p.Pid, out load) ? load : 0;
            });
        }

        List<LoadedProgram> Group(Dictionary<int, Info> now, List<KeyValuePair<IntPtr, int>> windows, Dictionary<string, double> shown, Func<Info, double> loadOf)
        {
            var found = new Dictionary<string, LoadedProgram>(StringComparer.OrdinalIgnoreCase);
            var home = new Dictionary<int, LoadedProgram>();
            foreach (Info p in now.Values)
            {
                if (p.Pid == 0) continue;
                Info owner = Owner(p, now);
                string key = owner.File;
                if (Parts.ContainsKey(Path.GetFileNameWithoutExtension(key))) key = KeyOf(key, Look(new Proc { Pid = owner.Pid, Started = owner.Started }).Path);
                LoadedProgram g;
                if (!found.TryGetValue(key, out g)) found[key] = g = new LoadedProgram { Key = key };
                double load = loadOf(p);
                g.Processes.Add(new Proc { Pid = p.Pid, Started = p.Started, Load = load });
                g.Load += load;
                home[p.Pid] = g;
            }
            foreach (int pid in new List<int>(known.Keys)) if (!now.ContainsKey(pid)) known.Remove(pid);

            foreach (KeyValuePair<IntPtr, int> w in windows)
            {
                LoadedProgram g;
                if (!home.TryGetValue(w.Value, out g)) continue;
                g.Windows.Add(w.Key);
                if (!g.WindowOwners.Exists(x => x.Pid == w.Value)) g.WindowOwners.Add(new Proc { Pid = w.Value, Started = now[w.Value].Started });
            }

            var list = new List<LoadedProgram>(found.Values);
            foreach (LoadedProgram g in list)
            {
                double was;
                g.Load = Math.Min(100, g.Load);
                if (shown.TryGetValue(g.Key, out was)) g.Load = was + (g.Load - was) * 0.4; // calm figures, so that the rows do not dance
            }
            shown.Clear();
            foreach (LoadedProgram g in list) shown[g.Key] = g.Load;
            list.Sort((a, b) => b.Load != a.Load ? b.Load.CompareTo(a.Load) : string.CompareOrdinal(a.Key, b.Key));
            for (int i = 0; i < list.Count && i < 6; i++) Describe(list[i]); // names only where they can be seen
            return list;
        }

        /// <summary>One row for all parts of Windows. A stranger that only borrows such a name stays on its own, under its own name.</summary>
        public static string KeyOf(string file, string path)
        {
            string part;
            bool real = path == null || path.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase) || path.IndexOf(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase) >= 0;
            return real && Parts.TryGetValue(Path.GetFileNameWithoutExtension(file), out part) ? part : file;
        }

        static Info Owner(Info p, Dictionary<int, Info> all)
        {
            Info parent;
            for (int i = 0; i < 8 && Helpers.Contains(p.File) && all.TryGetValue(p.Parent, out parent) && parent.Started <= p.Started && parent.Pid != 0; i++) p = parent;
            return p;
        }

        /// <summary>Name for people and whether it may be closed. Also used for a row that is no longer among the first ones.</summary>
        public void Describe(LoadedProgram g)
        {
            if (g.Name != null) return;
            if (Parts.ContainsValue(g.Key)) { g.Name = g.Key; return; } // never to be closed
            Proc main = g.Processes[0];
            foreach (Proc p in g.Processes) if (p.Load > main.Load) main = p;
            // A helper's own name would mislead: ask the process that gave the group its name.
            Known k = null;
            foreach (Proc p in g.Processes)
            {
                Known x = Look(p);
                if (x.Path != null && string.Equals(Path.GetFileName(x.Path), g.Key, StringComparison.OrdinalIgnoreCase) && (k == null || p.Pid == main.Pid)) k = x;
            }
            string file = Path.GetFileNameWithoutExtension(g.Key);
            g.Name = k == null ? file : NameOf(k.Path, file);
            bool system = k == null || k.Path.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase)
                && (g.Windows.Count == 0 || string.Equals(g.Key, "explorer.exe", StringComparison.OrdinalIgnoreCase));
            g.CanClose = !system && k.MayEnd && !g.Processes.Exists(p => p.Pid == Me);
        }

        Known Look(Proc p)
        {
            Known k;
            if (known.TryGetValue(p.Pid, out k) && k.Started == p.Started) return k;
            known[p.Pid] = k = new Known { Started = p.Started };
            IntPtr h = OpenProcess(QueryLimited, false, p.Pid);
            if (h != IntPtr.Zero)
            {
                var path = new StringBuilder(1024);
                int length = path.Capacity;
                if (QueryFullProcessImageNameW(h, 0, path, ref length)) k.Path = path.ToString();
                CloseHandle(h);
            }
            h = OpenProcess(Terminate, false, p.Pid);
            k.MayEnd = h != IntPtr.Zero;
            if (h != IntPtr.Zero) CloseHandle(h);
            return k;
        }

        string NameOf(string path, string file)
        {
            string name;
            if (names.TryGetValue(path, out name)) return name;
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                name = Clean(v.FileDescription, v.ProductName, file);
            }
            catch (IOException) { name = file; }
            return names[path] = name;
        }

        /// <summary>The description in the file is what Task Manager shows. Some programs leave it empty or put a whole sentence there.</summary>
        public static string Clean(string description, string product, string file)
        {
            foreach (string s in new[] { description, product })
            {
                string t = (s ?? "").Replace("\u00AE", "").Replace("\u2122", "").Trim();
                if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 4);
                if (t.Length > 1 && t.Length <= 40) return t;
            }
            return file;
        }

        Dictionary<int, Info> Snapshot()
        {
            int needed;
            uint error;
            if (size == 0) { size = 1 << 20; buffer = Marshal.AllocHGlobal(size); }
            while ((error = NtQuerySystemInformation(5, buffer, size, out needed)) == TooSmall)
            {
                Marshal.FreeHGlobal(buffer);
                size = needed + (1 << 18); // new threads may appear before the next try
                buffer = Marshal.AllocHGlobal(size);
            }
            var all = new Dictionary<int, Info>();
            if (error != 0) return all;
            for (IntPtr at = buffer; ; )
            {
                int length = Marshal.ReadInt16(at, 56);
                IntPtr name = Marshal.ReadIntPtr(at, 64);
                var p = new Info
                {
                    Pid = (int)Marshal.ReadInt64(at, 80), Parent = (int)Marshal.ReadInt64(at, 88), Started = Marshal.ReadInt64(at, 32),
                    Used = Marshal.ReadInt64(at, 40) + Marshal.ReadInt64(at, 48), File = name == IntPtr.Zero ? "System" : Marshal.PtrToStringUni(name, length / 2)
                };
                all[p.Pid] = p;
                int next = Marshal.ReadInt32(at);
                if (next == 0) return all;
                at += next;
            }
        }

        // ---------- closing ----------

        /// <summary>The processes to end when a program has no window: only the busy ones, others with the same file may do something else.</summary>
        public static List<Proc> Busy(LoadedProgram g)
        {
            double most = 0;
            foreach (Proc p in g.Processes) most = Math.Max(most, p.Load);
            return g.Processes.FindAll(p => p.Load >= most * 0.25);
        }

        public static bool Alive(Proc p)
        {
            IntPtr h = OpenProcess(QueryLimited, false, p.Pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                long created, exited, a, b;
                return GetProcessTimes(h, out created, out exited, out a, out b) && created == p.Started && exited == 0;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>Ends processes at once; what was not saved in them is lost. False: Windows did not allow it.</summary>
        public static bool End(List<Proc> list)
        {
            bool ok = true;
            foreach (Proc p in list)
            {
                if (p.Pid == Me || !Alive(p)) continue;
                IntPtr h = OpenProcess(Terminate, false, p.Pid);
                ok &= h != IntPtr.Zero && TerminateProcess(h, 1);
                if (h != IntPtr.Zero) CloseHandle(h);
            }
            return ok;
        }
    }

    /// <summary>The windows a person would call windows: those in Alt+Tab.</summary>
    static class AppWindows
    {
        delegate bool Visit(IntPtr h, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit f, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Visit f, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int what);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder name, int size);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint message, IntPtr a, IntPtr b);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);

        /// <summary>Window and the process it belongs to, from front to back.</summary>
        public static List<KeyValuePair<IntPtr, int>> All()
        {
            var list = new List<KeyValuePair<IntPtr, int>>();
            EnumWindows(delegate(IntPtr h, IntPtr d)
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || GetWindowTextLengthW(h) == 0) return true;
                if ((GetWindowLongPtr(h, -20).ToInt64() & 0x80) != 0) return true; // tool window
                int cloaked, pid;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0) cloaked = 0;
                GetWindowThreadProcessId(h, out pid);
                // Store apps are shown inside a frame that belongs to Windows.
                var name = new StringBuilder(64);
                GetClassNameW(h, name, 64);
                bool frameOfApp = name.ToString() == "ApplicationFrameWindow";
                // Hidden by Windows: an ordinary program is on another desktop, a store app is asleep.
                if (cloaked != 0 && (cloaked != 2 || frameOfApp || name.ToString() == "Windows.UI.Core.CoreWindow")) return true;
                if (frameOfApp)
                {
                    int frame = pid;
                    EnumChildWindows(h, delegate(IntPtr c, IntPtr x) { int o; GetWindowThreadProcessId(c, out o); if (o != frame) pid = o; return o == frame; }, IntPtr.Zero);
                }
                list.Add(new KeyValuePair<IntPtr, int>(h, pid));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static bool GoTo(IntPtr h)
        {
            if (!IsWindow(h)) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            IntPtr front = GetLastActivePopup(h); // "Save changes?" sits in a window of its own
            return SetForegroundWindow(IsWindowVisible(front) ? front : h);
        }

        /// <summary>The same as the cross in the corner: the program may ask to save first. False: Windows did not allow it.</summary>
        public static bool AskToClose(List<IntPtr> windows)
        {
            bool ok = true;
            foreach (IntPtr h in windows) if (IsWindow(h)) ok &= PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero);
            return ok;
        }

        public static bool AnyLeft(List<IntPtr> windows) { return windows.Exists(h => IsWindow(h) && IsWindowVisible(h)); }
    }
}
