using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WattWidget
{
    /// <summary>Draws the whole widget. Everything is painted by hand, so an update costs almost nothing.</summary>
    public class WidgetView : FrameworkElement
    {
        const double FullW = 312, Edge = 8, Gap = 6, PowerH = 200, PowerAskH = 188, PowerShortH = 158, ChipH = 142, RamH = 78, CompactH = 56, NoticeH = 46;
        const double WallItemW = 108, ChipItemW = 116, RamItemW = 92;
        const int HistorySize = 60;

        public event Action ProgramsToggled, TurnOnClicked, RatingClicked;
        public bool CanTurnOn; // the processor has a sensor that nobody reads yet
        public event Action PinClicked, SettingsClicked, CompactClicked, HideClicked, NoticeAccepted, NoticeClosed;

        readonly Settings cfg;
        Theme theme = Theme.Dark;
        Sample now = new Sample();
        readonly LensCard powerCard = new LensCard(), cpuCard = new LensCard(), gpuCard = new LensCard(), ramCard = new LensCard();
        readonly List<double> history = new List<double>();
        double cpuStress = double.NaN, gpuStress = double.NaN, psuStress = double.NaN, ramStress = double.NaN; // eased, so colours flow
        string noticeText, noticeShort, noticeButton; // a line under the cards: a new version is out
        public readonly ProgramPanel Programs = new ProgramPanel(); // under the cards while one of them is open
        bool beat; // flips every second; a critical card breathes with it

        static readonly FontFamily Font = new FontFamily("Suisse Int'l, Segoe UI Variable Display, Segoe UI");
        static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Typeface Light = Face(Font, FontWeights.Light);
        static readonly Typeface Regular = Face(Font, FontWeights.Normal);
        static readonly Typeface IconFace = Face(Icons, FontWeights.Normal);

        public WidgetView(Settings settings)
        {
            cfg = settings;
            ApplySettings();
            MouseMove += delegate { Point p = Mouse.GetPosition(this); Cursor = PartAt(p) != Part.None || RatingRect.Contains(p) ? Cursors.Hand : null; InvalidateVisual(); };
            MouseEnter += delegate { InvalidateVisual(); };
            MouseLeave += delegate { InvalidateVisual(); };
        }

        /// <summary>Picks up the theme, the visible blocks and the size from the settings.</summary>
        public void ApplySettings()
        {
            theme = Theme.For(cfg.Theme);
            if (Programs.Part == Part.Cpu && !cfg.ShowCpu || Programs.Part == Part.Gpu && !cfg.ShowGpu) Programs.Open(Part.None);
            double programs = Programs.Part == Part.None ? 0 : ProgramPanel.Height;
            if (cfg.Compact)
            {
                Width = Math.Max(184, 16 + (cfg.ShowPower ? WallItemW : 0) + (cfg.ShowCpu ? ChipItemW : 0)
                    + (cfg.ShowGpu ? ChipItemW : 0) + (cfg.ShowRam ? RamItemW : 0));
                Height = CompactH + (programs > 0 ? programs + Edge : 0) + (noticeText == null ? 0 : NoticeH);
            }
            else
            {
                Width = FullW;
                double h = 2 * Edge - Gap;
                if (cfg.ShowPower) h += Gap + PowerHeight;
                if (cfg.ShowCpu || cfg.ShowGpu) h += Gap + ChipH;
                if (programs > 0) h += Gap + programs;
                if (cfg.ShowRam) h += Gap + RamH;
                Height = h + (noticeText == null ? 0 : Gap + NoticeH);
            }
            InvalidateVisual();
        }

        /// <summary>Shows a line of text with a button and a cross under the cards; null removes it.</summary>
        /// <param name="shortText">Used when the widget is too narrow.</param>
        /// <param name="button">Null: nothing to press right now.</param>
        public void SetNotice(string text, string shortText, string button)
        {
            noticeText = string.IsNullOrEmpty(text) ? null : text;
            noticeShort = shortText;
            noticeButton = string.IsNullOrEmpty(button) ? null : button;
            ApplySettings();
        }

        public void Update(Sample s)
        {
            now = s;
            beat = !beat;
            Ease(ref cpuStress, Stress.Cpu(s));
            Ease(ref gpuStress, Stress.Gpu(s));
            Ease(ref psuStress, Stress.Psu(s, cfg));
            Ease(ref ramStress, Stress.Ram(s));
            if (!double.IsNaN(s.Watts))
            {
                history.Add(s.Watts);
                if (history.Count > HistorySize) history.RemoveAt(0);
            }
            InvalidateVisual();
        }

        static void Ease(ref double shown, double target)
        {
            shown = double.IsNaN(shown) || double.IsNaN(target) ? target : shown + (target - shown) * 0.4;
        }

        // ---------- buttons ----------

        /// <summary>0 = hide, 1 = compact, 2 = pin, 3 = settings, counted from the right.</summary>
        public Rect ButtonRect(int fromRight)
        {
            return cfg.Compact ? new Rect(Width - 14 - 28 - fromRight * 32, 14, 28, 28)
                               : new Rect(Width - 20 - 28 - fromRight * 32, 18, 28, 28);
        }

        /// <summary>Returns true when the click landed on a button, so the window must not start dragging.</summary>
        public bool HandleClick(Point p)
        {
            if (noticeText != null && NoticeCloseRect.Contains(p)) { if (NoticeClosed != null) NoticeClosed(); return true; }
            if (NoticeButtonRect.Contains(p)) { if (NoticeAccepted != null) NoticeAccepted(); return true; }
            if (TurnOnRect.Contains(p)) { if (TurnOnClicked != null) TurnOnClicked(); return true; }
            if (RatingRect.Contains(p)) { if (RatingClicked != null) RatingClicked(); return true; }
            if (Programs.Click(ProgramsRect, p)) { InvalidateVisual(); return true; }
            Action[] actions = { HideClicked, CompactClicked, PinClicked, SettingsClicked };
            for (int i = 0; i < actions.Length; i++)
                if (ButtonRect(i).Contains(p))
                {
                    if (actions[i] != null) actions[i]();
                    return true;
                }
            return false;
        }

        // ---------- who loads it ----------

        /// <summary>A click on the processor or graphics card, without dragging: opens or closes the list of programs.</summary>
        public void HandleTap(Point p)
        {
            Part part = PartAt(p);
            if (part != Part.None) Toggle(part);
        }

        public void Toggle(Part part)
        {
            Programs.Open(Programs.Part == part ? Part.None : part);
            ApplySettings();
            if (ProgramsToggled != null) ProgramsToggled();
        }

        public void SetPrograms(List<LoadedProgram> all)
        {
            Programs.Update(all, IsMouseOver && ProgramsRect.Contains(Mouse.GetPosition(this)));
            InvalidateVisual();
        }

        Part PartAt(Point p)
        {
            if (IsMouseOver) for (int i = 0; i < 4; i++) if (ButtonRect(i).Contains(p)) return Part.None;
            return PartRect(Part.Cpu).Contains(p) ? Part.Cpu : PartRect(Part.Gpu).Contains(p) ? Part.Gpu : Part.None;
        }

        public Rect PartRect(Part part)
        {
            bool cpu = part == Part.Cpu;
            if (cpu ? !cfg.ShowCpu : !cfg.ShowGpu) return Rect.Empty;
            if (cfg.Compact)
            {
                double x = (cfg.ShowPower ? 14 + WallItemW : 24) + (!cpu && cfg.ShowCpu ? ChipItemW : 0);
                return new Rect(x - 10, 9, ChipItemW - 4, CompactH - 18);
            }
            double w = FullW - 2 * Edge, half = (w - Gap) / 2;
            bool both = cfg.ShowCpu && cfg.ShowGpu;
            return new Rect(both && !cpu ? Edge + half + Gap : Edge, ChipsTop, both ? half : w, ChipH);
        }

        /// <summary>The button in the processor card, in place of a temperature nobody reads.</summary>
        public Rect TurnOnRect
        {
            get
            {
                if (!CanTurnOn || cfg.Compact || !cfg.ShowCpu || !double.IsNaN(now.CpuTemp)) return Rect.Empty;
                Rect card = PartRect(Part.Cpu);
                double w = Text(L.T("turnOn"), Regular, 12, theme.Text.Ink).Width + 20;
                return new Rect(card.Right - 12 - w, card.Y + 107, w, 24);
            }
        }

        double PowerHeight { get { return !cfg.PsuLine ? PowerShortH : cfg.PsuKnown ? PowerH : PowerAskH; } }
        double ChipsTop { get { return Edge + (cfg.ShowPower ? PowerHeight + Gap : 0); } }

        /// <summary>The button in place of the load while nobody knows how big the power supply is.</summary>
        public Rect RatingRect
        {
            get
            {
                if (cfg.Compact || !cfg.ShowPower || !cfg.PsuLine || cfg.PsuKnown) return Rect.Empty;
                double w = Text(L.T("setRating"), Regular, 12, theme.Text.Ink).Width + 24;
                return new Rect(FullW - Edge - 14 - w, Edge + 149, w, 26);
            }
        }

        public Rect ProgramsRect
        {
            get
            {
                if (Programs.Part == Part.None) return Rect.Empty;
                return new Rect(Edge, cfg.Compact ? CompactH : ChipsTop + ChipH + Gap, Width - 2 * Edge, ProgramPanel.Height);
            }
        }

        // ---------- notice ----------

        Rect NoticeRect { get { return new Rect(Edge, Height - Edge - (cfg.Compact ? NoticeH - 6 : NoticeH), Width - 2 * Edge, cfg.Compact ? NoticeH - 6 : NoticeH); } }
        public Rect NoticeCloseRect { get { Rect r = NoticeRect; return new Rect(r.Right - 9 - 28, r.Y + (r.Height - 28) / 2, 28, 28); } }
        public Rect NoticeButtonRect
        {
            get
            {
                if (noticeText == null || noticeButton == null) return Rect.Empty;
                double w = Text(noticeButton, Regular, 12, theme.Text.Ink).Width + 24;
                Rect x = NoticeCloseRect;
                return new Rect(x.X - 6 - w, x.Y, w, 28);
            }
        }

        void DrawNotice(DrawingContext dc)
        {
            Rect r = NoticeRect, close = NoticeCloseRect, button = NoticeButtonRect;
            Point mouse = Mouse.GetPosition(this);
            dc.DrawRoundedRectangle(new SolidColorBrush(theme.Card), null, r, r.Height / 2, r.Height / 2);

            double left = r.X + 18, end = (button.IsEmpty ? close.X : button.X) - 8;
            FormattedText t = Text(noticeText, Regular, 13, theme.Text.Ink);
            if (left + t.Width > end) t = Text(noticeShort, Regular, 13, theme.Text.Ink);
            dc.DrawText(t, new Point(left, r.Y + (r.Height - t.Height) / 2));

            if (!button.IsEmpty)
            {
                dc.PushOpacity(button.Contains(mouse) ? 0.85 : 1);
                dc.DrawRoundedRectangle(theme.Text.Ink, null, button, 14, 14);
                dc.Pop();
                FormattedText b = Text(noticeButton, Regular, 12, new SolidColorBrush(theme.Card));
                dc.DrawText(b, new Point(button.X + 12, button.Y + (28 - b.Height) / 2));
            }
            dc.DrawEllipse(close.Contains(mouse) ? theme.ButtonHover : theme.Button, null, new Point(close.X + 14, close.Y + 14), 14, 14);
            FormattedText c = Text("\uE711", IconFace, 10, theme.Text.Ink);
            dc.DrawText(c, new Point(close.X + (28 - c.Width) / 2, close.Y + (28 - c.Height) / 2));
        }

        void DrawButtons(DrawingContext dc)
        {
            DrawButton(dc, 3, "\uE713");                          // settings
            DrawButton(dc, 2, cfg.Pinned ? "\uE77A" : "\uE718");  // unpin / pin
            DrawButton(dc, 1, cfg.Compact ? "\uE740" : "\uE73F"); // expand / shrink
            DrawButton(dc, 0, "\uE711");                          // hide to tray
        }

        void DrawButton(DrawingContext dc, int index, string glyph)
        {
            Rect r = ButtonRect(index);
            bool hot = r.Contains(Mouse.GetPosition(this));
            dc.DrawEllipse(hot ? theme.ButtonHover : theme.Button, null, new Point(r.X + 14, r.Y + 14), 14, 14);
            FormattedText t = Text(glyph, IconFace, 12, theme.Text.Ink);
            dc.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
        }

        // ---------- full view ----------

        protected override void OnRender(DrawingContext dc)
        {
            if (cfg.Compact) RenderCompact(dc); else RenderFull(dc);
            if (Programs.Part != Part.None) Programs.Draw(dc, ProgramsRect, theme, IsMouseOver ? Mouse.GetPosition(this) : new Point(-1, -1));
            if (noticeText != null) DrawNotice(dc);
        }

        void RenderFull(DrawingContext dc)
        {
            DrawBody(dc, CornerRadius);
            double y = Edge, w = FullW - 2 * Edge;
            if (cfg.ShowPower)
            {
                double h = PowerHeight;
                DrawPower(dc, new Rect(Edge, y, w, h));
                y += h + Gap;
            }
            if (cfg.ShowCpu || cfg.ShowGpu)
            {
                bool both = cfg.ShowCpu && cfg.ShowGpu;
                double cw = both ? (w - Gap) / 2 : w;
                if (cfg.ShowCpu) DrawChip(dc, Part.Cpu, new Rect(Edge, y, cw, ChipH), L.T("cpu"), now.CpuLoad, now.CpuTemp, now.CpuWatts, now.Cpu, cpuStress, cpuCard);
                if (cfg.ShowGpu) DrawChip(dc, Part.Gpu, new Rect(both ? Edge + cw + Gap : Edge, y, cw, ChipH), L.T("gpu"), now.GpuLoad, now.GpuTemp, now.GpuWatts, now.Gpu, gpuStress, gpuCard);
                y += ChipH + Gap;
                if (Programs.Part != Part.None) y += ProgramPanel.Height + Gap;
            }
            if (cfg.ShowRam) DrawRam(dc, new Rect(Edge, y, w, RamH));
            if (IsMouseOver) DrawButtons(dc);
        }

        public double CornerRadius { get { return cfg.Compact ? CompactH / 2 : 34; } }

        void DrawBody(DrawingContext dc, double radius)
        {
            var rim = new Pen(new LinearGradientBrush(theme.RimTop, theme.RimBottom, 90), 1);
            dc.DrawRoundedRectangle(new SolidColorBrush(theme.Body), rim, new Rect(0.5, 0.5, Width - 1, Height - 1), radius, radius);
        }

        Brush AlarmFill()
        {
            Color top = beat ? Paint.Mix(Theme.Alarm.Mid, Colors.White, 0.12) : Theme.Alarm.Mid;
            return new LinearGradientBrush(top, Theme.Alarm.Center, 90);
        }

        void DrawPower(DrawingContext dc, Rect r)
        {
            bool alarm = now.Psu == Level.Critical;
            Inks ink = alarm ? Theme.OnAlarm : theme.Text;
            DrawCard(dc, powerCard, r, psuStress, alarm);

            double x = r.X + 18, right = r.Right - 18;
            bool title = now.Psu == Level.Normal; // otherwise the warning takes the place of the title
            dc.DrawText(Text(L.T(title ? now.WattsOf : alarm ? "psuFull" : "psuHigh"), Regular, 12.5, ink.Soft), new Point(x, r.Y + 17));
            if (!title && !IsMouseOver) // the buttons take this place
            {
                FormattedText of = Text(now.WattsOf == "wBoth" ? "CPU + GPU" : L.T(now.WattsOf), Regular, 12, ink.Soft);
                dc.DrawText(of, new Point(right - of.Width, r.Y + 17.5));
            }
            DrawValue(dc, Number(now.Watts), L.T("w"), 68, 22, x - 3, r.Y + 98, ink.Ink, ink.Soft);
            if (cfg.ShowChart) DrawHistory(dc, new Rect(x, r.Y + 110, right - x, 28), ink.Ink);
            if (!cfg.PsuLine) return;
            if (!cfg.PsuKnown)
            {
                Rect b = RatingRect;
                FormattedText name = Text(L.T("sPower"), Regular, 12, ink.Soft), ask = Text(L.T("setRating"), Regular, 12, ink.Ink);
                dc.DrawText(name, new Point(x, b.Y + (b.Height - name.Height) / 2));
                dc.DrawRoundedRectangle(b.Contains(Mouse.GetPosition(this)) ? theme.ButtonHover : theme.Button, null, b, 13, 13);
                dc.DrawText(ask, new Point(b.X + 12, b.Y + (b.Height - ask.Height) / 2));
                return;
            }

            DrawTicks(dc, x, r.Y + 158, right - x, 45, 8, now.PsuLoad, ink);
            string load = double.IsNaN(now.PsuLoad) ? "—" : Math.Round(now.PsuLoad * 100) + "%";
            dc.DrawText(Text(L.T("psuShort", load), Regular, 12, ink.Ink), new Point(x, r.Y + 173));
            FormattedText rated = Text(L.T("ofWatts", cfg.PsuWatts), Regular, 12, ink.Dim);
            dc.DrawText(rated, new Point(right - rated.Width, r.Y + 173));
        }

        void DrawHistory(DrawingContext dc, Rect r, Brush brush)
        {
            if (history.Count < 2) return;
            double min = double.MaxValue, max = double.MinValue;
            foreach (double v in history) { min = Math.Min(min, v); max = Math.Max(max, v); }
            double range = Math.Max(max - min, 40); // keep small jitter looking small
            double mid = (min + max) / 2;
            double step = r.Width / (HistorySize - 1);
            double x0 = r.Right - (history.Count - 1) * step;

            var g = new StreamGeometry();
            Point last = new Point();
            using (StreamGeometryContext c = g.Open())
                for (int i = 0; i < history.Count; i++)
                {
                    last = new Point(x0 + i * step, r.Y + r.Height / 2 - (history[i] - mid) / range * r.Height);
                    if (i == 0) c.BeginFigure(last, false, false); else c.LineTo(last, true, true);
                }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(brush, 1.3), g);

            // Dotted line: the average over the same minute
            double sum = 0;
            foreach (double v in history) sum += v;
            double level = r.Y + r.Height / 2 - (sum / history.Count - mid) / range * r.Height;
            var dots = new Pen(brush, 1.6) { DashStyle = new DashStyle(new double[] { 0, 3 }, 0), DashCap = PenLineCap.Round };
            dc.PushOpacity(0.5);
            dc.DrawLine(dots, new Point(x0, level), new Point(r.Right, level));
            dc.Pop();
            dc.DrawEllipse(brush, null, last, 2.5, 2.5);
        }

        void DrawChip(DrawingContext dc, Part part, Rect r, string title, double load, double temp, double watts, Level level, double stress, LensCard card)
        {
            bool alarm = level == Level.Critical;
            Inks ink = alarm ? Theme.OnAlarm : theme.Text;
            DrawCard(dc, card, r, stress, alarm);

            double x = r.X + 16, right = r.Right - 16;
            dc.DrawText(Text(title, Regular, 12, ink.Soft), new Point(x, r.Y + 14));
            // A small arrow: there is more behind this card.
            if (Programs.Part == part || PartAt(Mouse.GetPosition(this)) == part)
            {
                FormattedText arrow = Text(Programs.Part == part ? "\uE70E" : "\uE70D", IconFace, 10, ink.Ink);
                dc.DrawText(arrow, new Point(right - arrow.Width, r.Y + 17));
            }
            DrawValue(dc, Number(load), "%", 44, 17, x - 2, r.Y + 75, ink.Ink, ink.Dim);
            DrawTicks(dc, x, r.Y + 90, right - x, (int)Math.Round((right - x) / 5.9) + 1, 7, load / 100, ink);
            Baseline(dc, Text((part == Part.Cpu && now.CpuTempRough ? "~" : "") + Temp(temp), Regular, 18, ink.Ink), x, r.Y + 124);

            // The corner shows watts, unless there is something more important to say.
            string note = Number(watts) + " " + L.T("w");
            Brush noteInk = ink.Soft;
            if (alarm) { note = L.T("overheat"); noteInk = ink.Ink; }
            else if (level == Level.Warning) { note = L.T("hot"); noteInk = WarningInk(); }
            else if (double.IsNaN(temp) && !double.IsNaN(load)) note = L.T("nosensor");
            Rect on = part == Part.Cpu ? TurnOnRect : Rect.Empty;
            if (!on.IsEmpty)
            {
                bool hot = IsMouseOver && on.Contains(Mouse.GetPosition(this));
                if (hot) dc.PushOpacity(0.85);
                dc.DrawRoundedRectangle(ink.Ink, null, on, 12, 12);
                FormattedText w = Text(L.T("turnOn"), Regular, 12, new SolidColorBrush(theme.Card));
                dc.DrawText(w, new Point(on.X + (on.Width - w.Width) / 2, on.Y + (on.Height - w.Height) / 2));
                if (hot) dc.Pop();
                return;
            }
            FormattedText n = Text(note, Regular, 12, noteInk);
            Baseline(dc, n, right - n.Width, r.Y + 124);
        }

        void DrawRam(DrawingContext dc, Rect r)
        {
            bool alarm = now.Ram == Level.Critical;
            Inks ink = alarm ? Theme.OnAlarm : theme.Text;
            DrawCard(dc, ramCard, r, ramStress, alarm);

            double x = r.X + 16, right = r.Right - 16;
            dc.DrawText(Text(L.T("ram"), Regular, 12, ink.Soft), new Point(x, r.Y + 13));
            string used = double.IsNaN(now.RamLoad) ? "—" : L.T("ramUsed", now.RamUsedGb, now.RamTotalGb);
            Brush usedInk = ink.Soft;
            if (alarm) { used = L.T("ramFull", used); usedInk = ink.Ink; }
            else if (now.Ram == Level.Warning) { used = L.T("ramHigh", used); usedInk = WarningInk(); }
            FormattedText u = Text(used, Regular, 12, usedInk);
            dc.DrawText(u, new Point(right - u.Width, r.Y + 13));

            DrawValue(dc, Number(now.RamLoad), "%", 28, 13, x - 1, r.Y + 61, ink.Ink, ink.Dim);
            DrawTicks(dc, x + 78, r.Y + 47, right - x - 78, 32, 10, now.RamLoad / 100, ink);
        }

        /// <summary>Amber on a plain card, but the plain text colour once the card itself is amber, so the words stay readable.</summary>
        Brush WarningInk()
        {
            return new SolidColorBrush(Paint.Mix(theme.Amber, ((SolidColorBrush)theme.Text.Ink).Color, cfg.ColorOpacity));
        }

        /// <summary>The colour tells how close the part is to its limit; an alarm fills the whole card and breathes.</summary>
        void DrawCard(DrawingContext dc, LensCard card, Rect r, double stress, bool alarm)
        {
            if (!alarm) { card.Draw(dc, r, theme.ToneFor(stress), theme.Card, cfg.ColorOpacity); return; }
            Tone t = Theme.Alarm;
            if (beat) t.Center = Paint.Mix(t.Center, t.Mid, 0.7);
            card.Draw(dc, r, t, theme.Card, 1);
        }

        // ---------- compact view ----------

        void RenderCompact(DrawingContext dc)
        {
            DrawBody(dc, CornerRadius);
            double x = cfg.ShowPower ? 14 : 24, y = 35.5;
            if (cfg.ShowPower)
            {
                Inks ink = Capsule(dc, x - 6, WallItemW - 8, now.Psu);
                dc.DrawEllipse(now.Psu == Level.Critical ? ink.Ink : new SolidColorBrush(theme.ToneFor(psuStress).Accent), null, new Point(x + 10, 28), 4, 4);
                DrawValue(dc, Number(now.Watts), L.T("w"), 24, 12, x + 23, y, ink.Ink, ink.Dim);
                x += WallItemW;
            }
            if (cfg.ShowCpu) { CompactChip(dc, x, y, "CPU", now.CpuLoad, now.CpuTemp, now.Cpu, cpuStress); x += ChipItemW; }
            if (cfg.ShowGpu) { CompactChip(dc, x, y, "GPU", now.GpuLoad, now.GpuTemp, now.Gpu, gpuStress); x += ChipItemW; }
            if (cfg.ShowRam)
            {
                Inks ink = Capsule(dc, x - 10, RamItemW - 4, now.Ram);
                Baseline(dc, Text(L.T("ramShort"), Regular, 11, ink.Dim), x, y);
                DrawValue(dc, Number(now.RamLoad), "%", 18, 11, x + 28, y,
                    now.Ram == Level.Critical ? ink.Ink : new SolidColorBrush(theme.ToneFor(ramStress).Accent), ink.Dim);
            }

            if (IsMouseOver)
            {
                // Fade the right end so the buttons stay readable over the numbers.
                Color b = theme.Body;
                var fade = new LinearGradientBrush(Color.FromArgb(0, b.R, b.G, b.B), b, 0);
                fade.GradientStops[1].Offset = 0.2;
                dc.DrawRoundedRectangle(fade, null, new Rect(Width - 176, 2, 174, CompactH - 4), 26, 26);
                DrawButtons(dc);
            }
        }

        void CompactChip(DrawingContext dc, double x, double y, string title, double load, double temp, Level level, double stress)
        {
            Inks ink = Capsule(dc, x - 10, ChipItemW - 4, level);
            Baseline(dc, Text(title, Regular, 11, ink.Dim), x, y);
            double end = DrawValue(dc, Number(load), "%", 18, 11, x + 28, y, ink.Ink, ink.Dim);
            Brush t = level == Level.Critical ? ink.Ink
                : level == Level.Warning ? new SolidColorBrush(theme.Amber)
                : new SolidColorBrush(theme.ToneFor(stress).Accent);
            Baseline(dc, Text(Temp(temp), Regular, 13, t), Math.Max(end + 6, x + 73), y);
        }

        /// <summary>Marks the item that needs attention and returns the text colours to use on it.</summary>
        Inks Capsule(DrawingContext dc, double x, double width, Level level)
        {
            var r = new Rect(x, 9, width, CompactH - 18);
            if (level == Level.Warning) dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(theme.Amber), 1), r, 19, 19);
            if (level != Level.Critical) return theme.Text;
            dc.DrawRoundedRectangle(AlarmFill(), null, r, 19, 19);
            return Theme.OnAlarm;
        }

        // ---------- pieces ----------

        static double DrawValue(DrawingContext dc, string value, string unit, double size, double unitSize,
            double x, double baseline, Brush color, Brush unitColor)
        {
            FormattedText v = Text(value, Light, size, color);
            FormattedText u = Text(unit, Light, unitSize, unitColor);
            Baseline(dc, v, x, baseline);
            double ux = x + v.WidthIncludingTrailingWhitespace + size * 0.07;
            Baseline(dc, u, ux, baseline);
            return ux + u.Width;
        }

        static void DrawTicks(DrawingContext dc, double x, double y, double width, int count, double height, double share, Inks ink)
        {
            int on = double.IsNaN(share) ? 0 : (int)Math.Round(Clamp(share) * count);
            double step = (width - 1.5) / (count - 1);
            for (int i = 0; i < count; i++)
                dc.DrawRectangle(i < on ? ink.Ink : ink.TickOff, null, new Rect(x + i * step, y, 1.5, height));
        }

        static void Baseline(DrawingContext dc, FormattedText t, double x, double y)
        {
            dc.DrawText(t, new Point(x, y - t.Baseline));
        }

        static FormattedText Text(string s, Typeface face, double size, Brush brush)
        {
#pragma warning disable 618 // the overload without DPI is fine: the whole window is one visual
            return new FormattedText(s, L.Culture, FlowDirection.LeftToRight, face, size, brush);
#pragma warning restore 618
        }

        public static string Number(double v) { return double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture); }
        public static string Temp(double v) { return double.IsNaN(v) ? "—" : Number(v) + "°"; }

        public static FormattedText Icon(string s, double size, Brush brush) { return Text(s, IconFace, size, brush); }
        public static FormattedText Label(string s, double size, Brush brush) { return Text(s, Regular, size, brush); }

        static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
        static Typeface Face(FontFamily f, FontWeight w) { return new Typeface(f, FontStyles.Normal, w, FontStretches.Normal); }
    }
}
