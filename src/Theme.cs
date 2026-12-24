using System.Windows.Media;
using Microsoft.Win32;

namespace WattWidget
{
    /// <summary>Text and scale colours for one surface.</summary>
    public class Inks
    {
        public Brush Ink, Soft, Dim, TickOff;

        public static Inks Make(byte r, byte g, byte b, byte soft, byte dim, byte tick)
        {
            return new Inks { Ink = Theme.Solid(255, r, g, b), Soft = Theme.Solid(soft, r, g, b), Dim = Theme.Solid(dim, r, g, b), TickOff = Theme.Solid(tick, r, g, b) };
        }
    }

    public class Theme
    {
        public bool IsLight;
        public Inks Text;
        public Color Body, RimTop, RimBottom, Card, Amber;
        public Tone[] Scale;     // calm, busy, warning, critical
        public Tone Unknown;     // no sensor
        public Brush Button, ButtonHover;

        /// <summary>Text on a red alarm card, the same in both themes.</summary>
        public static readonly Inks OnAlarm = Inks.Make(255, 255, 255, 225, 190, 80);
        public static readonly Tone Alarm = Tone.Of(0xC4200F, 0xE03420, 0xFF9C7E, 0xB01440, 0xFFFFFF);
        static readonly double[] ScaleAt = { 0, 0.45, 0.75, 1 };

        /// <summary>Green, yellow-green, amber, red: smoothly between the four.</summary>
        public Tone ToneFor(double stress)
        {
            if (double.IsNaN(stress)) return Unknown;
            for (int i = 1; i < Scale.Length; i++)
                if (stress <= ScaleAt[i]) return Tone.Mix(Scale[i - 1], Scale[i], (stress - ScaleAt[i - 1]) / (ScaleAt[i] - ScaleAt[i - 1]));
            return Scale[Scale.Length - 1];
        }

        public static readonly Theme Dark = new Theme
        {
            Text = Inks.Make(255, 255, 255, 205, 170, 56),
            Body = Color.FromRgb(9, 9, 10), RimTop = Color.FromArgb(70, 255, 255, 255), RimBottom = Color.FromArgb(18, 255, 255, 255),
            Card = Color.FromRgb(23, 23, 25), Amber = Color.FromRgb(255, 178, 66),
            Scale = new[] { Tone.Of(0x111614, 0x2F7A59, 0x93E6C2, 0x27697F, 0x93E3B8), Tone.Of(0x15160F, 0x7C8A2A, 0xDCEA82, 0x2F7A5C, 0xD3E070),
                            Tone.Of(0x18130E, 0xB66A22, 0xFFCF86, 0x963C3A, 0xFFBC58), Tone.Of(0x1B100F, 0xC93A26, 0xFF9E7E, 0x92204E, 0xFF7E64) },
            Unknown = Tone.Of(0x161618, 0x3C3C44, 0x8E8E9A, 0x34343C, 0xA0A0AA),
            Button = Solid(90, 0, 0, 0), ButtonHover = Solid(160, 0, 0, 0)
        };

        public static readonly Theme Light = new Theme
        {
            IsLight = true,
            Text = Inks.Make(20, 18, 22, 200, 170, 46),
            Body = Color.FromRgb(236, 235, 233), RimTop = Color.FromArgb(255, 255, 255, 255), RimBottom = Color.FromArgb(40, 0, 0, 0),
            Card = Color.FromRgb(253, 253, 252), Amber = Color.FromRgb(176, 84, 0),
            Scale = new[] { Tone.Of(0xFCFDFC, 0xB4E4CB, 0x74D6A8, 0xA9D6E2, 0x146C47), Tone.Of(0xFDFDF9, 0xE2EB9E, 0xC6D955, 0xAFDFC4, 0x606800),
                            Tone.Of(0xFFFCF8, 0xFFD79A, 0xFFB551, 0xF6B8AC, 0xA85000), Tone.Of(0xFFFAF9, 0xFFAE9A, 0xFF6E52, 0xF2A4C0, 0xB81E0C) },
            Unknown = Tone.Of(0xFCFCFC, 0xE0E0E4, 0xC4C4CA, 0xD6D6DC, 0x6A6A72),
            Button = Solid(200, 255, 255, 255), ButtonHover = Solid(255, 255, 255, 255)
        };

        public static Theme For(string name)
        {
            if (name == "Light") return Light;
            if (name == "Auto") return WindowsIsLight() ? Light : Dark;
            return Dark;
        }

        /// <summary>Off when transparency effects are switched off in Windows itself.</summary>
        public static bool WindowsAllowsGlass()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k == null || !Equals(k.GetValue("EnableTransparency"), 0);
        }

        static bool WindowsIsLight()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k != null && Equals(k.GetValue("AppsUseLightTheme"), 1);
        }

        public static Brush Solid(byte a, byte r, byte g, byte b)
        {
            var s = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            s.Freeze();
            return s;
        }
    }
}
