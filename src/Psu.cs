using System;
using System.Runtime.InteropServices;

namespace WattWidget
{
    /// <summary>
    /// Finds out what power supply is inside. Ordinary units have no data link at all, so there are only two ways:
    /// a few digital models identify themselves over USB, and some ready-made computers carry the rating in the
    /// description of their board. In all other cases the rating is unknown until the user picks it.
    /// </summary>
    public static class PsuDetector
    {
        public class Unit { public string Id, Name; public int Watts; }

        static Unit U(string id, string name, int watts) { return new Unit { Id = id, Name = name, Watts = watts }; }

        // USB ids as used by the Linux corsair-psu driver and by liquidctl
        static readonly Unit[] Digital =
        {
            U("VID_1B1C&PID_1C03", "Corsair HX550i", 550), U("VID_1B1C&PID_1C04", "Corsair HX650i", 650),
            U("VID_1B1C&PID_1C05", "Corsair HX750i", 750), U("VID_1B1C&PID_1C06", "Corsair HX850i", 850),
            U("VID_1B1C&PID_1C07", "Corsair HX1000i", 1000), U("VID_1B1C&PID_1C08", "Corsair HX1200i", 1200),
            U("VID_1B1C&PID_1C1E", "Corsair HX1000i", 1000), U("VID_1B1C&PID_1C1F", "Corsair HX1500i", 1500),
            U("VID_1B1C&PID_1C23", "Corsair HX1200i", 1200), U("VID_1B1C&PID_1C27", "Corsair HX1200i", 1200),
            U("VID_1B1C&PID_1C09", "Corsair RM550i", 550), U("VID_1B1C&PID_1C0A", "Corsair RM650i", 650),
            U("VID_1B1C&PID_1C0B", "Corsair RM750i", 750), U("VID_1B1C&PID_1C0C", "Corsair RM850i", 850),
            U("VID_1B1C&PID_1C0D", "Corsair RM1000i", 1000),
            U("VID_7793&PID_5911", "NZXT E500", 500), U("VID_7793&PID_5912", "NZXT E650", 650), U("VID_7793&PID_2500", "NZXT E850", 850)
        };

        /// <summary>The usual sizes to choose from; Settings.xaml has a button for each.</summary>
        public static readonly int[] Sizes = { 450, 500, 550, 600, 650, 700, 750, 850, 1000, 1200, 1600 };

        public static void Detect(Settings cfg) { Detect(cfg, UsbDevices(), Smbios.Read()); }

        /// <summary>A unit that names itself wins over the choice of the user, and that choice over the board's description.</summary>
        public static void Detect(Settings cfg, string usbDevices, byte[] boardTable)
        {
            Unit unit = Find(usbDevices);
            if (unit != null)
            {
                cfg.PsuSource = "Usb"; cfg.PsuModel = unit.Name; cfg.PsuWatts = unit.Watts;
                return;
            }
            if (cfg.PsuSource == "Saved") return;
            int watts = FromBoard(boardTable);
            Set(cfg, watts > 0 ? "Board" : "", watts);
        }

        /// <summary>The user picked a size; 0 = find out by itself.</summary>
        public static void Choose(Settings cfg, int watts)
        {
            Set(cfg, watts > 0 ? "Saved" : "", watts);
            if (watts == 0) Detect(cfg);
        }

        static void Set(Settings cfg, string source, int watts)
        {
            cfg.PsuSource = source; cfg.PsuModel = "";
            if (watts > 0) cfg.PsuWatts = watts;
        }

        public static Unit Find(string usbDevices)
        {
            foreach (Unit u in Digital)
                if (usbDevices.IndexOf(u.Id, StringComparison.OrdinalIgnoreCase) >= 0) return u;
            return null;
        }

        const int PowerSupplyRecord = 39;

        /// <summary>
        /// The rating from the "System Power Supply" record of SMBIOS, 0 = not there. Most boards fill the record with
        /// placeholders, so it counts only if the unit also has a real name. Servers with several units do not count.
        /// </summary>
        public static int FromBoard(byte[] table)
        {
            int found = 0;
            foreach (Smbios.Record r in Smbios.Records(table))
            {
                int watts = r.Word(12);
                bool named = r.Text(6) != "" || r.Text(7) != "" || r.Text(10) != ""; // name, maker, model
                if (r.Type != PowerSupplyRecord || !named || watts < 150 || watts > 2400) continue;
                if (found > 0) return 0;
                found = watts;
            }
            return found;
        }

        const uint ByEnumerator = 0x1, PresentOnly = 0x100;
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, uint flags);

        /// <summary>Ids of all USB devices that are plugged in now.</summary>
        static string UsbDevices()
        {
            int length;
            if (CM_Get_Device_ID_List_SizeW(out length, "USB", ByEnumerator | PresentOnly) != 0 || length <= 0) return "";
            var buffer = new char[length];
            return CM_Get_Device_ID_ListW("USB", buffer, length, ByEnumerator | PresentOnly) == 0 ? new string(buffer) : "";
        }
    }
}
