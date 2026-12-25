using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace WattWidget
{
    /// <summary>
    /// Finds out what power supply is inside. Ordinary units have no data link at all, so there are only two ways:
    /// a few digital models identify themselves over USB, and some ready-made computers carry the rating in the
    /// description of their board. In all other cases the rating is unknown until the user picks it.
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

        /// <summary>The usual sizes to choose from; Settings.xaml has a button for each.</summary>
        public static readonly int[] Sizes = { 450, 500, 550, 600, 650, 700, 750, 850, 1000, 1200, 1600 };

        public static void Detect(Settings cfg) { Detect(cfg, UsbDevices(), BoardTable()); }

        /// <summary>A unit that names itself wins over the choice of the user, and that choice over the board's description.</summary>
        public static void Detect(Settings cfg, string usbDevices, byte[] boardTable)
        {
            Unit unit = Find(usbDevices);
            if (unit != null)
            {
                cfg.PsuSource = "Usb"; cfg.PsuModel = unit.Name; cfg.PsuWatts = unit.Watts; cfg.PsuGrade = unit.Grade;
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
            cfg.PsuSource = source; cfg.PsuModel = ""; cfg.PsuGrade = "Gold";
            cfg.PsuWatts = watts > 0 ? watts : Settings.TypicalPsu;
        }

        public static Unit Find(string usbDevices)
        {
            foreach (Unit u in Digital)
                if (usbDevices.IndexOf(u.Id, StringComparison.OrdinalIgnoreCase) >= 0) return u;
            return null;
        }

        const int PowerSupplyRecord = 39, EndRecord = 127, TableHeader = 8;

        /// <summary>
        /// The rating from the "System Power Supply" record of SMBIOS, 0 = not there. Most boards fill the record with
        /// placeholders, so it counts only if the unit also has a real name. Servers with several units do not count.
        /// </summary>
        public static int FromBoard(byte[] table)
        {
            int found = 0;
            for (int at = TableHeader; at + 4 <= table.Length; )
            {
                int type = table[at], length = table[at + 1];
                if (length < 4 || type == EndRecord || at + length > table.Length) break;
                int next;
                List<string> texts = Texts(table, at + length, out next);
                if (type == PowerSupplyRecord && length >= 14)
                {
                    int watts = BitConverter.ToUInt16(table, at + 12);
                    bool named = IsReal(texts, table[at + 6]) || IsReal(texts, table[at + 7]) || IsReal(texts, table[at + 10]); // name, maker, model
                    if (named && watts >= 150 && watts <= 2400)
                    {
                        if (found > 0) return 0;
                        found = watts;
                    }
                }
                at = next;
            }
            return found;
        }

        /// <summary>The texts behind a record: each ends with a zero, the last one with two.</summary>
        static List<string> Texts(byte[] table, int at, out int next)
        {
            var texts = new List<string>();
            while (at < table.Length && table[at] != 0)
            {
                int end = Array.IndexOf(table, (byte)0, at);
                if (end < 0) end = table.Length;
                texts.Add(Encoding.ASCII.GetString(table, at, end - at).Trim());
                at = end + 1;
            }
            next = at + (texts.Count == 0 ? 2 : 1);
            return texts;
        }

        static bool IsReal(List<string> texts, int number)
        {
            if (number < 1 || number > texts.Count) return false;
            string t = texts[number - 1].ToLowerInvariant();
            foreach (string dummy in new[] { "o.e.m", "oem", "default", "not specified", "unknown", "none", "n/a", "string", "undefined" })
                if (t.Contains(dummy)) return false;
            return t.Trim('0', ' ', '.', '-', 'x').Length > 1;
        }

        [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(uint provider, uint id, byte[] buffer, int size);
        const uint Smbios = 0x52534D42; // "RSMB"

        static byte[] BoardTable()
        {
            var table = new byte[Math.Max(0, GetSystemFirmwareTable(Smbios, 0, null, 0))];
            return GetSystemFirmwareTable(Smbios, 0, table, table.Length) == table.Length ? table : new byte[0];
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
