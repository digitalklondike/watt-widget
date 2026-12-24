using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace WattWidget
{
    /// <summary>
    /// Looks for a newer release on GitHub and downloads it when the user says so. This is the only code that goes online.
    /// It asks for a public page like any browser does and sends nothing about the user or the computer.
    /// </summary>
    public class Updater
    {
        public string Site = Setup.Site; // tests use a server of their own
        public string File = Path.Combine(Path.GetTempPath(), "WattWidgetUpdate.exe");
        const int Timeout = 15000, MaxSize = 50 * 1024 * 1024;
        string tag;

        /// <summary>The version of the latest release, null if there is none.</summary>
        public Version Latest()
        {
            HttpWebRequest r = Request("/releases/latest");
            r.Method = "HEAD";
            r.AllowAutoRedirect = false; // the page answers with the address of the newest release, and that names the version
            using (WebResponse answer = r.GetResponse())
            {
                Match m = Regex.Match(answer.Headers["Location"] ?? "", @"/releases/tag/(v?(\d+\.\d+(\.\d+){0,2}))$");
                if (!m.Success) return null;
                tag = m.Groups[1].Value;
                return Full(Version.Parse(m.Groups[2].Value));
            }
        }

        /// <summary>Downloads the release found by Latest and makes sure it is what it says it is.</summary>
        public void Download(Version expected, Action<double> progress)
        {
            HttpWebRequest r = Request("/releases/download/" + tag + "/WattWidget.exe");
            using (WebResponse answer = r.GetResponse())
            using (Stream from = answer.GetResponseStream())
            using (FileStream to = System.IO.File.Create(File))
            {
                long size = answer.ContentLength, done = 0;
                if (size > MaxSize) throw new InvalidDataException("The file is too large.");
                var part = new byte[32768];
                for (int n; (n = from.Read(part, 0, part.Length)) > 0; )
                {
                    to.Write(part, 0, n);
                    done += n;
                    if (done > MaxSize) throw new InvalidDataException("The file is too large.");
                    if (size > 0) progress((double)done / size);
                }
                if (size > 0 && done != size) throw new InvalidDataException("The file is not complete.");
            }
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(File);
            Version got;
            if (info.ProductName != "Watt Widget" || !Version.TryParse(info.FileVersion, out got) || Full(got) != expected)
            {
                CleanUp();
                throw new InvalidDataException("The file is not Watt Widget " + Short(expected) + ".");
            }
        }

        /// <summary>The new version closes this one, takes its place and starts again.</summary>
        public void Start() { Process.Start(new ProcessStartInfo(File) { UseShellExecute = false }); }

        /// <summary>Removes the downloaded file after an update.</summary>
        public void CleanUp()
        {
            try { System.IO.File.Delete(File); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { /* still running; the next start removes it */ }
        }

        /// <summary>1.6 for 1.6.0.0, 1.6.1 for 1.6.1.0.</summary>
        public static string Short(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }

        static Version Full(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision)); }

        HttpWebRequest Request(string page)
        {
            var r = (HttpWebRequest)WebRequest.Create(Site + page);
            r.UserAgent = "WattWidget";
            r.Timeout = r.ReadWriteTimeout = Timeout;
            return r;
        }
    }
}
