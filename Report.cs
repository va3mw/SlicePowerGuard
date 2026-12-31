// SlicePowerGuard - problem report: version check, private details removed, text for a GitHub issue.
// Nothing is sent. The filter follows internal/redact in SliceLink, so all VA3MW tools use the same labels.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SlicePowerGuard
{
    // Looks up the latest release. It never downloads or installs anything.
    public static class Releases
    {
        public const string Page = "https://github.com/va3mw/SlicePowerGuard/releases/latest";
        public const string NewIssue = "https://github.com/va3mw/SlicePowerGuard/issues/new?template=problem.yml";
        const string Api = "https://api.github.com/repos/va3mw/SlicePowerGuard/releases/latest";

        // Throws if GitHub cannot be reached.
        public static string Latest()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, which this compiler has no name for
            var q = (HttpWebRequest)WebRequest.Create(Api);
            q.UserAgent = "SlicePowerGuard/" + Program.Version; q.Accept = "application/vnd.github+json"; q.Timeout = 15000;
            using (var a = q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return ParseTag(r.ReadToEnd());
        }

        public static string ParseTag(string json)
        {
            Match m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9]+(?:\\.[0-9]+)+)\"");
            if (!m.Success) throw new InvalidDataException("no version in the answer from GitHub");
            return m.Groups[1].Value;
        }

        // "0.10.0" is newer than "0.9.2"
        public static bool Newer(string a, string b)
        {
            string[] x = a.Split('.'), y = b.Split('.');
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int m = i < x.Length ? int.Parse(x[i]) : 0, n = i < y.Length ? int.Parse(y[i]) : 0;
                if (m != n) return m > n;
            }
            return false;
        }
    }

    // Removes private details from text that will be made public, keeping what helps to find a
    // fault: the same address, station or client always gets the same label.
    public class Redactor
    {
        class Word { public string Value, Label; public Regex Re; }
        class Network { public int Number, Devices; }

        readonly List<Word> words = new List<Word>();
        readonly Dictionary<string, string> addresses = new Dictionary<string, string>(), ids = new Dictionary<string, string>(),
            stations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Network> nets = new Dictionary<string, Network>();
        int publics;

        static readonly Regex
            email = new Regex(@"[\w.+%-]+@[\w-]+(\.[\w-]+)+"),
            userDir = new Regex(@"([\\/]Users[\\/]+)[^\\/\r\n""]+", RegexOptions.IgnoreCase),
            chosen = new Regex(@"(Selected \S*).*\("),                 // radio name and call sign, from the radio list
            stationField = new Regex(@"\bstation=(\S+)"),
            guid = new Regex(@"\b[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\b", RegexOptions.IgnoreCase),
            callsign = new Regex(@"\b(?:[A-Z]{1,2}|[A-Z]\d|\d[A-Z])\d[A-Z]{2,4}\b"),
            serial = new Regex(@"\b\d{4}-\d{4}-\d{4}-\d{4}\b"),
            mac = new Regex(@"\b[0-9a-f]{2}(?:[:-][0-9a-f]{2}){5}\b", RegexOptions.IgnoreCase),
            secret = new Regex(@"[A-Za-z0-9_-]{32,}(?:\.[A-Za-z0-9_-]+)*"),
            ipv6 = new Regex(@"[0-9a-f]*:[0-9a-f:]*:[0-9a-f:.]*", RegexOptions.IgnoreCase),
            ipv4 = new Regex(@"\b\d{1,3}(?:\.\d{1,3}){3}\b");

        // Gives a known address a clearer label, such as "radio". A name is hidden as well.
        public void Address(string address, string name)
        {
            IPAddress ip;
            if (IPAddress.TryParse(address, out ip)) Label(ip, name); else AddWord(address, name + " address");
        }

        // Replaces a known private value wherever it appears. Values under three characters are
        // ignored: they would match inside ordinary words.
        public void AddWord(string value, string label)
        {
            value = (value ?? "").Trim();
            if (value.Length < 3) return;
            string q = Regex.Escape(value);
            if (Regex.IsMatch(value, @"^\w")) q = @"\b" + q;
            if (Regex.IsMatch(value, @"\w$")) q += @"\b";
            words.Add(new Word { Value = value, Label = "[" + label + "]", Re = new Regex(q, RegexOptions.IgnoreCase) });
            words.Sort((a, b) => b.Value.Length.CompareTo(a.Value.Length));   // longest first, so a value is not broken up
        }

        // Station names are often a call sign or the PC's name.
        public string Station(string name)
        {
            name = name.Replace('\u007f', ' ').Trim();   // the radio sends spaces this way
            if (name.Length == 0) return "";
            string l;
            if (stations.TryGetValue(name, out l)) return l;
            l = "station " + (stations.Count + 1);
            stations[name] = "[" + l + "]";
            AddWord(name, l);
            return "[" + l + "]";
        }

        public string Text(string s)
        {
            s = email.Replace(s, "[email]");
            s = userDir.Replace(s, "$1[user]");
            s = chosen.Replace(s, "$1 [radio name] (");
            s = stationField.Replace(s, m => "station=" + Station(m.Groups[1].Value));
            foreach (Word w in words) { string label = w.Label; s = w.Re.Replace(s, m => label); }
            s = guid.Replace(s, m => Id(m.Value));
            s = callsign.Replace(s, "[callsign]");
            s = serial.Replace(s, "[serial]");
            s = mac.Replace(s, "[hardware address]");
            s = secret.Replace(s, "[long code]");
            s = ipv6.Replace(s, m => Found(m.Value));
            return ipv4.Replace(s, m => Found(m.Value));
        }

        string Id(string value)
        {
            string l, k = value.ToUpperInvariant();
            if (!ids.TryGetValue(k, out l)) ids[k] = l = "[client " + (ids.Count + 1) + "]";
            return l;
        }

        string Found(string s)
        {
            IPAddress ip;
            return IPAddress.TryParse(s, out ip) ? Label(ip, "") : s;   // else a time, or too large for an address
        }

        string Label(IPAddress ip, string name)
        {
            byte[] b = ip.GetAddressBytes();
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return ip.ToString();
            string key = BitConverter.ToString(b), l;
            if (addresses.TryGetValue(key, out l)) return l;
            bool local = b.Length == 4
                ? b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)
                  || (b[0] == 100 && b[1] >= 64 && b[1] < 128)            // also used by Tailscale
                : ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
            if (local)
            {
                string net = BitConverter.ToString(b, 0, b.Length == 4 ? 3 : 8);
                Network n;
                if (!nets.TryGetValue(net, out n)) nets[net] = n = new Network { Number = nets.Count + 1 };
                if (name.Length == 0) name = "device " + (++n.Devices);
                l = "[network " + n.Number + ", " + name + "]";
            }
            else l = "[" + (name.Length > 0 ? name : "public address " + (++publics)) + "]";
            addresses[key] = l;
            return l;
        }
    }

    // The trace log, made shorter and safe to post.
    public static class TraceReport
    {
        static readonly Regex wire = new Regex(@"^(\d\d:\d\d:\d\d\.\d{3}) (.+?) ([<>]) (.*)$"), program = new Regex(@"\bprogram=(\S+)"),
            unnamed = new Regex("^station [0-9A-F]{8}$");
        // Audio, CW and other settings in a transmit message have nothing to do with power limits.
        static readonly HashSet<string> useful = new HashSet<string> { "freq", "rfpower", "tunepower", "tune", "band_name", "inhibit", "tx_antenna",
            "tx_slice_mode", "hwalc_enabled", "max_power_level", "max_internal_pa_power", "tx_rf_power_changes_allowed" };

        // Finds the station names in the log, so that they are also hidden everywhere else.
        public static void Learn(string[] lines, Redactor r)
        {
            var programs = new HashSet<string>(); var tags = new HashSet<string>();
            foreach (string l in lines)
            {
                Match m = wire.Match(l);
                if (!m.Success) continue;
                tags.Add(m.Groups[2].Value);
                foreach (Match p in program.Matches(l)) programs.Add(p.Groups[1].Value);
                r.Text(m.Groups[4].Value.Contains("station=") ? m.Groups[4].Value : "");
            }
            // A connection is named after its station, or after its program while the station has no name.
            foreach (string t in tags) if (t != "main" && !programs.Contains(t) && !unnamed.IsMatch(t)) r.Station(t);
        }

        // The newest lines that fit in room characters, oldest first. The radio repeats its transmit
        // settings all the time: a repeat is left out, unless this app sent something in between.
        public static string Newest(string[] lines, Redactor r, int room)
        {
            var all = new List<string>(); var before = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                string l = Shorten(line);
                Match m = wire.Match(l);
                if (m.Success && m.Groups[3].Value == ">") before.Clear();
                else if (l.Contains("|transmit "))
                {
                    string kind = m.Groups[2].Value + Regex.Replace(l.Substring(l.IndexOf('|')), "=\\S*", ""), old, what = l.Substring(13);
                    if (l.Contains(" band ")) kind = what.Substring(0, what.IndexOf('=') < 0 ? what.Length : what.IndexOf('='));   // each band has its own
                    if (before.TryGetValue(kind, out old) && old == what) continue;
                    before[kind] = what;
                }
                if (l.Length > 0) all.Add(l);
            }
            var keep = new List<string>();
            for (int i = all.Count - 1; i >= 0; i--)
            {
                string text = r.Text(all[i]);
                if ((room -= text.Length + 1) < 0) break;
                keep.Add(text);
            }
            keep.Reverse();
            return string.Join("\n", keep.ToArray());
        }

        static string Shorten(string line)
        {
            int at = line.IndexOf("|transmit ");
            if (at < 0 || !line.Contains(" < ")) return line;
            var s = new StringBuilder(line.Substring(0, at + 9)); bool any = false;
            foreach (string t in line.Substring(at + 10).Split(' '))
            {
                int eq = t.IndexOf('=');
                if (eq >= 0 && !useful.Contains(t.Substring(0, eq))) continue;
                any |= eq >= 0; s.Append(' ').Append(t);
            }
            return any ? s.ToString() : "";
        }
    }

    // The last unexpected error, kept for the next report.
    public static class Crash
    {
        static string Path { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(MainForm.SettingsPath), "crash.txt"); } }

        public static void Watch()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Save(e.ExceptionObject); };
            // Windows Forms shows this same window by itself, but then the details are lost.
            Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e)
            {
                Save(e.Exception);
                using (var d = new ThreadExceptionDialog(e.Exception)) if (d.ShowDialog() != DialogResult.Abort) return;
                Application.Exit(); Environment.Exit(0);
            };
        }

        static void Save(object error)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                File.WriteAllText(Path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " SlicePowerGuard " + Program.Version + Environment.NewLine + error);
            }
            catch (Exception) { }   // never let this hide the error itself
        }

        // Empty if there was none in the last two weeks.
        public static string Read()
        {
            try
            {
                if (!File.Exists(Path) || (DateTime.Now - File.GetLastWriteTime(Path)).TotalDays > 14) return "";
                string s = File.ReadAllText(Path);
                return s.Substring(0, Math.Min(s.Length, 5000));
            }
            catch (Exception e) { return "could not be read: " + e.Message; }
        }
    }

    // Everything that goes in a report. No user interface, so it can be tested.
    public class ReportData
    {
        const int MaxSize = 50000;   // GitHub accepts 65,536 characters in an issue, and the user writes some too

        public DateTime Now = DateTime.Now;
        public string Latest = "";   // empty if it could not be checked
        public bool Installed, AutoStart, Locked, OldGuard;
        public string Screen = "", User = Environment.UserName, Computer = Environment.MachineName;
        public Config Cfg;
        public Guard Guard;
        public string WindowLog = "", CrashText = "";
        public string[] TraceLines = new string[0];

        public string Text()
        {
            var r = new Redactor();
            r.Address(Cfg.RadioIp, "radio");
            r.AddWord(User, "user"); r.AddWord(Computer, "computer name");
            List<Station> stations = Guard.Stations();
            foreach (Station s in stations) r.Station(s.Name);
            TraceReport.Learn(TraceLines, r);

            var b = new StringBuilder();
            Action<string, object> line = (name, value) => b.Append((name + ":").PadRight(24)).Append(value).Append('\n');
            line("Report made", Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            line("SlicePowerGuard", Program.Version + (Latest.Length == 0 ? " (could not check for a newer version)"
                : Releases.Newer(Latest, Program.Version) ? ", NOT the latest version (" + Latest + ")" : " (latest version)"));
            line("Happened again on it", "yes, the user confirmed");
            line("Windows", WindowsVersion());
            line(".NET Framework", Environment.Version + ", release " + Machine(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release"));
            line("Screen", Screen);
            line("Installed copy", YesNo(Installed));
            line("Start with Windows", YesNo(AutoStart) + "; hidden in the tray: " + YesNo(Cfg.StartMin));
            line("Set up", YesNo(Cfg.Configured) + "; password set: " + YesNo(Cfg.HasPassword) + "; locked now: " + YesNo(Locked));
            line("Enforcing limits", YesNo(Guard.Enforcing));
            line("Old FlexPowerGuard", OldGuard ? "RUNNING" : "not running");
            line("Radio address", Cfg.RadioIp.Length == 0 ? "none" : r.Text(Cfg.RadioIp));
            line("Radio", (Guard.Connected ? "connected" : "NOT CONNECTED") + "; model " + Or(Guard.RadioModel) + ", firmware " + Or(Guard.RadioFirmware));
            foreach (string a in Guard.AmpDetails()) line("Amplifier", r.Text(a));
            if (Guard.AmpDetails().Count == 0) line("Amplifier", "PGXL not detected");
            line("Stations", stations.Count);
            foreach (Station s in stations)
            {
                double f = s.TxMhz;
                b.Append("  ").Append(s.Name.Length > 0 ? r.Station(s.Name) : "[no name]").Append(", ").Append(r.Text(Or(s.Program)))
                    .Append(s.Link != null && s.Link.Alive ? ", guarded" : ", NOT GUARDED").Append(": ");
                if (f <= 0) b.Append("no TX slice\n");
                else b.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "TX slice {0}, {1:0.000000} MHz ({2}), {3}, RF {4}, Tune {5}, limit used: {6}\n",
                    s.TxLetter, f, Cfg.ForFrequency(f).Name, Or(s.TxAnt), s.Rf, s.Tune, Guard.AmpModeFor(s.TxAnt) == AmpMode.Active ? "PGXL"
                    : Guard.AmpModeFor(s.TxAnt) == AmpMode.Off ? "No PGXL" : "the lower one");
            }
            b.Append("\nLimits (No PGXL / PGXL / Tune):\n");
            foreach (Band x in Cfg.Bands) b.Append("  ").Append(x.Name.PadRight(6)).Append(x.Rf + " / " + x.Pgxl + " / " + x.Tune + "\n");
            if (CrashText.Length > 0) b.Append("\nRecent crash:\n").Append(r.Text(CrashText)).Append('\n');

            string window = r.Text(WindowLog).Replace("\r\n", "\n").Trim();
            const int most = 12000;
            if (window.Length > most) window = window.Substring(window.IndexOf('\n', window.Length - most) + 1);
            b.Append("\nMessages in the window, newest at the end:\n").Append(window.Length > 0 ? window : "none").Append('\n');
            b.Append("\nRadio messages about power, newest at the end (unchanged repeats left out):\n");
            b.Append(TraceReport.Newest(TraceLines, r, MaxSize - b.Length)).Append('\n');
            // three back quotes would end the text block that GitHub puts this in
            return Regex.Replace(b.ToString().Replace("```", "'''"), @"[\x00-\x09\x0b-\x1f\x7f]", " ");
        }

        static string YesNo(bool v) { return v ? "yes" : "no"; }
        static string Or(string v) { return string.IsNullOrEmpty(v) ? "not known" : v; }

        static string Machine(string key, string name)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = root.OpenSubKey(key)) return Convert.ToString(k == null ? null : k.GetValue(name));
            }
            catch (Exception) { return ""; }
        }

        static string WindowsVersion()
        {
            const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string build = Machine(key, "CurrentBuildNumber"); int n;
            if (!int.TryParse(build, out n)) return Environment.OSVersion.VersionString;
            return (n >= 22000 ? "11 " : "10 ") + Machine(key, "DisplayVersion") + " (build " + build + "." + Machine(key, "UBR") + ")";
        }
    }

    // Each step unlocks the next: latest version, happened again on it, report made, GitHub.
    public class ReportForm : Form
    {
        readonly Label version = new Label(), saved = new Label();
        readonly Button get = new Button(), make = new Button(), go = new Button(), close = new Button();
        readonly CheckBox again = new CheckBox();
        readonly Func<string, string> collect;
        string latest = "", report;

        // collect gets the latest version (empty if not known) and returns the report.
        public ReportForm(Func<string, string> collect)
        {
            this.collect = collect;
            Text = "Report a problem"; ClientSize = new Size(470, 452); FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9f); BackColor = Theme.Window; ForeColor = Theme.Text;

            Head("1. Use the latest version", 12);
            Place(version, 12, 32, 300, 36); version.Text = "Checking...";
            Place(get, 318, 32, 140, 28); get.Text = "Get latest version"; get.Visible = false;
            Head("2. Make it happen again", 78);
            Note("It may already be fixed. If not, the log now shows what happened.", 98, 18);
            Place(again, 12, 118, 446, 24); again.Text = "It happened again on this version"; again.Enabled = false;
            Head("3. Collect the details", 154);
            Note("Puts your settings, status and log in a text file in Documents, and opens it. Your password is never included. " +
                 "Names, call signs, serial numbers and network addresses are replaced with labels. Nothing is sent.", 174, 50);
            Place(make, 12, 228, 140, 28); make.Text = "Make report";
            Place(saved, 160, 226, 298, 34); saved.ForeColor = Theme.Dim; saved.TextAlign = ContentAlignment.MiddleLeft;
            Head("4. Start an issue on GitHub", 272);
            Note("Problems are handled only as GitHub issues. The page is public, so read the report first. The button copies the report " +
                 "and opens GitHub: describe the problem there, and paste the report into its box. You need a free GitHub account.", 292, 50);
            Place(go, 12, 346, 230, 28); go.Text = "Copy report and open GitHub";
            Note("Do not contact FlexRadio: this is not their product.", 386, 18);
            Place(close, 368, 412, 90, 28); close.Text = "Close"; close.DialogResult = DialogResult.Cancel; CancelButton = close;
            foreach (Button b in new[] { get, make, go, close }) Theme.Style(b);
            Theme.Primary(get); Theme.Primary(go);

            get.Click += delegate { Open(Releases.Page); };
            again.CheckedChanged += delegate { report = null; saved.Text = ""; ShowSteps(); };
            make.Click += delegate { Make(); };
            go.Click += delegate { Go(); };
            Shown += delegate { Check(); };
            ShowSteps();
        }

        void Place(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }
        void Head(string s, int y) { Place(new Label { Text = s, Font = new Font(Font, FontStyle.Bold) }, 12, y, 446, 18); }
        void Note(string s, int y, int h) { Place(new Label { Text = s, ForeColor = Theme.Dim }, 12, y, 446, h); }

        void ShowSteps() { make.Enabled = again.Checked; go.Enabled = again.Checked && report != null; }

        void Check()
        {
            var t = new Thread(delegate()
            {
                string found = "";
                try { found = Releases.Latest(); } catch (Exception) { }   // the window says that it could not check
                try { BeginInvoke((MethodInvoker)delegate { ShowVersion(found); }); }
                catch (InvalidOperationException) { }   // already closed
            });
            t.IsBackground = true; t.Start();
        }

        public void ShowVersion(string found)
        {
            latest = found;
            bool old = found.Length > 0 && Releases.Newer(found, Program.Version);
            get.Visible = old || found.Length == 0;
            again.Enabled = !old;
            again.Text = "It happened again on version " + (old ? found : Program.Version);
            version.ForeColor = old ? Theme.Red : Theme.Text;
            version.Text = old ? "You have " + Program.Version + ". Update to " + found + ", then try again before you report it."
                : found.Length > 0 ? "You have the latest version, " + Program.Version + "."
                : "You have " + Program.Version + ". Could not check for a newer version, so please look on GitHub.";
        }

        void Make()
        {
            string file;
            try
            {
                string text = collect(latest).Replace("\n", "\r\n");
                file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SlicePowerGuard-report-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".txt");
                File.WriteAllText(file, text, new UTF8Encoding(true));
                report = text;
            }
            catch (Exception e) { MessageBox.Show(this, "Could not make the report: " + e.Message, Text); return; }
            saved.Text = "Saved in Documents: " + Path.GetFileName(file);
            ShowSteps();
            Open(file);
        }

        void Go()
        {
            try { Clipboard.SetText(report); }
            catch (ExternalException) { MessageBox.Show(this, "Could not copy the report. Copy the text from the file in Documents instead.", Text); }
            Open(Releases.NewIssue);
        }

        void Open(string what)
        {
            try { using (Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })) { } }
            catch (Exception e) { MessageBox.Show(this, "Could not open " + what + "\n\n" + e.Message, Text); }
        }
    }
}
