using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace WattWidget
{
    /// <summary>What the settings and welcome windows share: controls, colours and texts.</summary>
    static class Ui
    {
        public static FrameworkElement Load(string file)
        {
            return (FrameworkElement)XamlReader.Parse(Resource(file).Replace("<!--Styles-->", Resource("Styles.xaml")));
        }

        /// <summary>Applies the current language and a theme.</summary>
        public static void Dress(FrameworkElement root, Theme t)
        {
            foreach (string key in L.Keys) root.Resources[key] = L.T(key);
            root.Resources["Body"] = new SolidColorBrush(t.Body);
            root.Resources["Card"] = new SolidColorBrush(t.Card);
            root.Resources["Rim"] = new LinearGradientBrush(t.RimTop, t.RimBottom, 90);
            root.Resources["Ink"] = t.Text.Ink;
            root.Resources["Soft"] = t.Text.Soft;
            root.Resources["Well"] = t.IsLight ? Theme.Solid(255, 238, 237, 235) : Theme.Solid(255, 38, 38, 42);
            root.Resources["Off"] = t.IsLight ? Theme.Solid(255, 204, 202, 200) : Theme.Solid(255, 72, 72, 78);
            root.Resources["Accent"] = Theme.Solid(255, 47, 158, 110);
        }

        static string Resource(string name)
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name))) return r.ReadToEnd();
        }
    }

    /// <summary>Explains what is needed for the processor temperature and turns it on after a yes.</summary>
    public class SensorWindow : Window
    {
        readonly FrameworkElement root;
        bool busy;
        public Func<bool, int> Ask = SensorSetup.Ask; // replaced in tests

        public SensorWindow(string theme)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Content = root = Ui.Load("Sensor.xaml");
            Ui.Dress(root, Theme.For(theme));
            Title = L.T("tTitle");
            ((FrameworkElement)root.FindName("TitleBar")).MouseLeftButtonDown += delegate { DragMove(); };
            Button("CloseButton").Click += delegate { Close(); };
            Button("NoButton").Click += delegate { Close(); };
            Button("YesButton").Click += delegate { TurnOn(); };
            PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            Say("tAbout", SensorSetup.DriverInstalled ? "tHowReady" : "tHow", "turnOn");
        }

        System.Windows.Controls.Button Button(string name) { return (System.Windows.Controls.Button)root.FindName(name); }

        void Say(string main, string more, string button)
        {
            ((System.Windows.Controls.TextBlock)root.FindName("Main")).Text = L.T(main);
            ((System.Windows.Controls.TextBlock)root.FindName("More")).Text = L.T(more);
            Button("YesButton").Content = L.T(button);
        }

        public async void TurnOn()
        {
            if (busy) return;
            busy = true;
            Button("YesButton").IsEnabled = false;
            Button("YesButton").Content = L.T("tWorking");
            Topmost = false; // the question of Windows must not open under this window
            int result = await System.Threading.Tasks.Task.Run(() => Ask(true));
            busy = false;
            Topmost = true;
            Button("YesButton").IsEnabled = true;
            if (result == SensorSetup.Done) { Close(); return; }
            Say(result == SensorSetup.Declined ? "tDeclined" : result == SensorSetup.NoDownload ? "tNoDownload" : result == SensorSetup.NoReading ? "tNoReading" : "tFailed",
                result == SensorSetup.Declined ? "tDeclinedMore" : "tNothingLeft", "tAgain");
        }
    }

    /// <summary>The first thing a new user sees: installs the program or just runs it.</summary>
    public class WelcomeWindow : Window
    {
        public enum Answer { Cancel, Install, JustRun }
        public Answer Choice = Answer.Cancel;
        public bool Autostart { get { return ((System.Windows.Controls.CheckBox)root.FindName("AutoStart")).IsChecked == true; } }
        readonly FrameworkElement root;

        public WelcomeWindow()
        {
            Title = "Watt Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = root = Ui.Load("Welcome.xaml");
            Ui.Dress(root, Theme.For("Auto"));

            ((FrameworkElement)root.FindName("TitleBar")).MouseLeftButtonDown += delegate { DragMove(); };
            On("CloseButton", Answer.Cancel);
            On("InstallButton", Answer.Install);
            On("RunButton", Answer.JustRun);
        }

        void On(string button, Answer answer)
        {
            ((System.Windows.Controls.Button)root.FindName(button)).Click += delegate { Choice = answer; Close(); };
        }
    }
}
