using System;

namespace WattWidget
{
    public enum Level { Normal, Warning, Critical }

    /// <summary>
    /// Turns a jumpy reading into a steady state. A level must hold for a few seconds before it is shown,
    /// and the reading must drop clearly below the limit before it is cleared, so short spikes never flash.
    /// One call = one second.
    /// </summary>
    public class LevelTracker
    {
        const int RiseSeconds = 4, FallSeconds = 6;
        int up, down;
        public Level Current;

        public Level Update(double value, double warn, double critical, double margin)
        {
            if (double.IsNaN(value)) { up = down = 0; return Current = Level.Normal; }

            Level raw = value >= critical ? Level.Critical : value >= warn ? Level.Warning : Level.Normal;
            Level held = value >= critical - margin ? Level.Critical : value >= warn - margin ? Level.Warning : Level.Normal;

            if (raw > Current) { down = 0; if (++up >= RiseSeconds) { Current = raw; up = 0; } }
            else if (held < Current) { up = 0; if (++down >= FallSeconds) { Current = held; down = 0; } }
            else up = down = 0;
            return Current;
        }
    }

    public class Alerts
    {
        public const int TempWarnBelow = 7, PsuWarnBelow = 10; // degrees and percent before the limit
        public const int PsuLimit = 90; // percent of the rating; the load is calculated, so keep a margin
        public const int BlameFrom = 15; // percent: below this no single program is the cause
        public const int RamWarn = 90, RamLimit = 96;
        static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10); // do not repeat the same notification sooner

        readonly LevelTracker cpu = new LevelTracker(), gpu = new LevelTracker(), psu = new LevelTracker(), ram = new LevelTracker();
        readonly DateTime[] lastShown = new DateTime[4];

        /// <summary>Title and advice, raised once when something becomes critical.</summary>
        public event Action<string, string> BecameCritical;

        public void Apply(Sample s, Settings cfg)
        {
            Level c = cpu.Current, g = gpu.Current, p = psu.Current, r = ram.Current;
            s.Cpu = cpu.Update(s.CpuTemp, s.CpuLimit - TempWarnBelow, s.CpuLimit, 3);
            s.Gpu = gpu.Update(s.GpuTemp, s.GpuLimit - TempWarnBelow, s.GpuLimit, 3);
            // With an estimated rating the "limit" is a guess: colour may hint at it, but it must not raise an alarm.
            s.Psu = psu.Update(s.PsuLoad * 100, PsuLimit - PsuWarnBelow, cfg.PsuKnown ? PsuLimit : double.PositiveInfinity, 4);
            s.Ram = ram.Update(s.RamLoad, RamWarn, RamLimit, 2);

            Raise(0, c, s.Cpu, CpuText(s));
            Raise(1, g, s.Gpu, GpuText(s));
            Raise(2, p, s.Psu, PsuText(s));
            Raise(3, r, s.Ram, new[] { L.T("ramAlert"), L.T("ramAdvice", L.T("ramUsed", s.RamUsedGb, s.RamTotalGb)) });
        }

        int busyFor, calmFor;

        /// <summary>True once the processor has been working hard for a minute. For computers that do not tell its temperature.</summary>
        public bool Busy(double load)
        {
            if (load >= BusyLoad) { busyFor++; calmFor = 0; }
            else if (!(load >= CalmLoad) && ++calmFor >= 10) busyFor = 0;
            else if (busyFor < BusyAfter) busyFor = Math.Max(0, busyFor - 1);
            return busyFor >= BusyAfter;
        }
        const double BusyLoad = 85, CalmLoad = 60;
        const int BusyAfter = 60; // seconds
        /// <summary>A little earlier than that, so that the name is ready in time.</summary>
        public bool SoonBusy { get { return busyFor >= BusyAfter - 4; } }

        /// <summary>The program to name, or null when none of them stands out.</summary>
        public static LoadedProgram Blame(System.Collections.Generic.List<LoadedProgram> busiestFirst)
        {
            return busiestFirst == null || busiestFirst.Count == 0 || busiestFirst[0].Load < BlameFrom ? null : busiestFirst[0];
        }

        // Title and advice
        public static string[] CpuText(Sample s) { return new[] { L.T("cpuAlert", WidgetView.Temp(s.CpuTemp)), s.CpuBy == null ? L.T("cpuAdvice") : L.T("cpuBlame", s.CpuBy.Name, WidgetView.Number(s.CpuBy.Load)) }; }
        public static string[] GpuText(Sample s) { return new[] { L.T("gpuAlert", WidgetView.Temp(s.GpuTemp)), s.GpuBy == null ? L.T("gpuAdvice") : L.T("gpuBlame", s.GpuBy.Name, WidgetView.Number(s.GpuBy.Load)) }; }
        public static string[] PsuText(Sample s) { return new[] { L.T("psuFull"), L.T("psuAdvice", WidgetView.Number(s.PsuLoad * 100)) }; }

        void Raise(int id, Level before, Level after, string[] text)
        {
            if (after != Level.Critical || before == Level.Critical) return;
            if (DateTime.UtcNow - lastShown[id] < Quiet) return;
            lastShown[id] = DateTime.UtcNow;
            if (BecameCritical != null) BecameCritical(text[0], text[1]);
        }
    }
}
