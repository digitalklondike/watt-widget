using System;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WattWidget
{
    /// <summary>The bright red banner at the top of the screen. It never takes focus from a game or a program.</summary>
    public class BannerWindow : Window
    {
        public event Action Dismissed, ActionClicked;
        readonly BannerView view = new BannerView();
        public bool Shown { get; private set; }

        public BannerWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Content = view;
            view.RenderTransform = new TranslateTransform();
            SourceInitialized += delegate { NativeWindow.MakeOverlay(this, false); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                Point p = e.GetPosition(view);
                if (view.Button.Contains(p) && Dismissed != null) Dismissed();
                else if (view.ActionButton.Contains(p) && ActionClicked != null) ActionClicked();
            };
        }

        /// <param name="action">Words for a second button, or null.</param>
        public void Present(string title, string advice, string action, Rect area)
        {
            view.Title = title;
            view.Advice = advice;
            double width = view.Width;
            view.SetAction(action);
            if (Shown) Left -= (view.Width - width) / 2;
            view.InvalidateVisual();
            if (!Shown)
            {
                Shown = true;
                Left = area.X + (area.Width - view.Width) / 2;
                Top = area.Y + 16;
                Show();
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var time = TimeSpan.FromMilliseconds(220);
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
                view.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-14, 0, time) { EasingFunction = ease });
            }
            NativeWindow.Raise(this, true);
        }

        public void Dismiss()
        {
            if (!Shown) return;
            Shown = false;
            Hide();
        }
    }

    class BannerView : FrameworkElement
    {
        const double Plain = 528, ActionW = 104;
        public string Title = "", Advice = "";
        string action;

        public Rect Button { get { return new Rect(Width - 124, 28, 104, 40); } }
        public Rect ActionButton { get { return action == null ? Rect.Empty : new Rect(Width - 124 - 8 - ActionW, 28, ActionW, 40); } }

        public void SetAction(string words)
        {
            action = words;
            Width = Plain + (words == null ? 0 : ActionW + 8);
        }

        readonly LensCard card = new LensCard();

        public BannerView()
        {
            Width = Plain;
            Height = 96;
            MouseMove += delegate(object s, MouseEventArgs e) { Point p = e.GetPosition(this); Cursor = Button.Contains(p) || ActionButton.Contains(p) ? Cursors.Hand : null; };
        }

        protected override void OnRender(DrawingContext dc)
        {
            card.Draw(dc, new Rect(0, 0, Width, Height), Theme.Alarm, Theme.Alarm.Center, 1);

            dc.DrawEllipse(Theme.OnAlarm.Ink, null, new Point(48, 48), 20, 20);
            var red = new SolidColorBrush(Theme.Alarm.Mid);
            dc.DrawRoundedRectangle(red, null, new Rect(46.2, 37, 3.6, 14), 1.8, 1.8);
            dc.DrawEllipse(red, null, new Point(48, 56.5), 2.3, 2.3);

            FormattedText title = WidgetView.Label(Title, 17, Theme.OnAlarm.Ink);
            FormattedText advice = WidgetView.Label(Advice, 12.5, Theme.OnAlarm.Soft);
            advice.MaxTextWidth = (action == null ? Button.X : ActionButton.X) - 84 - 14;
            advice.LineHeight = 16;
            double y = (Height - title.Height - 3 - advice.Height) / 2;
            dc.DrawText(title, new Point(84, y));
            dc.DrawText(advice, new Point(84, y + title.Height + 3));

            dc.DrawRoundedRectangle(Theme.OnAlarm.Ink, null, Button, 20, 20);
            FormattedText ok = WidgetView.Label(L.T("gotIt"), 13, new SolidColorBrush(Theme.Alarm.Center));
            dc.DrawText(ok, new Point(Button.X + (Button.Width - ok.Width) / 2, Button.Y + (Button.Height - ok.Height) / 2));
            if (action == null) return;
            Rect a = ActionButton;
            dc.DrawRoundedRectangle(null, new Pen(Theme.OnAlarm.Soft, 1), new Rect(a.X + 0.5, a.Y + 0.5, a.Width - 1, a.Height - 1), 20, 20);
            FormattedText t = WidgetView.Label(action, 13, Theme.OnAlarm.Ink);
            dc.DrawText(t, new Point(a.X + (a.Width - t.Width) / 2, a.Y + (a.Height - t.Height) / 2));
        }
    }

    /// <summary>A short two-note chime, generated in memory: noticeable, but not a siren.</summary>
    public class Chime : IDisposable
    {
        readonly SoundPlayer player;

        public Chime()
        {
            player = new SoundPlayer(new MemoryStream(Wave()));
            player.Load();
        }

        public void Play() { player.Play(); }
        public void Dispose() { player.Dispose(); }

        public static byte[] Wave()
        {
            const int rate = 44100;
            double[] notes = { 880, 659.26, 880, 659.26 }, starts = { 0, 0.17, 0.46, 0.63 };
            var pcm = new short[(int)(rate * 1.3)];
            for (int i = 0; i < pcm.Length; i++)
            {
                double v = 0;
                for (int n = 0; n < notes.Length; n++)
                {
                    double t = (double)i / rate - starts[n];
                    if (t < 0) continue;
                    double envelope = Math.Min(1, t / 0.006) * Math.Exp(-t * 7);
                    double w = 2 * Math.PI * notes[n] * t;
                    v += envelope * (Math.Sin(w) + 0.25 * Math.Sin(2 * w) + 0.08 * Math.Sin(3 * w));
                }
                pcm[i] = (short)(Math.Max(-1, Math.Min(1, v * 0.38)) * short.MaxValue);
            }
            var ms = new MemoryStream();
            var b = new BinaryWriter(ms);
            int size = pcm.Length * 2;
            b.Write(new[] { 'R', 'I', 'F', 'F' }); b.Write(36 + size); b.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(rate); b.Write(rate * 2); b.Write((short)2); b.Write((short)16);
            b.Write(new[] { 'd', 'a', 't', 'a' }); b.Write(size);
            foreach (short s in pcm) b.Write(s);
            b.Flush();
            return ms.ToArray();
        }
    }
}
