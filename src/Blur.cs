using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace WattWidget
{
    /// <summary>
    /// Blurs whatever is behind the widget, exactly in the widget's rounded shape and as strongly as asked. The simple
    /// window blur of Windows is always a rectangle of one fixed strength, so a second window right under the widget
    /// draws it with the Windows composition engine.
    /// Needs Windows 10 1903 or later; anywhere else Create returns null and the widget is just transparent.
    /// </summary>
    public class Backdrop : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, Thread, Apartment; }

        [DllImport("coremessaging.dll")]
        static extern int CreateDispatcherQueueController(QueueOptions options, [MarshalAs(UnmanagedType.IUnknown)] out object controller);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
        }

        static object queue; // one per thread, must stay alive
        HwndSource source;
        Compositor compositor;
        DesktopWindowTarget target;
        SpriteVisual visual;
        CompositionEffectBrush brush;
        CompositionRoundedRectangleGeometry shape;

        public static Backdrop Create()
        {
            var b = new Backdrop();
            try { b.Open(); return b; }
            catch (Exception) { b.Dispose(); return null; }
        }

        void Open()
        {
            if (queue == null)
            {
                var o = new QueueOptions { Size = 12, Thread = 2, Apartment = 0 }; // this thread, apartment left as it is
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(o, out queue));
            }

            const int Popup = unchecked((int)0x80000000);
            const int ToolWindow = 0x80, ClickThrough = 0x20, Layered = 0x80000, NoActivate = 0x08000000, NoBitmap = 0x00200000;
            source = new HwndSource(new HwndSourceParameters("Watt Widget backdrop", 10, 10)
            {
                WindowStyle = Popup, ExtendedWindowStyle = ToolWindow | ClickThrough | Layered | NoActivate | NoBitmap
            });
            SetLayeredWindowAttributes(source.Handle, 0, 255, 2);

            compositor = new Compositor();
            IntPtr t;
            ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(source.Handle, false, out t);
            target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(t);
            Marshal.Release(t);
            visual = compositor.CreateSpriteVisual();
            CompositionEffectFactory factory = compositor.CreateEffectFactory(
                new BlurEffect(new CompositionEffectSourceParameter("behind")), new[] { BlurEffect.Amount });
            brush = factory.CreateBrush();
            brush.SetSourceParameter("behind", compositor.CreateBackdropBrush());
            visual.Brush = brush;
            shape = compositor.CreateRoundedRectangleGeometry();
            visual.Clip = compositor.CreateGeometricClip(shape);
            target.Root = visual;
        }

        /// <summary>Puts the blur right under a window; everything in screen pixels.</summary>
        public void Place(IntPtr above, int x, int y, int width, int height, double radius, double strength)
        {
            brush.Properties.InsertScalar(BlurEffect.Amount, (float)strength);
            visual.Size = shape.Size = new Vector2(width, height);
            shape.CornerRadius = new Vector2((float)radius);
            SetWindowPos(source.Handle, above, x, y, width, height, 0x10 | 0x40); // no activation, show
        }

        public void Hide() { SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | 0x4 | 0x10 | 0x80); }

        public void Dispose()
        {
            if (target != null) target.Dispose();
            if (compositor != null) compositor.Dispose();
            if (source != null) source.Dispose();
            target = null; compositor = null; source = null;
        }
    }

    [ComImport, Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IGraphicsEffectD2D1Interop
    {
        void GetEffectId(out Guid id);
        [PreserveSig] int GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out uint mapping);
        void GetPropertyCount(out uint count);
        void GetProperty(uint index, out IntPtr value);
        void GetSource(uint index, out IGraphicsEffectSource source);
        void GetSourceCount(out uint count);
    }

    /// <summary>Describes a Gaussian blur of adjustable strength to the Windows composition engine.</summary>
    [ComVisible(true)]
    public sealed class BlurEffect : IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectD2D1Interop
    {
        [ComImport, Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface IPropertyValueStatics
        {
            IntPtr CreateEmpty(); IntPtr CreateUInt8(byte v); IntPtr CreateInt16(short v); IntPtr CreateUInt16(ushort v);
            IntPtr CreateInt32(int v); IntPtr CreateUInt32(uint v); IntPtr CreateInt64(long v); IntPtr CreateUInt64(ulong v); IntPtr CreateSingle(float v);
        }
        [DllImport("combase.dll", PreserveSig = false)]
        static extern void RoGetActivationFactory([MarshalAs(UnmanagedType.HString)] string name, ref Guid id, out IPropertyValueStatics factory);

        public const string Amount = "Blur.BlurAmount";
        readonly IGraphicsEffectSource source;
        readonly IPropertyValueStatics values;
        string name = "Blur";

        public BlurEffect(IGraphicsEffectSource what)
        {
            source = what;
            Guid id = typeof(IPropertyValueStatics).GUID;
            RoGetActivationFactory("Windows.Foundation.PropertyValue", ref id, out values);
        }

        public string Name { get { return name; } set { name = value; } }
        public void GetEffectId(out Guid id) { id = new Guid("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5"); }
        public int GetNamedPropertyMapping(string property, out uint index, out uint mapping)
        {
            index = 0; mapping = 1; // direct
            return property == "BlurAmount" ? 0 : unchecked((int)0x80070057);
        }
        public void GetPropertyCount(out uint count) { count = 3; }
        public void GetProperty(uint index, out IntPtr value)
        {
            // strength, optimization (balanced), border (hard: no dark edge)
            IntPtr p = index == 0 ? values.CreateSingle(0) : values.CreateUInt32(1);
            Guid id = new Guid("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
            int hr = Marshal.QueryInterface(p, ref id, out value);
            Marshal.Release(p);
            Marshal.ThrowExceptionForHR(hr);
        }
        public void GetSource(uint index, out IGraphicsEffectSource s) { s = source; }
        public void GetSourceCount(out uint count) { count = 1; }
    }
}
