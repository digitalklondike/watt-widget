using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WattWidget
{
    /// <summary>Colours of one state: the quiet centre, the main hue, the light on the right, the cool left edge, readable text.</summary>
    public struct Tone
    {
        public Color Center, Mid, Light, Cool, Accent;

        public static Tone Of(int center, int mid, int light, int cool, int accent)
        {
            return new Tone { Center = Paint.Rgb(center), Mid = Paint.Rgb(mid), Light = Paint.Rgb(light), Cool = Paint.Rgb(cool), Accent = Paint.Rgb(accent) };
        }

        public static Tone Mix(Tone a, Tone b, double t)
        {
            return new Tone
            {
                Center = Paint.Mix(a.Center, b.Center, t), Mid = Paint.Mix(a.Mid, b.Mid, t), Light = Paint.Mix(a.Light, b.Light, t),
                Cool = Paint.Mix(a.Cool, b.Cool, t), Accent = Paint.Mix(a.Accent, b.Accent, t)
            };
        }
    }

    /// <summary>
    /// How close each part is to its limit: 0 = calm, 0.75 = warning, 1 = critical. Colour shows only this.
    /// Full load alone is normal work, so it reaches yellow-green at most; amber and red are for heat and real limits.
    /// </summary>
    public static class Stress
    {
        public static double Cpu(Sample s) { return Chip(s.CpuTemp, s.CpuLoad, s.CpuLimit); }
        public static double Gpu(Sample s) { return Chip(s.GpuTemp, s.GpuLoad, s.GpuLimit); }
        public static double Psu(Sample s, Settings c) 
        {
            if (c.Laptop) return Math.Max(OrZero(Cpu(s)), OrZero(Gpu(s))); // no power supply: as calm as its hottest part
            double v = Ramp(s.PsuLoad * 100, 15, Alerts.PsuLimit - Alerts.PsuWarnBelow, Alerts.PsuLimit);
            return c.PsuKnown || double.IsNaN(v) ? v : Math.Min(0.75, v); // no red for a guessed rating
        }
        public static double Ram(Sample s) { return Ramp(s.RamLoad, 50, Alerts.RamWarn, Alerts.RamLimit); }

        static double OrZero(double v) { return double.IsNaN(v) ? 0 : v; }

        static double Chip(double temp, double load, double limit)
        {
            double heat = Ramp(temp, 50, limit - Alerts.TempWarnBelow, limit);
            return double.IsNaN(heat) || double.IsNaN(load) ? heat : Math.Max(heat, load / 100 * 0.42);
        }

        static double Ramp(double v, double calm, double warn, double limit)
        {
            if (double.IsNaN(v)) return v;
            if (v <= calm) return 0;
            return v <= warn ? 0.75 * (v - calm) / (warn - calm) : Math.Min(1, 0.75 + 0.25 * (v - warn) / (limit - warn));
        }
    }

    /// <summary>
    /// A card that looks like a thick piece of tinted glass: quiet in the middle, colour gathers at the edges,
    /// and the rounded border bends the light. The shape of the light is computed once per size,
    /// so changing the colour every second costs next to nothing.
    /// </summary>
    public class LensCard
    {
        const double Radius = 26; // the same as the corner of the card, so the glass edge follows it exactly
        const int Parts = 7;      // shares of Center, Mid, Light, Cool, then added red, green, blue

        int width, height;
        float[] map;
        string key;
        ImageSource image;

        /// <param name="opacity">Strength of the colour: 0 leaves the plain card.</param>
        public void Draw(DrawingContext dc, Rect r, Tone t, Color plain, double opacity)
        {
            string wanted = t.Center + "" + t.Mid + t.Light + t.Cool + plain + opacity + r.Size;
            if (wanted != key)
            {
                if (map == null || width != (int)r.Width || height != (int)r.Height) BuildMap((int)r.Width, (int)r.Height);
                image = Colour(t, plain, opacity);
                key = wanted;
            }
            dc.PushClip(new RectangleGeometry(r, Radius, Radius));
            dc.DrawImage(image, r);
            dc.Pop();

            // Hairline of light on the very edge
            var rim = new LinearGradientBrush(Paint.Fade(t.Cool, 0.35 * opacity), Paint.Fade(t.Light, 0.75 * opacity), new Point(0, 0.8), new Point(1, 0.3));
            dc.DrawRoundedRectangle(null, new Pen(rim, 1), new Rect(r.X + 0.5, r.Y + 0.5, r.Width - 1, r.Height - 1), Radius - 0.5, Radius - 0.5);
        }

        ImageSource Colour(Tone t, Color plain, double opacity)
        {
            Color[] c = { t.Center, t.Mid, t.Light, t.Cool };
            var part = new double[3, 4];
            for (int k = 0; k < 4; k++) { part[0, k] = c[k].R; part[1, k] = c[k].G; part[2, k] = c[k].B; }
            double[] back = { plain.R, plain.G, plain.B };

            var random = new Random(3);
            var px = new byte[width * height * 4];
            for (int i = 0, m = 0; i < px.Length; i += 4, m += Parts)
            {
                double dither = random.NextDouble() * 1.4 - 0.7; // hides colour steps
                for (int ch = 0; ch < 3; ch++)
                {
                    double v = map[m] * part[ch, 0] + map[m + 1] * part[ch, 1] + map[m + 2] * part[ch, 2] + map[m + 3] * part[ch, 3] + map[m + 4 + ch];
                    v = back[ch] + (v - back[ch]) * opacity + dither;
                    px[i + 2 - ch] = (byte)Math.Max(0, Math.Min(255, v + 0.5));
                }
                px[i + 3] = 255;
            }
            var b = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, px, width * 4);
            b.Freeze();
            return b;
        }

        void BuildMap(int w, int h)
        {
            width = w;
            height = h;
            map = new float[w * h * Parts];
            var s = new double[4];
            for (int y = 0, m = 0; y < h; y++)
                for (int x = 0; x < w; x++, m += Parts)
                {
                    // How deep the point is inside the glass edge. Built from two sides at once, the border is
                    // a true circle in the corners, with no crease on the diagonal.
                    double px = x + 0.5, py = y + 0.5;
                    double ex = Math.Max(0, 1 - Math.Min(px, w - px) / Radius) * (px < w / 2.0 ? -1 : 1);
                    double ey = Math.Max(0, 1 - Math.Min(py, h - py) / Radius) * (py < h / 2.0 ? -1 : 1);
                    double edge = Math.Min(1, Math.Sqrt(ex * ex + ey * ey));

                    // The edge bends the view outwards, towards the light.
                    double bend = edge * 13;
                    double u = (px + ex * bend) / w, v = (py + ey * bend) / h;

                    s[0] = 1; s[1] = s[2] = s[3] = 0;
                    double du = Math.Abs(2 * u - 1), dv = Math.Abs(2 * v - 1);
                    double away = Math.Pow(Math.Pow(du, 2.4) + Math.Pow(dv, 2.4), 1 / 2.4); // 0 in the centre, 1 at the sides
                    Blend(s, 1, 0.92 * Step(0.38, 1.22, away));
                    Blend(s, 3, 0.85 * Step(0.42, -0.06, u) * Step(-0.15, 0.85, v) * Step(0.45, 1.15, away));
                    Blend(s, 3, 0.35 * Blob(u, v, 0.45, -0.08, 0.45, 0.20));
                    Blend(s, 2, 0.86 * Blob(u, v, 1.10, 0.40, 0.25, 0.42));
                    Blend(s, 2, 0.30 * Blob(u, v, 0.80, 1.14, 0.40, 0.17));
                    for (int k = 0; k < 4; k++) map[m + k] = (float)s[k];

                    // Traces of a rainbow where the light enters the glass
                    double where = Blob(u, v, -0.02, 0.30, 0.14, 0.15) + 0.6 * Blob(u, v, 0.55, -0.04, 0.12, 0.14);
                    double fade = Step(0.05, 0.75, edge) * Step(1.05, 0.8, edge);
                    for (int ch = 0; ch < 3; ch++)
                    {
                        double band = edge * 3.4 - 0.8 - ch;
                        map[m + 4 + ch] = (float)(20 * where * fade * Math.Exp(-band * band * 1.4));
                    }
                }
        }

        static void Blend(double[] shares, int part, double t)
        {
            for (int k = 0; k < 4; k++) shares[k] *= 1 - t;
            shares[part] += t;
        }

        static double Blob(double x, double y, double cx, double cy, double sx, double sy)
        {
            x = (x - cx) / sx;
            y = (y - cy) / sy;
            return Math.Exp(-x * x - y * y);
        }

        static double Step(double from, double to, double x)
        {
            x = Math.Max(0, Math.Min(1, (x - from) / (to - from)));
            return x * x * (3 - 2 * x);
        }
    }

    public static class Paint
    {
        public static Color Rgb(int hex) { return Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex); }
        public static Color Fade(Color c, double alpha) { return Color.FromArgb((byte)(255 * Math.Max(0, Math.Min(1, alpha))), c.R, c.G, c.B); }

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
    }
}
