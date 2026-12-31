// SlicePowerGuard - radio side (no UI). FlexRadio TCP API, port 4992.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SlicePowerGuard
{
    public class Band
    {
        public string Name; public double Low, High;
        public int Rf = 25, Pgxl = 10, Tune = 10;   // no PGXL, PGXL active, tune
        public Band(string n, double lo, double hi) { Name = n; Low = lo; High = hi; }
    }

    public class Config
    {
        public string RadioIp = "";
        public bool Configured = false;     // nothing is enforced until the owner saves once
        public string Salt = "", Hash = "";
        public bool Accepted = false;       // the owner has acknowledged the disclaimer
        public bool StartMin = false;       // start hidden in the tray
        public readonly List<Band> Bands = new List<Band> {
            new Band("160m", 1.8, 2.0),     new Band("80m", 3.5, 4.0),    new Band("60m", 5.25, 5.45),
            new Band("40m", 7.0, 7.3),      new Band("30m", 10.1, 10.15), new Band("20m", 14.0, 14.35),
            new Band("17m", 18.068, 18.168),new Band("15m", 21.0, 21.45), new Band("12m", 24.89, 24.99),
            new Band("10m", 28.0, 29.7),    new Band("6m", 50.0, 54.0),   new Band("4m", 69.9, 70.5),
            new Band("2m", 144.0, 148.0) };

        public Band ForFrequency(double mhz)
        {
            foreach (Band b in Bands) if (b.High > 0 && mhz >= b.Low && mhz <= b.High) return b;
            // Outside the listed bands (general coverage, some transverters) the lowest limits apply.
            var o = new Band("out of band", 0, 0) { Rf = 100, Pgxl = 100, Tune = 100 };
            foreach (Band b in Bands) { o.Rf = Math.Min(o.Rf, b.Rf); o.Pgxl = Math.Min(o.Pgxl, b.Pgxl); o.Tune = Math.Min(o.Tune, b.Tune); }
            return o;
        }

        public bool IsListed(string name)
        {
            foreach (Band b in Bands) if (b.Name == name) return true;
            return false;
        }

        static int Clamp(string s, int fallback)
        {
            int v; return int.TryParse(s, out v) ? Math.Max(0, Math.Min(100, v)) : fallback;
        }

        public static Config Load(string path)
        {
            Config c = new Config();
            if (!File.Exists(path)) return c;
            foreach (string line in File.ReadAllLines(path))
            {
                int i = line.IndexOf('='); if (i < 0) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (k == "ip") c.RadioIp = v;
                else if (k == "configured") c.Configured = v == "1";
                else if (k == "salt") c.Salt = v;
                else if (k == "accepted") c.Accepted = v == "1";
                else if (k == "startmin") c.StartMin = v == "1";
                else if (k == "hash") c.Hash = v;
                else foreach (Band b in c.Bands)
                    if (k == b.Name)
                    {
                        string[] p = v.Split(',');
                        if (p.Length == 3) { b.Rf = Clamp(p[0], b.Rf); b.Pgxl = Clamp(p[1], b.Pgxl); b.Tune = Clamp(p[2], b.Tune); }
                        else if (p.Length == 2)   // file from the first test build
                        { b.Rf = Clamp(p[0], b.Rf); b.Pgxl = Math.Min(b.Rf, b.Pgxl); b.Tune = Clamp(p[1], b.Tune); }
                    }
            }
            return c;
        }

        public void Save(string path)
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("ip=" + RadioIp);
            s.AppendLine("configured=" + (Configured ? "1" : "0"));
            s.AppendLine("salt=" + Salt);
            s.AppendLine("accepted=" + (Accepted ? "1" : "0"));
            s.AppendLine("startmin=" + (StartMin ? "1" : "0"));
            s.AppendLine("hash=" + Hash);
            foreach (Band b in Bands) s.AppendLine(b.Name + "=" + b.Rf + "," + b.Pgxl + "," + b.Tune);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, s.ToString());
        }

        static string Derive(string password, byte[] salt)
        {
            using (var k = new Rfc2898DeriveBytes(password, salt, 100000))
                return Convert.ToBase64String(k.GetBytes(32));
        }

        public void SetPassword(string password)
        {
            byte[] salt = new byte[16];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(salt);
            Salt = Convert.ToBase64String(salt); Hash = Derive(password, salt);
        }

        public bool HasPassword { get { return Hash.Length > 0; } }

        public bool CheckPassword(string password)
        {
            return HasPassword && Derive(password, Convert.FromBase64String(Salt)) == Hash;
        }
    }

    public class RadioInfo
    {
        public string Ip = "", Model = "", Nickname = "", Callsign = "", Serial = "";

        // The packet is a binary header followed by "model=... serial=... ip=..." text.
        public static RadioInfo Parse(string packet)
        {
            var r = new RadioInfo();
            r.Ip = Field(packet, "ip");
            IPAddress a; if (r.Ip.Length == 0 || !IPAddress.TryParse(r.Ip, out a)) return null;
            r.Model = Field(packet, "model");
            r.Serial = Field(packet, "serial");
            r.Callsign = Field(packet, "callsign");
            r.Nickname = Field(packet, "nickname");
            if (r.Nickname.Length == 0) r.Nickname = Field(packet, "name");
            r.Nickname = r.Nickname.Replace('_', ' ');
            return r;
        }

        static string Field(string text, string key)
        {
            int i = text.IndexOf(" " + key + "=", StringComparison.Ordinal);
            if (i >= 0) i++;
            else if (key == "model") i = text.IndexOf("model=", StringComparison.Ordinal);
            if (i < 0) return "";
            i += key.Length + 1;
            int end = text.IndexOfAny(new[] { ' ', '\0' }, i);
            return end < 0 ? text.Substring(i) : text.Substring(i, end - i);
        }

        public override string ToString()
        {
            return string.Format("{0}  {1}  {2}  ({3})", Model, Nickname, Callsign, Ip);
        }
    }

    public enum AmpMode { Off, Active, Unsure }   // Off = no PGXL, or in standby

    // A PowerGenius XL as the radio reports it.
    public class Amp
    {
        public string Model = "", State = "", Ant = "";

        // ant looks like "ANT1:PORTA,ANT2:NONE". Unlisted by name means not through the amp.
        bool Feeds(string txAnt)
        {
            if (Ant.Length == 0 || txAnt.Length == 0) return true;   // unknown: assume it is in line
            foreach (string pair in Ant.Split(','))
            {
                string[] p = pair.Split(':');
                if (p.Length == 2 && p[0] == txAnt) return p[1] != "NONE";
            }
            return false;
        }

        public AmpMode ModeFor(string txAnt)
        {
            if (!Feeds(txAnt) || State == "STANDBY") return AmpMode.Off;
            if (State == "IDLE" || State.StartsWith("TRANSMIT")) return AmpMode.Active;
            return AmpMode.Unsure;   // power up, self check, fault, anything new
        }
    }

    // What was said on the wire, for troubleshooting.
    public static class Trace
    {
        public static string Path = "";
        static readonly object gate = new object();

        public static void Write(string who, string text)
        {
            if (Path.Length == 0) return;
            try
            {
                lock (gate)
                {
                    var f = new FileInfo(Path);
                    if (f.Exists && f.Length > 2000000) f.Delete();
                    File.AppendAllText(Path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + who + " " + text + Environment.NewLine);
                }
            }
            catch (Exception) { }   // never let logging stop the guard
        }

        public static string[] Read()
        {
            lock (gate) return File.Exists(Path) ? File.ReadAllLines(Path) : new string[0];
        }
    }

    // One TCP connection to the radio. Reconnecting is the owner's job.
    public class Link
    {
        TcpClient tcp; NetworkStream stream; Thread reader; int seq;
        public volatile bool Alive;
        public string Tag = "main";
        DateTime lastRx = DateTime.UtcNow, lastPing = DateTime.UtcNow;
        readonly Action<string> onLine;
        readonly object writeLock = new object();

        public Link(Action<string> onLine) { this.onLine = onLine; }

        public void Open(string host, int port)
        {
            tcp = new TcpClient();
            IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(3000)) { tcp.Close(); throw new IOException("connect timed out"); }
            tcp.EndConnect(ar);
            tcp.SendTimeout = 3000;
            stream = tcp.GetStream(); Alive = true; lastRx = DateTime.UtcNow;
            reader = new Thread(ReadLoop); reader.IsBackground = true; reader.Start();
        }

        void ReadLoop()
        {
            try
            {
                using (var r = new StreamReader(stream, Encoding.ASCII))
                {
                    string line;
                    while (Alive && (line = r.ReadLine()) != null) {
                        lastRx = DateTime.UtcNow;
                        if (line.Contains("|transmit ") || line.Contains("|client ") || line.Contains("|amplifier ") || line.StartsWith("H")
                            || (line.StartsWith("R") && !line.Contains("|0|"))) Trace.Write(Tag + " <", line);
                        onLine(line);
                    }
                }
            }
            catch (Exception) { }
            Alive = false;
        }

        public void Send(string command)
        {
            if (!Alive) return;
            try
            {
                lock (writeLock)
                {
                    byte[] b = Encoding.ASCII.GetBytes("C" + (++seq) + "|" + command + "\n");
                    stream.Write(b, 0, b.Length);
                    if (command != "ping") Trace.Write(Tag + " >", "C" + seq + "|" + command);
                }
            }
            catch (Exception) { Alive = false; }
        }

        public void Heartbeat()
        {
            if ((DateTime.UtcNow - lastPing).TotalSeconds >= 5) { lastPing = DateTime.UtcNow; Send("ping"); }
            if ((DateTime.UtcNow - lastRx).TotalSeconds > 15) Close();
        }

        public void Close() { Alive = false; try { if (tcp != null) tcp.Close(); } catch (Exception) { } }

        // "S1234|transmit a=1 b=2" -> body "transmit a=1 b=2"
        public static string StatusBody(string line)
        {
            if (line.Length == 0 || line[0] != 'S') return null;
            int i = line.IndexOf('|'); return i < 0 ? null : line.Substring(i + 1);
        }

        public static Dictionary<string, string> Pairs(string[] tokens)
        {
            var d = new Dictionary<string, string>();
            foreach (string t in tokens) { int i = t.IndexOf('='); if (i > 0) d[t.Substring(0, i)] = t.Substring(i + 1); }
            return d;
        }

        public static uint Hex(string s)
        {
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            uint v; uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v); return v;
        }
    }

    // A SmartSDR / Maestro / front panel station. Power settings are per station,
    // so each one gets its own connection bound to it.
    public class Station
    {
        class Slice { public uint Owner; public bool Tx, InUse = true; public double Mhz; public string TxAnt = "", Letter = ""; }

        public uint Handle; public string ClientId = "", Name = "", Program = "";
        public Link Link;
        public DateTime RetryAt = DateTime.MinValue;
        readonly Dictionary<string, Slice> slices = new Dictionary<string, Slice>();
        public int Rf = -1, Tune = -1;
        DateTime rfSent = DateTime.MinValue, tuneSent = DateTime.MinValue, bandSince = DateTime.MinValue;
        string txBand;                  // null until known, "" when outside the listed bands
        static readonly Config names = new Config();
        int rfTries, tuneTries;
        readonly Dictionary<string, DateTime> said = new Dictionary<string, DateTime>();
        readonly Dictionary<string, int> unsaid = new Dictionary<string, int>();
        readonly object gate = new object();
        public Action<string> Log = delegate { };

        public string Label { get { return Name.Length > 0 ? Name : (Program.Length > 0 ? Program : "station " + Handle.ToString("X8")); } }

        public void Connect(string host, int port)
        {
            lock (gate) { slices.Clear(); Rf = Tune = -1; txBand = null; }
            Link = new Link(OnLine); Link.Tag = Label;
            Link.Open(host, port);
            Link.Send("client program SlicePowerGuard");
            Link.Send("client bind client_id=" + ClientId);
            Link.Send("sub tx all");
            Link.Send("sub slice all");
        }

        void OnLine(string line)
        {
            if (line.StartsWith("R"))
            {
                string[] r = line.Split('|');
                if (r.Length > 1 && r[1] != "0") Log(Label + ": radio returned error " + r[1]);
                return;
            }
            string body = Link.StatusBody(line); if (body == null) return;
            string[] t = body.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 2) return;
            var kv = Link.Pairs(t);
            lock (gate)
            {
                if (t[0] == "transmit" && t[1] == "band")
                {
                    // The radio confirms our changes this way only, so it must be read.
                    // band_name=80 is our "80m". Other bands' stored values are ignored.
                    string name, v; int n;
                    if (kv.TryGetValue("band_name", out name) && txBand != null
                        && (txBand.Length > 0 ? txBand == name + "m" : !names.IsListed(name + "m")))
                    {
                        if (kv.TryGetValue("rfpower", out v) && int.TryParse(v, out n)) { Rf = n; rfTries = 0; }
                        if (kv.TryGetValue("tunepower", out v) && int.TryParse(v, out n)) { Tune = n; tuneTries = 0; }
                    }
                }
                else if (t[0] == "transmit")
                {
                    string v; int n;
                    if (kv.TryGetValue("rfpower", out v) && int.TryParse(v, out n)) { Rf = n; rfTries = 0; }
                    if (kv.TryGetValue("tunepower", out v) && int.TryParse(v, out n)) { Tune = n; tuneTries = 0; }
                }
                else if (t[0] == "slice")
                {
                    Slice s; string v; double f;
                    if (!slices.TryGetValue(t[1], out s)) slices[t[1]] = s = new Slice();
                    if (kv.TryGetValue("client_handle", out v)) s.Owner = Link.Hex(v);
                    if (kv.TryGetValue("tx", out v)) s.Tx = v == "1";
                    if (kv.TryGetValue("txant", out v)) s.TxAnt = v;
                    if (kv.TryGetValue("index_letter", out v)) s.Letter = v;
                    if (kv.TryGetValue("in_use", out v)) s.InUse = v == "1";
                    if (kv.TryGetValue("RF_frequency", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) s.Mhz = f;
                    if (!s.InUse) slices.Remove(t[1]);
                }
            }
        }

        public double TxMhz
        {
            get { lock (gate) { foreach (Slice s in slices.Values) if (s.Tx && s.Owner == Handle) return s.Mhz; return 0; } }
        }

        public string TxLetter
        {
            get { lock (gate) { foreach (Slice s in slices.Values) if (s.Tx && s.Owner == Handle) return s.Letter; return ""; } }
        }

        public string TxAnt
        {
            get { lock (gate) { foreach (Slice s in slices.Values) if (s.Tx && s.Owner == Handle) return s.TxAnt; return ""; } }
        }

        // Pull power back down if it is above the band limit. Lower is always allowed.
        public void Enforce(Config c, AmpMode amp)
        {
            double mhz = TxMhz;
            if (mhz <= 0 || Link == null || !Link.Alive) return;
            Band b = c.ForFrequency(mhz);
            // if the amp's state is unclear, take whichever value is lower
            int rf = amp == AmpMode.Active ? b.Pgxl : amp == AmpMode.Off ? b.Rf : Math.Min(b.Rf, b.Pgxl);
            lock (gate)
            {
                string now = b.High > 0 ? b.Name : "";
                // The power readings still belong to the old band just after a change, and acting on
                // them could push power UP. Wait for the radio to report the new band's values.
                if (now != txBand) { txBand = now; bandSince = DateTime.UtcNow; }
                if ((DateTime.UtcNow - bandSince).TotalMilliseconds < 500) return;
                Fix(b, "rfpower", "RF power", Rf, rf, ref rfSent, ref rfTries);
                Fix(b, "tunepower", "tune power", Tune, b.Tune, ref tuneSent, ref tuneTries);
            }
        }

        void Fix(Band b, string key, string what, int actual, int want, ref DateTime sent, ref int tries)
        {
            if (actual < 0 || actual <= want) return;
            // if the radio is not confirming, slow right down
            if ((DateTime.UtcNow - sent).TotalMilliseconds < (tries < 3 ? 500 : 5000)) return;
            sent = DateTime.UtcNow; tries++;
            Link.Send("transmit set " + key + "=" + want);
            Say(Label + " " + b.Name + " " + what, ": " + actual + " lowered to " + want);
        }

        // At most one message per station, band and control every 10 seconds.
        void Say(string subject, string detail)
        {
            DateTime last;
            if (said.TryGetValue(subject, out last) && (DateTime.UtcNow - last).TotalSeconds < 10)
            {
                int n; unsaid.TryGetValue(subject, out n); unsaid[subject] = n + 1; return;
            }
            int skipped; unsaid.TryGetValue(subject, out skipped); unsaid[subject] = 0; said[subject] = DateTime.UtcNow;
            Log(subject + detail + (skipped > 0 ? " (and " + skipped + " more times since the last message)" : ""));
        }
    }

    // Watches the radio for stations and enforces the limits on each.
    public class Guard
    {
        public volatile Config Cfg;
        public volatile bool Enforcing = true;
        public int Port = 4992;
        public Action<string> Log = delegate { };
        readonly Dictionary<uint, Station> stations = new Dictionary<uint, Station>();
        readonly object gate = new object();
        readonly Dictionary<uint, Amp> amps = new Dictionary<uint, Amp>();
        DateTime ampKnownAt;   // no enforcing until the radio has had time to report amplifiers
        Link main; Thread thread; volatile bool stop; volatile bool restart;
        public volatile bool Connected;
        public volatile string RadioModel = "", RadioFirmware = "";

        public Guard(Config c) { Cfg = c; }

        public void Start() { thread = new Thread(Run); thread.IsBackground = true; thread.Start(); }
        public void Stop() { stop = true; if (thread != null) thread.Join(2000); Drop(); }
        public void Reconnect() { restart = true; }

        public List<Station> Stations() { lock (gate) return new List<Station>(stations.Values); }

        void Drop()
        {
            Connected = false;
            if (main != null) main.Close();
            lock (gate) { foreach (Station s in stations.Values) if (s.Link != null) s.Link.Close(); stations.Clear(); amps.Clear(); }
        }

        public AmpMode AmpModeFor(string txAnt)
        {
            lock (gate)
            {
                AmpMode result = AmpMode.Off;
                foreach (Amp a in amps.Values)
                {
                    AmpMode m = a.ModeFor(txAnt);
                    if (m == AmpMode.Active) return m;
                    if (m == AmpMode.Unsure) result = m;
                }
                return result;
            }
        }

        public string AmpText
        {
            get
            {
                lock (gate)
                {
                    foreach (Amp a in amps.Values)
                        return "PGXL " + (a.State.Length > 0 ? a.State : "state unknown") + (a.ModeFor("") == AmpMode.Active ? " (active)" : "");
                    return "PGXL not detected";
                }
            }
        }

        void Run()
        {
            string lastError = "";
            while (!stop)
            {
                if (restart) { restart = false; Drop(); lastError = ""; }
                string host = Cfg.RadioIp;
                try
                {
                    if (host.Length == 0) { Thread.Sleep(250); continue; }
                    if (main == null || !main.Alive)
                    {
                        if (Connected) Log("Lost connection to radio");
                        Drop();
                        main = new Link(OnMain); main.Open(host, Port);
                        main.Send("client program SlicePowerGuard");
                        ampKnownAt = DateTime.UtcNow.AddSeconds(2);
                        main.Send("sub amplifier all");
                        main.Send("sub client all");
                        main.Send("info");
                        Connected = true; lastError = ""; Log("Connected to radio at " + host);
                    }
                    main.Heartbeat();
                    foreach (Station s in Stations())
                    {
                        if (s.ClientId.Length == 0) continue;
                        if (s.Link == null || !s.Link.Alive)
                        {
                            if (DateTime.UtcNow < s.RetryAt) continue;
                            s.RetryAt = DateTime.UtcNow.AddSeconds(3);
                            s.Connect(host, Port);
                            Log("Guarding " + s.Label);
                        }
                        s.Link.Heartbeat();
                        if (Enforcing && Cfg.Configured && DateTime.UtcNow >= ampKnownAt) s.Enforce(Cfg, AmpModeFor(s.TxAnt));
                    }
                    Thread.Sleep(100);
                }
                catch (Exception e)
                {
                    if (e.Message != lastError) { lastError = e.Message; Log("Cannot reach radio: " + e.Message); }
                    for (int i = 0; i < 20 && !stop && !restart; i++) Thread.Sleep(100);
                }
            }
        }

        // S..|client 0x378A1740 connected local_ptt=1 client_id=... program=SmartSDR-Win station=SHACK
        void OnMain(string line)
        {
            if (line.StartsWith("R") && line.Contains("|0|model=")) { OnInfo(line); return; }
            string body = Link.StatusBody(line); if (body == null) return;
            string[] t = body.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length >= 3 && t[0] == "amplifier") { OnAmp(t); return; }
            if (t.Length < 3 || t[0] != "client") return;
            uint h = Link.Hex(t[1]);
            var kv = Link.Pairs(t);
            lock (gate)
            {
                Station s;
                if (t[2] == "disconnected")
                {
                    if (stations.TryGetValue(h, out s)) { if (s.Link != null) s.Link.Close(); stations.Remove(h); Log(s.Label + " disconnected"); }
                    return;
                }
                if (!stations.TryGetValue(h, out s))
                {
                    if (!kv.ContainsKey("client_id") || kv["client_id"].Length == 0) return;  // not a GUI station
                    s = new Station { Handle = h, Log = Log }; stations[h] = s;
                }
                string v;
                if (kv.TryGetValue("client_id", out v) && v.Length > 0) s.ClientId = v;
                if (kv.TryGetValue("program", out v)) s.Program = v;
                if (kv.TryGetValue("station", out v)) s.Name = v.Replace('\u007f', ' ').Trim();
            }
        }

        // S..|amplifier 0x42000000 model=PowerGeniusXL ... ant=ANT1:PORTA,ANT2:NONE state=STANDBY
        void OnAmp(string[] t)
        {
            uint h = Link.Hex(t[1]);
            var kv = Link.Pairs(t);
            lock (gate)
            {
                Amp a;
                if (t[2] == "removed") { if (amps.Remove(h)) Log("PGXL went offline"); return; }
                if (!amps.TryGetValue(h, out a))
                {
                    string model;   // tuners also register as amplifiers, so check the model
                    if (!kv.TryGetValue("model", out model) || model.IndexOf("PowerGenius", StringComparison.OrdinalIgnoreCase) < 0) return;
                    amps[h] = a = new Amp { Model = model }; Log("PGXL detected");
                }
                string v;
                if (kv.TryGetValue("ant", out v)) a.Ant = v;
                if (kv.TryGetValue("state", out v) && v != a.State)
                {
                    // TRANSMIT changes every over, so only log the others
                    if (!v.StartsWith("TRANSMIT") && !a.State.StartsWith("TRANSMIT")) Log("PGXL " + v);
                    a.State = v;
                }
            }
        }

        // One line for each amplifier, for a problem report.
        public List<string> AmpDetails()
        {
            var d = new List<string>();
            lock (gate) foreach (Amp a in amps.Values) d.Add(a.Model + ", state " + a.State + ", antennas " + a.Ant);
            return d;
        }

        // R4|0|model="FLEX-6600",...,software_ver=4.4.5.42331,...   Only these two are kept, for a problem report.
        void OnInfo(string line)
        {
            foreach (string field in line.Substring(line.IndexOf("model=")).Split(','))
            {
                if (field.StartsWith("model=")) RadioModel = field.Substring(6).Trim('"');
                else if (field.StartsWith("software_ver=")) RadioFirmware = field.Substring(13).Trim('"');
            }
        }

        // Listen for discovery broadcasts (UDP 4992) and list every radio heard.
        public static List<RadioInfo> Discover(int milliseconds)
        {
            var found = new Dictionary<string, RadioInfo>();
            using (var u = new UdpClient())
            {
                u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                u.Client.Bind(new IPEndPoint(IPAddress.Any, 4992));
                DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds);
                while (DateTime.UtcNow < end)
                {
                    u.Client.ReceiveTimeout = Math.Max(1, (int)(end - DateTime.UtcNow).TotalMilliseconds);
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        RadioInfo r = RadioInfo.Parse(Encoding.ASCII.GetString(u.Receive(ref from)));
                        if (r != null) found[r.Ip] = r;
                    }
                    catch (SocketException) { break; }
                }
            }
            return new List<RadioInfo>(found.Values);
        }
    }
}
