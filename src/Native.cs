using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace WattWidget
{
    /// <summary>Window behaviour that WPF does not offer.</summary>
    static class NativeWindow
    {
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

        const int ExStyle = -20;
        const long Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
        const uint KeepPlaceNoActivate = 0x1 | 0x2 | 0x10; // NOSIZE | NOMOVE | NOACTIVATE

        /// <summary>No focus, no Alt+Tab entry and, if asked, no mouse.</summary>
        public static void MakeOverlay(Window w, bool clickThrough)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            long style = GetWindowLongPtr(h, ExStyle).ToInt64() | ToolWindow | NoActivate;
            SetWindowLongPtr(h, ExStyle, new IntPtr(clickThrough ? style | Transparent : style & ~Transparent));
        }

        public static void Raise(Window w, bool topmost)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h != IntPtr.Zero) SetWindowPos(h, topmost ? new IntPtr(-1) : IntPtr.Zero, 0, 0, 0, 0, KeepPlaceNoActivate);
        }

        /// <summary>
        /// Above every ordinary window, without staying there. Windows ignores a plain request to go above the window in
        /// use, so the widget becomes an always-on-top window for a moment.
        /// </summary>
        public static void RaiseOnce(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, KeepPlaceNoActivate);
            SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, KeepPlaceNoActivate);
        }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box box);

        /// <summary>Where a window is, in screen pixels.</summary>
        public static Int32Rect Bounds(IntPtr h)
        {
            Box b;
            return GetWindowRect(h, out b) ? new Int32Rect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top) : Int32Rect.Empty;
        }

        /// <summary>Work area of the monitor under a point, in WPF units.</summary>
        public static Rect ScreenArea(double x, double y)
        {
            double k = Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
            Drawing.Rectangle a = Forms.Screen.FromPoint(new Drawing.Point((int)(x * k), (int)(y * k))).WorkingArea;
            return new Rect(a.X / k, a.Y / k, a.Width / k, a.Height / k);
        }
    }

    /// <summary>
    /// Shows a Windows notification without the Windows sound: the program has its own sound with its own switch,
    /// and the standard NotifyIcon cannot stay silent.
    /// </summary>
    static class QuietToast
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Data
        {
            public int Size; public IntPtr Window; public int Id, Flags, Callback; public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public int State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public int Timeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
            public int InfoFlags; public Guid Item; public IntPtr BalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool Shell_NotifyIconW(int message, ref Data data);

        public static bool Show(Forms.NotifyIcon icon, string title, string text)
        {
            const int Modify = 1, HasInfo = 0x10, Warning = 0x2, NoSound = 0x10;
            const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
            var window = (Forms.NativeWindow)typeof(Forms.NotifyIcon).GetField("window", Private).GetValue(icon);
            var d = new Data
            {
                Size = Marshal.SizeOf(typeof(Data)), Window = window.Handle,
                Id = (int)typeof(Forms.NotifyIcon).GetField("id", Private).GetValue(icon),
                Flags = HasInfo, InfoTitle = title, Info = text, InfoFlags = Warning | NoSound
            };
            return Shell_NotifyIconW(Modify, ref d);
        }
    }
}
