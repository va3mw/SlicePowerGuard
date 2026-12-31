using System;
using System.IO;

namespace SlicePowerGuard
{
    static class ReportTests
    {
        static int failed;

        static void Same(string got, string want) { if (got != want) { failed++; Console.WriteLine("FAIL\n got  " + got + "\n want " + want); } }
        static void True(bool ok, string what) { if (!ok) { failed++; Console.WriteLine("FAIL " + what); } }

        // With a trace log and an output file, writes a report from that log instead, to check it by eye.
        static int Main(string[] args)
        {
            if (args.Length == 2)
            {
                var c = new Config();
                File.WriteAllText(args[1], new ReportData { Latest = Program.Version, Cfg = c, Guard = new Guard(c), TraceLines = File.ReadAllLines(args[0]) }.Text());
                return 0;
            }
            Filter(); Versions(); Report();
            Console.WriteLine(failed == 0 ? "ok" : failed + " failed");
            return failed;
        }

        static void Filter()
        {
            var r = new Redactor();
            r.Address("192.168.1.50", "radio");
            r.Address("flex.example.org", "radio");
            r.AddWord("Shack-PC", "computer name"); r.AddWord("Al", "user");   // too short to be safe
            r.Station("Lake\u007fHouse");
            string[,] cases = {
                { "Connected to radio at 192.168.1.50", "Connected to radio at [network 1, radio]" },
                { "Cannot reach flex.example.org", "Cannot reach [radio address]" },
                { "from 192.168.1.7, 192.168.1.7 and 10.8.0.4", "from [network 1, device 1], [network 1, device 1] and [network 2, device 1]" },
                { "from 203.0.113.7:4994", "from [public address 1]:4994" },
                { "at 2001:db8::12 and fe80::1", "at [public address 2] and [network 3, device 1]" },
                { "Guarding LAKE HOUSE on shack-pc", "Guarding [station 1] on [computer name]" },
                { "program=SmartSDR-Win station=Lake\u007fHouse", "program=SmartSDR-Win station=[station 1]" },
                { "station=X1 local_ptt=1", "station=[station 2] local_ptt=1" },
                { "Selected FLEX-6600M  Big Gun  N0CALL  (192.168.1.50). Click", "Selected FLEX-6600M [radio name] ([network 1, radio]). Click" },
                { "Selected   Big Gun    (192.168.1.50)", "Selected  [radio name] ([network 1, radio])" },
                { "client_id=C583AF53-76DA-4935-A925-07F91279174F", "client_id=[client 1]" },
                { @"at C:\Users\Al Smith\Desktop\x.exe", @"at C:\Users\[user]\Desktop\x.exe" },
                { "serial 1234-5678-6600-9012 mac 00:1C:2D:01:02:03", "serial [serial] mac [hardware address]" },
                { "heard W1AW and VE3ABC", "heard [callsign] and [callsign]" },
                { "16:09:19.727 main < S5804A370|transmit band 20 rfpower=90 freq=3.755000", "16:09:19.727 main < S5804A370|transmit band 20 rfpower=90 freq=3.755000" },
                { "firmware 4.4.5.42331, 127.0.0.1", "firmware 4.4.5.42331, 127.0.0.1" } };
            for (int i = 0; i < cases.GetLength(0); i++) Same(r.Text(cases[i, 0]), cases[i, 1]);
        }

        static void Versions()
        {
            True(Releases.Newer("0.10.0", "0.9.2"), "0.10.0 is newer");
            True(Releases.Newer("1.0", "0.9.9"), "1.0 is newer");
            True(!Releases.Newer("0.4.8", "0.4.8") && !Releases.Newer("0.4.7", "0.4.8"), "not newer");
            Same(Releases.ParseTag("{\"id\":1,\"tag_name\": \"v0.4.7\",\"name\":\"x\"}"), "0.4.7");
        }

        static void Report()
        {
            var c = new Config { RadioIp = "192.168.1.50", Salt = "SALTSALT", Hash = "HASHHASH" };
            var lines = new string[3000];
            for (int i = 0; i < lines.Length; i++)
                lines[i] = "10:00:00.000 My Shack < S1|transmit rfpower=" + i + " tunepower=3 mic_level=75";
            lines[0] = "10:00:00.000 main < S1|client 0x1 connected program=SmartSDR-Win station=My\u007fShack";
            lines[2998] = lines[2999];
            string s = new ReportData { Latest = "99.0", Cfg = c, Guard = new Guard(c), TraceLines = lines, WindowLog = "10:00:00  Guarding My Shack\r\n```" }.Text();
            foreach (string secret in new[] { "My Shack", "192.168.1.50", "SALTSALT", "HASHHASH", "mic_level", "```" }) True(!s.Contains(secret), "report holds " + secret);
            foreach (string wanted in new[] { "NOT the latest version (99.0)", "Guarding [station 1]", "[station 1] < S1|transmit rfpower=2999 tunepower=3\n" })
                True(s.Contains(wanted), "report lacks " + wanted);
            True(s.IndexOf("rfpower=2999") == s.LastIndexOf("rfpower=2999"), "an unchanged repeat is left out");
            True(s.Length < 51000 && s.Length > 40000, "report size " + s.Length);
        }
    }
}
