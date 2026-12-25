using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace WattWidget
{
    /// <summary>The description of the computer that its board gives to Windows.</summary>
    public static class Smbios
    {
        public class Record
        {
            public int Type;
            public byte[] Data;
            public List<string> Texts;
            public int Word(int at) { return at + 2 <= Data.Length ? BitConverter.ToUInt16(Data, at) : 0; }

            /// <summary>The text a field points to, empty if it is missing or a placeholder of the maker.</summary>
            public string Text(int at)
            {
                int number = at < Data.Length ? Data[at] : 0;
                if (number < 1 || number > Texts.Count) return "";
                string t = Texts[number - 1], low = t.ToLowerInvariant();
                foreach (string dummy in new[] { "o.e.m", "oem", "default", "not specified", "unknown", "none", "n/a", "string", "undefined" })
                    if (low.Contains(dummy)) return "";
                return t.Trim('0', ' ', '.', '-', 'x').Length > 1 ? t : "";
            }
        }

        const int Header = 8, End = 127;

        public static List<Record> Records(byte[] table)
        {
            var records = new List<Record>();
            for (int at = Header; at + 4 <= table.Length; )
            {
                int length = table[at + 1];
                if (length < 4 || table[at] == End || at + length > table.Length) break;
                var r = new Record { Type = table[at], Data = new byte[length], Texts = new List<string>() };
                Array.Copy(table, at, r.Data, 0, length);
                at += length;
                // The texts follow: each ends with a zero, the last one with two.
                while (at < table.Length && table[at] != 0)
                {
                    int end = Array.IndexOf(table, (byte)0, at);
                    if (end < 0) end = table.Length;
                    r.Texts.Add(Encoding.ASCII.GetString(table, at, end - at).Trim());
                    at = end + 1;
                }
                at += r.Texts.Count == 0 ? 2 : 1;
                records.Add(r);
            }
            return records;
        }

        [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(uint provider, uint id, byte[] buffer, int size);
        const uint Provider = 0x52534D42; // "RSMB"

        public static byte[] Read()
        {
            var table = new byte[Math.Max(0, GetSystemFirmwareTable(Provider, 0, null, 0))];
            return GetSystemFirmwareTable(Provider, 0, table, table.Length) == table.Length ? table : new byte[0];
        }
    }
}
