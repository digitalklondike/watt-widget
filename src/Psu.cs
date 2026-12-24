using System;
using System.Runtime.InteropServices;

namespace WattWidget
{
    /// <summary>
    /// Finds out what power supply is inside. Ordinary units have no data link at all, so there are only two ways:
    /// a few digital models identify themselves over USB, and for the rest a typical size is worked out from the parts.
    /// </summary>
    public static class PsuDetector
    {
        public class Unit { public string Id, Name, Grade; public int Watts; }

        static Unit U(string id, string name, int watts, string grade) { return new Unit { Id = id, Name = name, Watts = watts, Grade = grade }; }

        // USB ids as used by the Linux corsair-psu driver and by liquidctl
        static readonly Unit[] Digital =
        {
            U("VID_1B1C&PID_1C03", "Corsair HX550i", 550, "Platinum"), U("VID_1B1C&PID_1C04", "Corsair HX650i", 650, "Platinum"),
            U("VID_1B1C&PID_1C05", "Corsair HX750i", 750, "Platinum"), U("VID_1B1C&PID_1C06", "Corsair HX850i", 850, "Platinum"),
            U("VID_1B1C&PID_1C07", "Corsair HX1000i", 1000, "Platinum"), U("VID_1B1C&PID_1C08", "Corsair HX1200i", 1200, "Platinum"),
            U("VID_1B1C&PID_1C1E", "Corsair HX1000i", 1000, "Platinum"), U("VID_1B1C&PID_1C1F", "Corsair HX1500i", 1500, "Platinum"),
            U("VID_1B1C&PID_1C23", "Corsair HX1200i", 1200, "Platinum"), U("VID_1B1C&PID_1C27", "Corsair HX1200i", 1200, "Platinum"),
            U("VID_1B1C&PID_1C09", "Corsair RM550i", 550, "Gold"), U("VID_1B1C&PID_1C0A", "Corsair RM650i", 650, "Gold"),
            U("VID_1B1C&PID_1C0B", "Corsair RM750i", 750, "Gold"), U("VID_1B1C&PID_1C0C", "Corsair RM850i", 850, "Gold"),
            U("VID_1B1C&PID_1C0D", "Corsair RM1000i", 1000, "Gold"),
            U("VID_7793&PID_5911", "NZXT E500", 500, "Gold"), U("VID_7793&PID_5912", "NZXT E650", 650, "Gold"), U("VID_7793&PID_2500", "NZXT E850", 850, "Gold")
        };

        static readonly int[] Sizes = { 450, 550, 650, 750, 850, 1000, 1200, 1600 };
        const double BaseWatts = 45, ProvenShare = 0.85, Headroom = 1.4; // lands on or one step above what card makers recommend
        const int UnknownCardSize = 650;

        /// <summary>
        /// Updates the settings. A saved rating is only replaced by a unit that names itself: a guess must not overwrite it.
        /// </summary>
        public static void Detect(Settings cfg, double gpuMaxWatts, bool strongCpu, string usbDevices)
        {
            Unit unit = Find(usbDevices);
            if (unit != null)
            {
                cfg.PsuSource = "Usb"; cfg.PsuModel = unit.Name; cfg.PsuWatts = unit.Watts; cfg.PsuGrade = unit.Grade;
            }
            else if (cfg.PsuSource != "Saved")
            {
                cfg.PsuSource = "Estimate"; cfg.PsuModel = ""; cfg.PsuGrade = "Gold";
                cfg.PsuWatts = Estimate(gpuMaxWatts, strongCpu, cfg.PsuProven);
            }
        }

        public static Unit Find(string usbDevices)
        {
            foreach (Unit u in Digital)
                if (usbDevices.IndexOf(u.Id, StringComparison.OrdinalIgnoreCase) >= 0) return u;
            return null;
        }

        /// <param name="proven">Watts the unit has already carried without switching off: it cannot be smaller than that.</param>
        public static int Estimate(double gpuMaxWatts, bool strongCpu, double proven)
        {
            double parts = double.IsNaN(gpuMaxWatts) ? UnknownCardSize : (gpuMaxWatts + (strongCpu ? 230 : 180) + BaseWatts) * Headroom;
            double need = Math.Max(parts, proven / ProvenShare);
            foreach (int size in Sizes) if (size >= need) return size;
            return Sizes[Sizes.Length - 1];
        }

        const uint ByEnumerator = 0x1, PresentOnly = 0x100;
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, uint flags);

        /// <summary>Ids of all USB devices that are plugged in now.</summary>
        public static string UsbDevices()
        {
            int length;
            if (CM_Get_Device_ID_List_SizeW(out length, "USB", ByEnumerator | PresentOnly) != 0 || length <= 0) return "";
            var buffer = new char[length];
            return CM_Get_Device_ID_ListW("USB", buffer, length, ByEnumerator | PresentOnly) == 0 ? new string(buffer) : "";
        }
    }
}
