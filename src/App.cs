using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("Watt Widget")]
[assembly: AssemblyProduct("Watt Widget")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace WattWidget
{
    public class WidgetWindow : Window
    {
        public readonly WidgetView View;
        public event Action Moved;
        const double MaxBlur = 30; // in WPF units; more only turns into an even colour
        bool clickThrough, blurMissing;
        double blur;
        Backdrop backdrop;

        public WidgetWindow(Settings cfg)
        {
            View = new WidgetView(cfg);
            Title = "Watt Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Content = View;
            SourceInitialized += delegate { ApplyStyles(); };
            MouseLeftButtonDown += OnPress;
            LocationChanged += delegate { UpdateBlur(); };
            IsVisibleChanged += delegate { UpdateBlur(); };
            SizeChanged += delegate { Dispatcher.BeginInvoke(new Action(UpdateBlur), DispatcherPriority.Loaded); };
            Closed += delegate { if (backdrop != null) backdrop.Dispose(); backdrop = null; };
        }

        /// <summary>See-through or not, and how strongly to blur what shows through.</summary>
        public void SetGlass(double opacity, double blurBehind)
        {
            if (Opacity == opacity && blur == blurBehind) return;
            Opacity = opacity;
            blur = blurBehind;
            UpdateBlur();
        }

        /// <summary>Keeps the blur right under the widget, in the same place and shape.</summary>
        void UpdateBlur()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            bool on = blur > 0 && Opacity < 1 && IsVisible && h != IntPtr.Zero && !blurMissing && Theme.WindowsAllowsGlass();
            if (!on) { if (backdrop != null) backdrop.Hide(); return; }
            if (backdrop == null)
            {
                try { backdrop = Backdrop.Create(); }
                catch (Exception) { /* a Windows without the composition engine */ }
                if (backdrop == null) { blurMissing = true; return; }
            }
            Int32Rect r = NativeWindow.Bounds(h);
            double k = r.Width / View.Width; // screen pixels in a WPF unit
            if (r.Width > 0) backdrop.Place(h, r.X, r.Y, r.Width, r.Height, View.CornerRadius * k, blur * MaxBlur * k);
        }

        void OnPress(object sender, MouseButtonEventArgs e)
        {
            if (View.HandleClick(e.GetPosition(View))) return;
            DragMove();
            KeepOnScreen();
            if (Moved != null) Moved();
        }

        public void SetClickThrough(bool on) { clickThrough = on; ApplyStyles(); }

        void ApplyStyles() { NativeWindow.MakeOverlay(this, clickThrough); }

        public void SetPinned(bool on) { Topmost = on; View.InvalidateVisual(); }

        /// <summary>Another always-on-top window may have covered the widget: go back above it.</summary>
        public void BringUp() { NativeWindow.Raise(this, Topmost); UpdateBlur(); }

        /// <summary>Brings the widget back if its monitor was unplugged or it was dragged past an edge.</summary>
        public void KeepOnScreen()
        {
            UpdateLayout();
            Rect area = ScreenArea();
            Left = Math.Max(area.Left, Math.Min(Left, area.Right - View.Width));
            Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - View.Height));
        }

        /// <summary>Work area of the monitor the widget is on.</summary>
        public Rect ScreenArea()
        {
            return NativeWindow.ScreenArea(Left + View.Width / 2, Top + View.Height / 2);
        }
    }

    public class Controller
    {
        readonly Settings cfg;
        readonly bool saveSettings;
        readonly SensorReader sensors = new SensorReader();
        readonly Alerts alerts = new Alerts();
        readonly WidgetWindow win;
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        readonly Drawing.Icon calmIcon, alarmIcon;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        SettingsWindow settingsWindow;
        readonly BannerWindow banner = new BannerWindow();
        readonly Chime chime = new Chime();
        static readonly TimeSpan Snooze = TimeSpan.FromMinutes(10), SoundEvery = TimeSpan.FromSeconds(20);
        readonly DateTime[] snoozedUntil = new DateTime[3];
        DateTime lastSound;
        readonly DispatcherTimer previewEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        double gpuMaxWatts = double.NaN;
        bool psuChecked;
        int nearLimit; // seconds in a row
        int bannerFor = -1; // 0 = power supply, 1 = processor, 2 = graphics card
        bool reading;
        Sample last;
        readonly Updater updater = new Updater();
        readonly DispatcherTimer updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; // then twice a day
        Version newVersion; // null: nothing newer is known
        bool updating, updateFailed;

        public Controller(Settings settings, bool persist)
        {
            cfg = settings;
            cfg.Normalize();
            cfg.Laptop = sensors.Hardware.Laptop;
            saveSettings = persist;
            L.Use(cfg.Language);

            win = new WidgetWindow(cfg);
            win.SetGlass(cfg.Opacity, cfg.Blur);
            if (double.IsNaN(cfg.Left) || double.IsNaN(cfg.Top))
            {
                Rect area = SystemParameters.WorkArea;
                win.Left = area.Right - win.View.Width - 20;
                win.Top = area.Top + 20;
            }
            else { win.Left = cfg.Left; win.Top = cfg.Top; }

            win.SetPinned(cfg.Pinned);
            win.SetClickThrough(cfg.ClickThrough);
            win.Moved += SavePlace;
            win.View.PinClicked += delegate { cfg.Pinned = !cfg.Pinned; ApplySettings(); };
            win.View.CompactClicked += delegate { cfg.Compact = !cfg.Compact; ApplySettings(); };
            win.View.HideClicked += delegate { SetVisible(false); };
            win.View.SettingsClicked += OpenSettings;
            win.View.NoticeAccepted += Update;
            win.View.NoticeClosed += CloseNotice;
            win.MouseRightButtonUp += delegate { tray.ContextMenuStrip.Show(Forms.Cursor.Position); };
            alerts.BecameCritical += Notify;
            banner.Dismissed += DismissBanner;
            previewEnd.Tick += delegate { EndPreview(); };

            calmIcon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            alarmIcon = MakeAlarmIcon();
            tray.Icon = calmIcon;
            tray.Text = "Watt Widget";
            tray.ContextMenuStrip = BuildMenu();
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button != Forms.MouseButtons.Left) return;
                // Not pinned: the widget may sit under other windows, so a click raises it instead of hiding.
                if (win.IsVisible && cfg.Pinned) SetVisible(false); else SetVisible(true);
            };
            tray.Visible = true;

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate
            {
                win.Dispatcher.BeginInvoke(new Action(delegate { if (win.IsVisible) win.KeepOnScreen(); }));
            };

            Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate
            {
                // Windows switched between light and dark
                win.Dispatcher.BeginInvoke(new Action(delegate { if (cfg.Theme == "Auto") ApplySettings(); }));
            };

            if (cfg.Visible) SetVisible(true);
            timer.Tick += delegate { Tick(); };
            timer.Start();

            updateTimer.Tick += delegate { updateTimer.Interval = TimeSpan.FromHours(12); LookForUpdate(); };
            if (saveSettings) { updater.CleanUp(); updateTimer.Start(); }
        }

        async void Tick()
        {
            if (reading) return; // a slow driver call must not pile up
            reading = true;
            try
            {
                Sample s = await Task.Run(() => sensors.Read());
                PowerModel.Apply(s, cfg);
                if (SizePsu(s)) PowerModel.Apply(s, cfg);
                last = s;
                alerts.Apply(s, cfg);
                win.View.Update(s);
                UpdateBanner(s);

                bool critical = s.Cpu == Level.Critical || s.Gpu == Level.Critical || s.Psu == Level.Critical || s.Ram == Level.Critical;
                win.SetGlass(critical ? 1 : cfg.Opacity, cfg.Blur); // an alarm must not be half invisible
                tray.Icon = critical ? alarmIcon : calmIcon;
                string tip = L.T("tip") + " ≈ " + WidgetView.Number(s.WallWatts) + " " + L.T("w") + "\n"
                    + "CPU " + WidgetView.Number(s.CpuLoad) + "%  " + WidgetView.Temp(s.CpuTemp) + "\n"
                    + "GPU " + WidgetView.Number(s.GpuLoad) + "%  " + WidgetView.Temp(s.GpuTemp);
                tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip; // Windows limit
                if (win.IsVisible && cfg.Pinned) win.BringUp();
            }
            catch (Exception e) { Log.Once(e); } // one bad reading on unusual hardware must not close the program
            finally { reading = false; }
        }

        // ---------- actions ----------

        public void SetVisible(bool on)
        {
            if (on) { win.Show(); win.KeepOnScreen(); win.BringUp(); } else win.Hide();
            cfg.Visible = on;
            Save();
        }

        /// <summary>Applies everything the user can change, right away.</summary>
        public void ApplySettings()
        {
            cfg.Normalize();
            L.Use(cfg.Language);
            double right = win.Left + win.View.Width, oldWidth = win.View.Width;
            win.View.ApplySettings();
            if (win.View.Width != oldWidth) win.Left = right - win.View.Width; // resize around the right edge, where the button is
            if (win.IsVisible) win.KeepOnScreen();
            win.SetPinned(cfg.Pinned);
            win.SetClickThrough(cfg.ClickThrough);
            win.SetGlass(cfg.Opacity, cfg.Blur);
            win.BringUp();
            LabelMenu();
            ShowNewVersion();
            if (settingsWindow != null) settingsWindow.Refresh();
            SavePlace();
        }

        public void OpenSettings()
        {
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow(cfg, sensors.Hardware);
                settingsWindow.Changed += ApplySettings;
                settingsWindow.PreviewRequested += PreviewAlert;
                settingsWindow.ReportRequested += CopyReport;
                settingsWindow.UpdateRequested += Update;
                settingsWindow.NewVersion = newVersion;
                settingsWindow.Refresh();
                settingsWindow.Closed += delegate { settingsWindow = null; };
                settingsWindow.Show();
            }
            settingsWindow.Activate();
        }

        void CopyReport()
        {
            try { Clipboard.SetText(Report()); }
            catch (System.Runtime.InteropServices.COMException) { /* another program is holding the clipboard */ }
        }

        /// <summary>What a bug report needs: the parts and what could be read from them. Nothing personal; "n/a" = not read.</summary>
        public string Report()
        {
            Hardware h = sensors.Hardware;
            Sample s = last ?? new Sample();
            Func<double, string> n = v => double.IsNaN(v) ? "n/a" : Math.Round(v, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return "Watt Widget " + Setup.ThisVersion.ToString(3) + ", Windows " + Environment.OSVersion.Version + (h.Laptop ? ", laptop" : ", desktop")
                + "\nCPU: " + h.CpuName + ", load " + n(s.CpuLoad) + " %, " + n(s.CpuTemp) + " C, " + n(s.CpuWatts) + " W, alarm at " + n(s.CpuLimit) + " C"
                + "\nGPU: " + h.GpuName + (s.DiscreteGpu ? "" : " (built in)") + ", load " + n(s.GpuLoad) + " %, " + n(s.GpuTemp) + " C, " + n(s.GpuWatts) + " W, alarm at " + n(s.GpuLimit) + " C"
                + "\nPower supply: " + (h.Laptop ? "n/a" : cfg.PsuWatts + " W, " + cfg.PsuSource + " " + cfg.PsuModel).TrimEnd()
                + "\nRAM: " + n(s.RamUsedGb) + " of " + n(s.RamTotalGb) + " GB";
        }

        // ---------- new versions ----------

        async void LookForUpdate()
        {
            if (!cfg.Updates || updating) return;
            try
            {
                Version v = await Task.Run(() => updater.Latest());
                if (v != null && v > Setup.ThisVersion) Offer(v);
            }
            catch (System.Net.WebException) { /* no internet; there is another try later */ }
            catch (Exception e) { Log.Once(e); }
        }

        /// <summary>Tells about a new version in the widget, the menu and the settings.</summary>
        public void Offer(Version v)
        {
            newVersion = v;
            ShowNewVersion();
            if (settingsWindow != null) { settingsWindow.NewVersion = v; settingsWindow.Refresh(); }
        }

        void ShowNewVersion()
        {
            if (updating) return;
            string v = newVersion == null ? "" : Updater.Short(newVersion);
            update.Visible = newVersion != null;
            update.Text = L.T("updateTo", v);
            if (newVersion == null || !cfg.Updates || cfg.SkipVersion == v) Notice(null, null, null);
            else Notice(L.T("newVersion", v), v, L.T("update"));
        }

        void Notice(string text, string shortText, string button)
        {
            win.View.SetNotice(text, shortText, button);
            if (win.IsVisible) win.KeepOnScreen();
        }

        /// <summary>The cross: this version is not mentioned in the widget again, the next one is.</summary>
        void CloseNotice()
        {
            if (newVersion != null) cfg.SkipVersion = Updater.Short(newVersion);
            if (updating) Notice(null, null, null); else ShowNewVersion();
            Save();
        }

        async void Update()
        {
            if (updating || newVersion == null) return;
            // Not installed, or the last try failed: the page has the file and the instructions.
            if (!Setup.Current.RunsFromHere || updateFailed) { System.Diagnostics.Process.Start(Setup.Site + "/releases/latest"); return; }
            updating = true;
            string v = Updater.Short(newVersion);
            try
            {
                int shown = -1;
                Action<double> progress = p =>
                {
                    int percent = (int)(p * 100);
                    if (percent / 5 == shown) return;
                    shown = percent / 5;
                    win.Dispatcher.BeginInvoke(new Action(delegate { if (updating) Notice(L.T("loading", v, percent), percent + "%", null); }));
                };
                progress(0);
                await Task.Run(() => updater.Download(newVersion, progress));
                Notice(L.T("installing", v), v, null);
                updater.Start(); // it asks this copy to quit
            }
            catch (Exception e)
            {
                Log.Once(e);
                updating = false;
                updateFailed = true;
                Notice(L.T("updateFail"), v, L.T("openSite"));
            }
        }

        // ---------- alerts ----------

        void Notify(string title, string advice)
        {
            if (cfg.Notify) QuietToast.Show(tray, title, advice);
        }

        /// <summary>The banner and the sound are for what can really hurt: power supply first, then overheating.</summary>
        void UpdateBanner(Sample s)
        {
            DateTime time = DateTime.UtcNow;
            Level[] levels = { s.Psu, s.Cpu, s.Gpu };
            int danger = -1;
            for (int i = 0; i < levels.Length && danger < 0; i++)
                if (levels[i] == Level.Critical && time >= snoozedUntil[i]) danger = i;

            bool isNew = danger >= 0 && danger != bannerFor;
            bannerFor = danger;
            if (danger < 0 || !cfg.Banner) { if (!previewEnd.IsEnabled) banner.Dismiss(); }
            else
            {
                previewEnd.Stop(); // a real alarm takes over the example
                string[] text = danger == 0 ? Alerts.PsuText(s) : danger == 1 ? Alerts.CpuText(s) : Alerts.GpuText(s);
                banner.Present(text[0], text[1], win.ScreenArea());
            }

            // Repeats only while the banner is there to be answered; never more often than every 20 seconds.
            if (danger >= 0 && cfg.Sound && (isNew || cfg.Banner) && time - lastSound >= SoundEvery)
            {
                lastSound = time;
                chime.Play();
            }
        }

        /// <summary>"Got it": quiet for ten minutes, then a reminder if it is still critical.</summary>
        public void DismissBanner()
        {
            previewEnd.Stop();
            if (bannerFor >= 0) snoozedUntil[bannerFor] = DateTime.UtcNow + Snooze;
            bannerFor = -1;
            banner.Dismiss();
        }

        /// <summary>Shows what an alarm looks and sounds like. The widget and its numbers stay as they are.</summary>
        public void PreviewAlert()
        {
            if (cfg.Sound) chime.Play();
            if (bannerFor >= 0 && cfg.Banner) return; // a real one is on screen
            Rect area = settingsWindow == null ? win.ScreenArea()
                : NativeWindow.ScreenArea(settingsWindow.Left + settingsWindow.ActualWidth / 2, settingsWindow.Top + settingsWindow.ActualHeight / 2);
            banner.Present(L.T("exampleTitle"), L.T("exampleText"), area);
            previewEnd.Stop();
            previewEnd.Start();
        }

        void EndPreview()
        {
            previewEnd.Stop();
            banner.Dismiss();
        }

        // ---------- power supply ----------

        /// <summary>
        /// Looks at the power supply at every start and when the graphics card shows up. An estimate also corrects itself:
        /// if the computer keeps running near the supposed limit, the unit is evidently bigger than that.
        /// </summary>
        bool SizePsu(Sample s)
        {
            if (cfg.Laptop) return false;
            bool changed = !psuChecked || !double.IsNaN(s.GpuMaxWatts) && s.GpuMaxWatts != gpuMaxWatts;
            psuChecked = true;
            if (!double.IsNaN(s.GpuMaxWatts)) gpuMaxWatts = s.GpuMaxWatts;

            nearLimit = !cfg.PsuKnown && !s.Rough && s.DcWatts > cfg.PsuWatts * 0.9 ? nearLimit + 1 : 0;
            if (nearLimit >= 10 && s.DcWatts > cfg.PsuProven)
            {
                nearLimit = 0;
                cfg.PsuProven = (int)s.DcWatts;
                changed = true;
            }
            if (!changed) return false;

            PsuDetector.Detect(cfg, gpuMaxWatts, sensors.Hardware.StrongCpu, PsuDetector.UsbDevices());
            Save();
            if (settingsWindow != null) settingsWindow.Refresh();
            win.View.InvalidateVisual();
            return true;
        }

        Drawing.Icon MakeAlarmIcon()
        {
            using (var bmp = new Drawing.Bitmap(32, 32))
            using (var g = Drawing.Graphics.FromImage(bmp))
            using (var red = new Drawing.SolidBrush(Drawing.Color.FromArgb(235, 48, 28)))
            {
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(red, 1, 1, 30, 30);
                g.FillRectangle(Drawing.Brushes.White, 14, 7, 4, 12);
                g.FillEllipse(Drawing.Brushes.White, 13.5f, 21, 5, 5);
                return Drawing.Icon.FromHandle(bmp.GetHicon());
            }
        }

        void SavePlace() { cfg.Left = win.Left; cfg.Top = win.Top; Save(); }
        void Save() { if (saveSettings) cfg.Save(); }

        public void Quit()
        {
            timer.Stop();
            banner.Close();
            chime.Dispose();
            tray.Visible = false;
            tray.Dispose();
            Application.Current.Shutdown();
        }

        // ---------- tray menu ----------

        Forms.ToolStripMenuItem show, pin, compact, through, options, auto, update, exit;

        Forms.ContextMenuStrip BuildMenu()
        {
            show = Item(delegate { SetVisible(!win.IsVisible); });
            pin = Item(delegate { cfg.Pinned = !cfg.Pinned; ApplySettings(); });
            compact = Item(delegate { cfg.Compact = !cfg.Compact; ApplySettings(); });
            through = Item(delegate { cfg.ClickThrough = !cfg.ClickThrough; ApplySettings(); });
            options = Item(delegate { OpenSettings(); });
            auto = Item(delegate { ToggleAutostart(); if (settingsWindow != null) settingsWindow.Refresh(); });
            update = Item(delegate { Update(); });
            update.Visible = false;
            exit = Item(delegate { Quit(); });
            LabelMenu();

            var m = new Forms.ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false, ShowCheckMargin = true };
            m.Items.AddRange(new Forms.ToolStripItem[] { show, pin, compact, through, new Forms.ToolStripSeparator(),
                options, auto, update, new Forms.ToolStripSeparator(), exit });
            m.Opening += delegate
            {
                show.Checked = win.IsVisible;
                pin.Checked = cfg.Pinned;
                compact.Checked = cfg.Compact;
                through.Checked = cfg.ClickThrough;
                auto.Checked = Setup.Current.Autostart;
            };
            return m;
        }

        void LabelMenu()
        {
            show.Text = L.T("mShow"); pin.Text = L.T("mPin"); compact.Text = L.T("mCompact"); through.Text = L.T("mThrough");
            options.Text = L.T("mSettings"); auto.Text = L.T("mAuto"); exit.Text = L.T("mExit");
        }

        public static void ToggleAutostart()
        {
            try { Setup.Current.Autostart = !Setup.Current.Autostart; }
            catch (Exception e) { Forms.MessageBox.Show(L.T("autoError", e.Message), "Watt Widget"); }
        }

        static Forms.ToolStripMenuItem Item(EventHandler click)
        {
            var i = new Forms.ToolStripMenuItem { ForeColor = Drawing.Color.White, Padding = new Forms.Padding(0, 4, 0, 4) };
            i.Click += click;
            return i;
        }
    }

    class DarkColors : Forms.ProfessionalColorTable
    {
        static readonly Drawing.Color Back = Drawing.Color.FromArgb(23, 23, 25), Hot = Drawing.Color.FromArgb(52, 52, 56);
        public override Drawing.Color ToolStripDropDownBackground { get { return Back; } }
        public override Drawing.Color ImageMarginGradientBegin { get { return Back; } }
        public override Drawing.Color ImageMarginGradientMiddle { get { return Back; } }
        public override Drawing.Color ImageMarginGradientEnd { get { return Back; } }
        public override Drawing.Color MenuBorder { get { return Hot; } }
        public override Drawing.Color MenuItemBorder { get { return Hot; } }
        public override Drawing.Color MenuItemSelected { get { return Hot; } }
        public override Drawing.Color SeparatorDark { get { return Hot; } }
        public override Drawing.Color SeparatorLight { get { return Hot; } }
    }

    class DarkRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Drawing.Color.FromArgb(170, 170, 175);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            Drawing.Rectangle r = e.ImageRectangle;
            e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new Drawing.SolidBrush(Drawing.Color.FromArgb(47, 158, 110)))
                e.Graphics.FillEllipse(b, r.X + r.Width / 2f - 3.5f, r.Y + r.Height / 2f - 3.5f, 7, 7);
        }
    }

    /// <summary>Notes what went wrong in error.txt next to the settings, for a bug report. Nothing is ever sent.</summary>
    static class Log
    {
        static string lastText;

        public static void Once(Exception e)
        {
            string text = e.ToString();
            if (text == lastText) return;
            lastText = text;
            try
            {
                System.IO.Directory.CreateDirectory(Settings.Folder);
                System.IO.File.WriteAllText(System.IO.Path.Combine(Settings.Folder, "error.txt"),
                    DateTime.Now.ToString("s") + "  Watt Widget " + Setup.ThisVersion + ", Windows " + Environment.OSVersion.Version + "\r\n" + text);
            }
            catch (Exception) { }
        }
    }

    static class Program
    {
        const string InstanceName = "WattWidget.Instance", ShowName = "WattWidget.Show", QuitName = "WattWidget.Quit";

        /// <summary>
        /// No arguments: installs, updates or runs, whatever is needed. --install [--no-autostart]: installs without questions.
        /// --update: gets the latest release right away. --uninstall [--quiet]: removes. --test: runs right here, without settings.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Log.Once((Exception)e.ExceptionObject); };
            Func<string, bool> has = a => Array.IndexOf(args, a) >= 0;
            bool test = has("--test"), quiet = has("--quiet") || has("--install");
            Settings cfg = test ? new Settings() : Settings.Load();
            L.Use(cfg.Language);
            if (!test)
            {
                try
                {
                    if (has("--uninstall")) return Remove(quiet);
                    if (has("--update")) return UpdateNow();
                    if (!Setup.Current.RunsFromHere && !ContinueHere(has("--install"), !has("--no-autostart"))) return 0;
                }
                catch (Exception e)
                {
                    Log.Once(e);
                    if (!quiet) Say(L.T("setupError", e.Message));
                    return 1;
                }
            }
            return Run(cfg, !test);
        }

        /// <summary>For a file that was just downloaded. False: the installed copy has taken over.</summary>
        static bool ContinueHere(bool install, bool autostart)
        {
            Setup setup = Setup.Current;
            if (!setup.Installed)
            {
                if (Running && !install) return true; // running without installation: Run will bring it to the front
                if (!install)
                {
                    var w = new WelcomeWindow();
                    w.ShowDialog();
                    if (w.Choice == WelcomeWindow.Answer.JustRun) return true;
                    if (w.Choice == WelcomeWindow.Answer.Cancel) return false;
                    autostart = w.Autostart;
                }
                StopRunning();
                setup.Install();
                setup.Autostart = autostart;
            }
            else if (setup.IsUpdate)
            {
                StopRunning();
                setup.Install();
            }
            setup.Start();
            return false;
        }

        static int UpdateNow()
        {
            var updater = new Updater();
            Version v = updater.Latest();
            if (v == null || v <= Setup.ThisVersion) return 0;
            updater.Download(v, delegate { });
            updater.Start();
            return 0;
        }

        static int Remove(bool quiet)
        {
            StopRunning();
            Setup.Current.Uninstall();
            if (!quiet) Say(L.T("removed"));
            Setup.Current.FinishRemoval();
            return 0;
        }

        static void Say(string text) { Forms.MessageBox.Show(text, "Watt Widget"); }

        static bool Running
        {
            get
            {
                Mutex m;
                if (!Mutex.TryOpenExisting(InstanceName, out m)) return false;
                m.Dispose();
                return true;
            }
        }

        /// <summary>Asks a running copy to close and waits for it.</summary>
        static void StopRunning()
        {
            EventWaitHandle quit;
            if (EventWaitHandle.TryOpenExisting(QuitName, out quit)) using (quit) quit.Set();
            for (int i = 0; Running; i++)
            {
                if (i == 40) throw new InvalidOperationException(L.T("stillRuns"));
                Thread.Sleep(250);
            }
        }

        static int Run(Settings cfg, bool persist)
        {
            bool first;
            using (var mutex = new Mutex(true, InstanceName, out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName))
            {
                if (!first) { show.Set(); return 0; } // already running: just show it

                var app = Application.Current ?? new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var controller = new Controller(cfg, persist);
                When(show, app, () => controller.SetVisible(true));
                When(quit, app, controller.Quit);
                app.Run();
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        static void When(WaitHandle signal, Application app, Action action)
        {
            ThreadPool.RegisterWaitForSingleObject(signal, delegate { app.Dispatcher.BeginInvoke(action); }, null, Timeout.Infinite, false);
        }
    }
}
