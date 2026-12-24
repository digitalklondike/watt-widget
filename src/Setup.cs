using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace WattWidget
{
    /// <summary>
    /// Installs, updates and removes the program. There is no separate installer: the exe copies itself into the user's
    /// own folder, so no administrator rights are needed and nothing outside the user's profile is touched.
    /// </summary>
    public class Setup
    {
        const string Name = "WattWidget", Title = "Watt Widget";
        public const string Site = "https://github.com/digitalklondike/watt-widget";

        // Tests point these somewhere else.
        public string Folder = Settings.Folder;
        public string StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        public string Root = @"Software\Microsoft\Windows\CurrentVersion";

        public static readonly Setup Current = new Setup();
        public static readonly string ThisExe = Assembly.GetExecutingAssembly().Location;
        public static readonly Version ThisVersion = Assembly.GetExecutingAssembly().GetName().Version;

        public string Exe { get { return Path.Combine(Folder, Name + ".exe"); } }
        string Shortcut { get { return Path.Combine(StartMenu, Title + ".lnk"); } }
        string RunKey { get { return Root + @"\Run"; } }
        string ApprovedKey { get { return Root + @"\Explorer\StartupApproved\Run"; } }
        string UninstallKey { get { return Root + @"\Uninstall\" + Name; } }

        public bool Installed { get { return File.Exists(Exe); } }
        public bool RunsFromHere { get { return string.Equals(ThisExe, Exe, StringComparison.OrdinalIgnoreCase); } }

        /// <summary>This file is newer than the installed one, or another build of the same version.</summary>
        public bool IsUpdate
        {
            get
            {
                Version there;
                if (!Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion, out there)) return true;
                if (ThisVersion != there) return ThisVersion > there;
                return !File.ReadAllBytes(ThisExe).SequenceEqual(File.ReadAllBytes(Exe));
            }
        }

        /// <summary>Installs this very file, or updates what is installed. Autostart stays as it is.</summary>
        public void Install()
        {
            if (!RunsFromHere)
            {
                Directory.CreateDirectory(Folder);
                byte[] me = File.ReadAllBytes(ThisExe);
                Patiently(() => File.WriteAllBytes(Exe, me)); // the old version may need a moment to let go of the file
            }
            MakeShortcut();
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Title);
                k.SetValue("DisplayVersion", ThisVersion.ToString(3));
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("Publisher", "digitalklondike");
                k.SetValue("URLInfoAbout", Site);
                k.SetValue("InstallLocation", Folder);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + Exe + "\" --uninstall --quiet");
                k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        public void Start() { Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true, WorkingDirectory = Folder }); }

        /// <summary>Removes everything Install and the program itself have made. Call FinishRemoval right before leaving.</summary>
        public void Uninstall()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(Name, false);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true)) if (k != null) k.DeleteValue(Name, false);
            Registry.CurrentUser.DeleteSubKey(UninstallKey, false);
            File.Delete(Shortcut);
            File.Delete(Path.Combine(Folder, "settings.ini"));
            File.Delete(Path.Combine(Folder, "error.txt"));
        }

        /// <summary>A running program cannot delete its own file, so the command line does it a moment later.</summary>
        public void FinishRemoval()
        {
            if (!Installed) return;
            string command = "for /l %i in (1,1,30) do if exist \"" + Exe + "\" (del /q \"" + Exe + "\" 2>nul & ping -n 2 127.0.0.1 >nul)"
                + " & rd \"" + Folder + "\""; // rd without /s: a folder with anybody else's files stays
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /s /c \"" + command + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath()
            });
        }

        // ---------- start with Windows ----------

        /// <summary>
        /// Also honest when autostart was switched off in Task Manager or Windows Settings: they leave the entry
        /// in place and mark it as disabled in another key, where an odd first byte means "off".
        /// </summary>
        public bool Autostart
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (k == null || k.GetValue(Name) == null) return false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var mark = k == null ? null : k.GetValue(Name) as byte[];
                    return mark == null || mark.Length == 0 || mark[0] % 2 == 0;
                }
            }
            set
            {
                if (value && !Installed) Install(); // the downloaded file may be moved or deleted, the installed one stays
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue(Name, "\"" + Exe + "\""); else k.DeleteValue(Name, false);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                    if (k != null) k.DeleteValue(Name, false);
            }
        }

        // ---------- helpers ----------

        void MakeShortcut()
        {
            Directory.CreateDirectory(StartMenu);
            Type shell = Type.GetTypeFromProgID("WScript.Shell");
            if (shell == null) return; // switched off by an administrator; the program works without a shortcut
            object link = shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, Activator.CreateInstance(shell), new object[] { Shortcut });
            Type t = link.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Exe });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Folder });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        static void Patiently(Action write)
        {
            for (int i = 0; ; i++)
            {
                try { write(); return; }
                catch (IOException) { if (i == 20) throw; Thread.Sleep(250); }
            }
        }
    }
}
