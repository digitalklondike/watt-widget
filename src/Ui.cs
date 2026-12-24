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
