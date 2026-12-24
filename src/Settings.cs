using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace WattWidget
{
    public class Settings
    {
        public double Left = double.NaN, Top = double.NaN;
        public bool Visible = true, Pinned = true, Compact = false, ClickThrough = false;
        public int PsuWatts = 750;
        public int PsuProven; // the highest load, in watts, that the power supply has carried for a while
        public string PsuGrade = "Gold", PsuModel = "";
        public string PsuSource = ""; // Usb: the unit named itself, Estimate: worked out from the parts, Saved: known from before, empty: not looked yet
        public bool PsuKnown { get { return PsuSource == "Usb" || PsuSource == "Saved"; } }

        public bool Laptop; // not saved: found out at every start
        public bool PsuLine { get { return ShowPsu && !Laptop; } } // a laptop has no power supply to load

        // What to show
        public bool ShowPower = true, ShowChart = true, ShowPsu = true, ShowCpu = true, ShowGpu = true, ShowRam = true;
        // Look
        public string Language = L.OfWindows(); // see L.Codes
        public string Theme = "Dark"; // Dark, Light or Auto (follow Windows)
        public double Opacity = 1;
        public double Blur = 0.5; // how strongly to blur what is behind a see-through widget, 0 = not at all
        public double ColorOpacity = 1; // strength of the signal colour in the cards; alarms ignore it
        // Alerts
        public bool Notify = true, Banner = true, Sound = true;
        // New versions
        public bool Updates = true;      // look for them
        public string SkipVersion = ""; // the user closed the notice about this one

        public int BlocksShown { get { return (ShowPower ? 1 : 0) + (ShowCpu ? 1 : 0) + (ShowGpu ? 1 : 0) + (ShowRam ? 1 : 0); } }

        /// <summary>Keeps hand-edited or old files usable: an empty or invisible widget must not happen.</summary>
        public void Normalize()
        {
            if (BlocksShown == 0) ShowPower = true;
            Opacity = Math.Max(0.3, Math.Min(1, Opacity));
            ColorOpacity = Math.Max(0, Math.Min(1, ColorOpacity));
            Blur = Math.Max(0, Math.Min(1, Blur));
        }

        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattWidget");
        static readonly string FilePath = Path.Combine(Folder, "settings.ini");

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                s.Left = Number(d, "Left", s.Left);
                s.Top = Number(d, "Top", s.Top);
                s.Visible = Flag(d, "Visible", s.Visible);
                s.Pinned = Flag(d, "Pinned", s.Pinned);
                s.Compact = Flag(d, "Compact", s.Compact);
                s.ClickThrough = Flag(d, "ClickThrough", s.ClickThrough);
                s.PsuWatts = (int)Math.Max(100, Number(d, "PsuWatts", s.PsuWatts));
                s.PsuProven = (int)Number(d, "PsuProven", 0);
                if (d.ContainsKey("PsuGrade")) s.PsuGrade = d["PsuGrade"];
                if (d.ContainsKey("PsuModel")) s.PsuModel = d["PsuModel"];
                s.PsuSource = d.ContainsKey("PsuSource") ? d["PsuSource"] : "Saved"; // files from before 1.3 hold a confirmed rating
                s.ShowPower = Flag(d, "ShowPower", s.ShowPower);
                s.ShowChart = Flag(d, "ShowChart", s.ShowChart);
                s.ShowPsu = Flag(d, "ShowPsu", s.ShowPsu);
                s.ShowCpu = Flag(d, "ShowCpu", s.ShowCpu);
                s.ShowGpu = Flag(d, "ShowGpu", s.ShowGpu);
                s.ShowRam = Flag(d, "ShowRam", s.ShowRam);
                if (d.ContainsKey("Theme")) s.Theme = d["Theme"];
                if (d.ContainsKey("Language")) s.Language = d["Language"];
                s.Opacity = Number(d, "Opacity", s.Opacity);
                s.ColorOpacity = Number(d, "ColorOpacity", s.ColorOpacity);
                s.Blur = Number(d, "Blur", s.Blur);
                s.Notify = Flag(d, "Notify", s.Notify);
                s.Banner = Flag(d, "Banner", s.Banner);
                s.Sound = Flag(d, "Sound", s.Sound);
                s.Updates = Flag(d, "Updates", s.Updates);
                if (d.ContainsKey("SkipVersion")) s.SkipVersion = d["SkipVersion"];
                s.Normalize();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        public void Save()
        {
            var c = CultureInfo.InvariantCulture;
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath, new[]
                {
                    "Left=" + Left.ToString(c), "Top=" + Top.ToString(c),
                    "Visible=" + Visible, "Pinned=" + Pinned, "Compact=" + Compact, "ClickThrough=" + ClickThrough,
                    "PsuWatts=" + PsuWatts.ToString(c), "PsuGrade=" + PsuGrade, "PsuModel=" + PsuModel, "PsuSource=" + PsuSource, "PsuProven=" + PsuProven.ToString(c),
                    "ShowPower=" + ShowPower, "ShowChart=" + ShowChart, "ShowPsu=" + ShowPsu,
                    "ShowCpu=" + ShowCpu, "ShowGpu=" + ShowGpu, "ShowRam=" + ShowRam,
                    "Language=" + Language, "Theme=" + Theme, "Opacity=" + Opacity.ToString(c), "ColorOpacity=" + ColorOpacity.ToString(c),
                    "Blur=" + Blur.ToString(c), "Notify=" + Notify,
                    "Banner=" + Banner, "Sound=" + Sound,
                    "Updates=" + Updates, "SkipVersion=" + SkipVersion
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static double Number(Dictionary<string, string> d, string key, double fallback)
        {
            string t; double v;
            return d.TryGetValue(key, out t) && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
        }

        static bool Flag(Dictionary<string, string> d, string key, bool fallback)
        {
            string t; bool v;
            return d.TryGetValue(key, out t) && bool.TryParse(t, out v) ? v : fallback;
        }
    }
}
