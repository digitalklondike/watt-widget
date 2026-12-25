using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace WattWidget
{
    /// <summary>The settings window. Its layout is in Settings.xaml; every change applies at once.</summary>
    public class SettingsWindow : Window
    {
        public event Action Changed, PreviewRequested, ReportRequested, UpdateRequested;
        public event Action<bool> SensorRequested; // true: turn on
        public Version NewVersion; // null: nothing newer is known

        readonly Settings cfg;
        readonly Hardware hw;
        readonly FrameworkElement root;
        Action refresh = delegate { };
        bool refreshing;

        public SettingsWindow(Settings settings, Hardware hardware)
        {
            cfg = settings;
            hw = hardware;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true; // the widget itself is on top, so the settings must not open under it

            root = Ui.Load("Settings.xaml");
            // Scrolls on small screens instead of being cut off.
            Content = new ScrollViewer
            {
                Content = root,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = SystemParameters.WorkArea.Height - 20,
                Focusable = false
            };

            Find<FrameworkElement>("TitleBar").MouseLeftButtonDown += delegate { DragMove(); };
            Find<Button>("CloseButton").Click += delegate { Close(); };
            Find<Button>("PreviewButton").Click += delegate { if (PreviewRequested != null) PreviewRequested(); };
            Find<Button>("SiteButton").Click += delegate
            {
                if (NewVersion == null) Process.Start(Setup.Site + "/releases");
                else if (UpdateRequested != null) UpdateRequested();
            };
            Find<Button>("ReportButton").Click += delegate
            {
                if (ReportRequested != null) ReportRequested();
                Find<Button>("ReportButton").Content = L.T("sCopied");
            };
            Find<Button>("SensorButton").Click += delegate { if (SensorRequested != null) SensorRequested(!SensorWorks); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };

            BindSwitch("ShowPower", () => cfg.ShowPower, v => cfg.ShowPower = v);
            BindSwitch("ShowChart", () => cfg.ShowChart, v => cfg.ShowChart = v);
            BindSwitch("ShowPsu", () => cfg.ShowPsu, v => cfg.ShowPsu = v);
            BindSwitch("ShowCpu", () => cfg.ShowCpu, v => cfg.ShowCpu = v);
            BindSwitch("ShowGpu", () => cfg.ShowGpu, v => cfg.ShowGpu = v);
            BindSwitch("ShowRam", () => cfg.ShowRam, v => cfg.ShowRam = v);
            BindSwitch("Pinned", () => cfg.Pinned, v => cfg.Pinned = v);
            BindSwitch("Compact", () => cfg.Compact, v => cfg.Compact = v);
            BindSwitch("ClickThrough", () => cfg.ClickThrough, v => cfg.ClickThrough = v);
            BindSwitch("Notify", () => cfg.Notify, v => cfg.Notify = v);
            BindSwitch("Banner", () => cfg.Banner, v => cfg.Banner = v);
            BindSwitch("Sound", () => cfg.Sound, v => cfg.Sound = v);
            BindSwitch("Updates", () => cfg.Updates, v => cfg.Updates = v);
            BindSwitch("AutoStart", () => Setup.Current.Autostart, v => Controller.ToggleAutostart());

            BindChoice("Lang_", L.Codes, () => cfg.Language, v => cfg.Language = v);
            BindChoice("Theme_", new[] { "Dark", "Light", "Auto" }, () => cfg.Theme, v => cfg.Theme = v);

            BindChoice("Psu_", ("0 " + string.Join(" ", PsuDetector.Sizes)).Split(' '),
                () => cfg.PsuSource == "Saved" ? cfg.PsuWatts.ToString() : "0", v => PsuDetector.Choose(cfg, int.Parse(v)));

            BindPercent("Opacity", () => cfg.Opacity, v => cfg.Opacity = v);
            BindPercent("Blur", () => cfg.Blur, v => cfg.Blur = v);
            BindPercent("Color", () => cfg.ColorOpacity, v => cfg.ColorOpacity = v);

            Refresh();
        }

        /// <summary>The widget's own service is there and brings a temperature.</summary>
        bool SensorWorks { get { return SensorSetup.Installed && hw.HasCpuTemp; } }

        /// <summary>Shows the current settings, in the current theme and language.</summary>
        public void Refresh()
        {
            if (refreshing) return;
            refreshing = true;
            try
            {
                Title = L.T("mSettings");
                Ui.Dress(root, Theme.For(cfg.Theme));
                Find<TextBlock>("VersionText").Text = L.T("sVersion", Setup.ThisVersion.ToString(2));
                Find<Button>("ReportButton").Content = L.T("sReport");
                Find<Button>("SiteButton").Content = NewVersion == null ? L.T("sUpdates") : L.T("updateTo", Updater.Short(NewVersion));

                Found("Cpu", hw.CpuName, L.T(hw.CpuRunsAtMax ? "normalTo" : "alarmFrom", hw.CpuRunsAtMax ? hw.CpuMax : hw.CpuLimit(100)));
                Found("Gpu", hw.GpuName, hw.DiscreteGpu ? L.T("alarmFrom", hw.GpuLimit) : L.T("builtIn"));
                Found("Psu", cfg.Laptop ? "" : cfg.PsuSource == "Usb" ? cfg.PsuModel : L.T("sPower"), cfg.PsuKnown ? L.T("psuRating", cfg.PsuWatts) : L.T("psuUnknown"));
                bool names = cfg.Laptop || cfg.PsuSource == "Usb"; // nothing to pick
                Find<FrameworkElement>("PsuChoice").Visibility = names ? Visibility.Collapsed : Visibility.Visible;
                string note = names ? "" : L.T(cfg.PsuSource == "Saved" ? "psuPicked" : cfg.PsuSource == "Board" ? "psuBoard" : "psuPick");
                if (!hw.HasCpuTemp) note = (note + " " + L.T(hw.SensorPossible ? "canTurnOn" : "needSensor")).Trim();
                var sensor = Find<Button>("SensorButton");
                sensor.Visibility = SensorSetup.Installed || hw.SensorPossible && !hw.HasCpuTemp ? Visibility.Visible : Visibility.Collapsed;
                sensor.Content = L.T(SensorWorks ? "tOff" : "tOn");
                var text = Find<TextBlock>("FoundNote");
                text.Text = note;
                text.Visibility = note == "" ? Visibility.Collapsed : Visibility.Visible;

                refresh();
                // The last visible block cannot be switched off; details of a hidden block are inactive.
                foreach (string name in new[] { "ShowPower", "ShowCpu", "ShowGpu", "ShowRam" })
                {
                    var box = Find<CheckBox>(name);
                    box.IsEnabled = cfg.BlocksShown > 1 || box.IsChecked != true;
                }
                Find<CheckBox>("ShowChart").IsEnabled = Find<CheckBox>("ShowPsu").IsEnabled = cfg.ShowPower;
                bool solid = cfg.Opacity >= 1; // nothing shows through, so there is nothing to blur
                Find<Slider>("BlurSlider").IsEnabled = !solid;
                Find<Slider>("BlurSlider").Opacity = solid ? 0.4 : 1;
                if (solid) Find<TextBlock>("BlurValue").Text = L.T("blurNeeds");
                if (cfg.Laptop) Find<CheckBox>("ShowPsu").IsEnabled = false;
            }
            finally { refreshing = false; }
        }

        /// <summary>On a small screen the window scrolls: bring the choice of the power supply into view.</summary>
        public void GoToPsu()
        {
            Dispatcher.BeginInvoke(new Action(Find<FrameworkElement>("FoundNote").BringIntoView), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        void Change(Action set)
        {
            if (refreshing) return;
            set();
            if (Changed != null) Changed(); // the controller applies the change and calls Refresh
        }

        void BindSwitch(string name, Func<bool> get, Action<bool> set)
        {
            var box = Find<CheckBox>(name);
            box.Checked += delegate { Change(() => set(true)); };
            box.Unchecked += delegate { Change(() => set(false)); };
            refresh += delegate { box.IsChecked = get(); };
        }

        void BindChoice(string prefix, string[] values, Func<string> get, Action<string> set)
        {
            foreach (string value in values)
            {
                string v = value;
                var option = Find<RadioButton>(prefix + v);
                option.Checked += delegate { Change(() => set(v)); };
                refresh += delegate { option.IsChecked = get() == v; };
            }
        }

        void BindPercent(string name, Func<double> get, Action<double> set)
        {
            var slider = Find<Slider>(name + "Slider");
            var text = Find<TextBlock>(name + "Value");
            slider.ValueChanged += delegate { Change(() => set(Math.Round(slider.Value) / 100)); };
            refresh += delegate { slider.Value = get() * 100; text.Text = Math.Round(get() * 100) + "%"; };
        }

        /// <summary>One line of what the program found out by itself; an unknown part has no line.</summary>
        void Found(string part, string name, string value)
        {
            Find<TextBlock>(part + "Name").Text = name;
            Find<TextBlock>(part + "Value").Text = value;
            Find<FrameworkElement>(part + "Row").Visibility = name == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        T Find<T>(string name) where T : class
        {
            var found = root.FindName(name) as T;
            if (found == null) throw new InvalidOperationException("Settings.xaml has no " + name);
            return found;
        }
    }
}
