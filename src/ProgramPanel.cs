using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace WattWidget
{
    /// <summary>
    /// The three programs that load the processor or the graphics card most, with "go to" and "close" for each.
    /// Closing is confirmed in the same row. The widget owns the place; this class owns what is in it.
    /// </summary>
    public class ProgramPanel
    {
        public const double Height = 136;
        const double Top = 8, RowH = 40, Pad = 16, Round = 28;
        const int Rows = 3;

        /// <summary>What a row is showing: a program, a question about it, or what came of it.</summary>
        enum Step { Program, AskClose, AskEnd, Closing, Stuck, Background, Closed, Denied }

        class Row
        {
            public LoadedProgram P;
            public Step Step;
            public DateTime Since;
            public List<Proc> Targets; // the processes that must be gone
            public bool Gone;
        }

        static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(600), Patience = TimeSpan.FromSeconds(4), Glance = TimeSpan.FromSeconds(4), Unanswered = TimeSpan.FromSeconds(12);

        /// <summary>Which card is open.</summary>
        public Part Part { get; private set; }
        List<Row> rows; // null: not known yet
        int misses; // looks in a row that brought nothing: some drivers and virtual machines do not count this

        // Replaced in tests, so that nothing real is closed
        public Func<LoadedProgram, bool> GoTo = p => p.Windows.Count > 0 && AppWindows.GoTo(p.Windows[0]);
        public Func<LoadedProgram, bool> Close = p => AppWindows.AskToClose(p.Windows);
        public Func<List<Proc>, bool> End = ProgramList.End;
        public Func<DateTime> Now = () => DateTime.UtcNow;

        public void Open(Part part)
        {
            Part = part;
            rows = null;
            misses = 0;
        }

        /// <summary>New figures. While the pointer is over the list the rows keep their places, so a click never lands on another program.</summary>
        public void Update(List<LoadedProgram> all, bool pointerInside)
        {
            if (Part == Part.None) return;
            if (all == null) { misses++; return; }
            misses = 0;
            DateTime now = Now();
            if (rows != null)
                foreach (Row r in rows)
                {
                    LoadedProgram fresh = all.Find(p => p.Key == r.P.Key);
                    r.Gone = fresh == null;
                    if (fresh != null) { if (fresh.Name == null) { fresh.Name = r.P.Name; fresh.CanClose = r.P.CanClose; } r.P = fresh; }
                    Advance(r, now, pointerInside);
                }

            bool hold = rows != null && rows.Count > 0 && (pointerInside || rows.Exists(r => r.Step != Step.Program));
            if (hold)
            {
                // Free places may still be filled, from below.
                foreach (LoadedProgram p in all)
                    if (rows.Count < Rows && Loud(p) && !rows.Exists(r => r.P.Key == p.Key)) rows.Add(new Row { P = p });
                return;
            }
            rows = new List<Row>();
            foreach (LoadedProgram p in all) if (rows.Count < Rows && Loud(p)) rows.Add(new Row { P = p });
        }

        static bool Loud(LoadedProgram p) { return p.Load >= 0.5 && p.Name != null; }

        void Advance(Row r, DateTime now, bool pointerInside)
        {
            TimeSpan time = now - r.Since;
            switch (r.Step)
            {
                case Step.Program:
                    if (r.Gone && pointerInside) Set(r, Step.Closed); // otherwise the row just makes room
                    break;
                case Step.Closing:
                    if (!r.Targets.Exists(ProgramList.Alive)) Set(r, Step.Closed);
                    else if (time > Patience) Set(r, r.P.Windows.Count > 0 ? Step.Stuck : Step.Background);
                    break;
                case Step.Stuck:
                case Step.Background:
                    if (!r.Targets.Exists(ProgramList.Alive)) Set(r, Step.Closed);
                    else if (!pointerInside && time > Unanswered) Set(r, Step.Program);
                    break;
                case Step.AskClose:
                case Step.AskEnd:
                    if (r.Gone) Set(r, Step.Closed);
                    else if (!pointerInside && time > Unanswered) Set(r, Step.Program); // a forgotten question must not wait for a stray click
                    break;
                case Step.Closed:
                    if (time > Glance) { if (r.Gone) { if (!pointerInside) r.Step = Step.Program; } else Set(r, Step.Program); }
                    break;
                case Step.Denied:
                    if (time > Glance) Set(r, Step.Program);
                    break;
            }
        }

        void Set(Row r, Step step) { r.Step = step; r.Since = Now(); }

        // ---------- pointer ----------

        /// <summary>The buttons of a row from the right: rectangle, what it does, words.</summary>
        class Button { public Rect Place; public Action Do; public string Words; public string Icon; }

        List<Button> Buttons(Rect panel, int index)
        {
            Row r = rows[index];
            var list = new List<Button>();
            double y = panel.Y + Top + index * RowH + (RowH - 28) / 2, right = panel.Right - 12;
            Action<string, string, Action> add = (icon, words, act) =>
            {
                double w = icon != null ? 28 : WidgetView.Label(words, 12, Brushes.Black).Width + 22;
                right -= w;
                list.Add(new Button { Place = new Rect(right, y, w, 28), Do = act, Words = words, Icon = icon });
                right -= 6;
            };
            Action back = () => Set(r, Step.Program), go = () => GoTo(r.P);
            switch (r.Step)
            {
                case Step.Program:
                    if (r.P.CanClose) add("\uE711", L.T("sClose"), () => { r.Targets = null; Set(r, r.P.Windows.Count > 0 ? Step.AskClose : Step.AskEnd); });
                    if (r.P.Windows.Count > 0) add("\uE8A7", L.T("goTo"), go);
                    break;
                case Step.AskClose:
                    add(null, L.T("sClose"), () => { r.Targets = r.P.WindowOwners; Set(r, Close(r.P) ? Step.Closing : Step.Denied); });
                    add(null, L.T("no"), back);
                    break;
                case Step.AskEnd:
                    add(null, L.T("end"), () => { if (r.Targets == null) r.Targets = ProgramList.Busy(r.P); Set(r, End(r.Targets) ? Step.Closing : Step.Denied); });
                    add(null, L.T("no"), () => { r.Targets = null; back(); });
                    break;
                case Step.Stuck: // probably asks whether to save
                    add(null, L.T("end"), () => Set(r, Step.AskEnd));
                    add(null, L.T("goTo"), go);
                    break;
                case Step.Background:
                    add(null, L.T("end"), () => Set(r, Step.AskEnd));
                    add(null, L.T("leave"), () => { r.Targets = null; back(); });
                    break;
            }
            return list;
        }

        /// <summary>True when the click pressed something.</summary>
        public bool Click(Rect panel, Point p)
        {
            if (rows == null || !panel.Contains(p)) return false;
            for (int i = 0; i < rows.Count; i++)
                foreach (Button b in Buttons(panel, i))
                    if (b.Place.Contains(p))
                    {
                        // The answer appears where the cross was: a double click must not count as "yes".
                        bool asked = rows[i].Step == Step.AskClose || rows[i].Step == Step.AskEnd;
                        if (!asked || Now() - rows[i].Since > DoubleClick) b.Do();
                        return true;
                    }
            return false;
        }

        /// <summary>Middle of a button, for tests: 0 is the rightmost.</summary>
        public Point ButtonAt(Rect panel, int row, int button)
        {
            Rect r = Buttons(panel, row)[button].Place;
            return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        }

        /// <summary>Plain text of what the rows say, for tests.</summary>
        public string Describe()
        {
            if (rows == null) return "?";
            var s = new List<string>();
            foreach (Row r in rows) s.Add(r.P.Name + ":" + r.Step);
            return string.Join(" ", s);
        }

        // ---------- drawing ----------

        public void Draw(DrawingContext dc, Rect panel, Theme theme, Point mouse)
        {
            Inks ink = theme.Text;
            dc.DrawRoundedRectangle(new SolidColorBrush(theme.Card), null, panel, Round, Round);

            if (rows == null || rows.Count == 0)
            {
                FormattedText t = WidgetView.Label(L.T(rows != null ? "nobody" : misses > 5 ? "cannotTell" : "looking"), 13, ink.Dim);
                dc.DrawText(t, new Point(panel.X + Pad, panel.Y + Top + (RowH - t.Height) / 2));
                return;
            }
            for (int i = 0; i < rows.Count; i++) DrawRow(dc, panel, i, theme, mouse);
        }

        void DrawRow(DrawingContext dc, Rect panel, int index, Theme theme, Point mouse)
        {
            Row r = rows[index];
            Inks ink = theme.Text;
            double y = panel.Y + Top + index * RowH, middle = y + RowH / 2, end = panel.Right - 12;
            string hint = null;
            List<Button> buttons = Buttons(panel, index);
            for (int i = 0; i < buttons.Count; i++)
            {
                Button b = buttons[i];
                bool hot = b.Place.Contains(mouse);
                end = Math.Min(end, b.Place.X - 8);
                if (b.Icon != null)
                {
                    dc.DrawEllipse(hot ? ink.Ink : ink.TickOff, null, new Point(b.Place.X + 14, middle), 14, 14);
                    FormattedText g = WidgetView.Icon(b.Icon, 11, hot ? new SolidColorBrush(theme.Card) : ink.Ink);
                    dc.DrawText(g, new Point(b.Place.X + (28 - g.Width) / 2, middle - g.Height / 2));
                    if (hot) hint = b.Words;
                    continue;
                }
                bool danger = i == 0; // the rightmost one closes
                if (hot) dc.PushOpacity(0.85);
                dc.DrawRoundedRectangle(danger ? new SolidColorBrush(Theme.Alarm.Center) : ink.TickOff, null, b.Place, 14, 14);
                FormattedText w = WidgetView.Label(b.Words, 12, danger ? Theme.OnAlarm.Ink : ink.Ink);
                dc.DrawText(w, new Point(b.Place.X + (b.Place.Width - w.Width) / 2, middle - w.Height / 2));
                if (hot) dc.Pop();
            }

            if (r.Step == Step.Program)
            {
                // Two icons' room for every row, so that the figures stand in a column.
                double right = panel.Right - 12 - 28 - 6 - 28 - 10;
                FormattedText load = WidgetView.Label(hint ?? (r.P.Load < 10 ? r.P.Load.ToString("0.0", L.Culture) : WidgetView.Number(r.P.Load)) + "%", 13, hint != null ? ink.Ink : ink.Soft);
                dc.DrawText(load, new Point(right - load.Width, middle - load.Height / 2));
                end = right - load.Width - 10;
            }
            string text = r.P.Name;
            if (r.Step == Step.Closing) text = L.T("closing", r.P.Name);
            else if (r.Step == Step.Closed) text = L.T("closed", r.P.Name);
            FormattedText name = WidgetView.Label(text, 13, r.Step == Step.Closing || r.Step == Step.Closed ? ink.Dim : ink.Ink);
            name.MaxTextWidth = Math.Max(20, end - panel.X - Pad);
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            // Only when something unusual needs a word: a small second line in the same row.
            string note = r.Step == Step.AskEnd ? "willLose" : r.Step == Step.Stuck ? "waitsForYou" : r.Step == Step.Background ? "inBackground" : r.Step == Step.Denied ? "needsAdmin" : null;
            if (note == null) { dc.DrawText(name, new Point(panel.X + Pad, middle - name.Height / 2)); return; }
            FormattedText small = WidgetView.Label(L.T(note), 10.5, ink.Soft);
            small.MaxTextWidth = name.MaxTextWidth;
            small.MaxLineCount = 1;
            small.Trimming = TextTrimming.CharacterEllipsis;
            double top = middle - (name.Height + small.Height) / 2;
            dc.DrawText(name, new Point(panel.X + Pad, top));
            dc.DrawText(small, new Point(panel.X + Pad, top + name.Height));
        }
    }
}
