// SlicePowerGuard - Windows UI
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("SlicePowerGuard")]
[assembly: System.Reflection.AssemblyVersion("0.4.8.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.4.8.0")]

namespace SlicePowerGuard
{
    static class Program
    {
        static void Refuse(string why) { MessageBox.Show(why, "SlicePowerGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning); }

        static bool Held(string name)
        {
            try { using (Mutex.OpenExisting(name)) return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return true; }
        }

        // the first test build must not come back at the next Windows sign-in
        static void RemoveOldAutoStart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (k != null) k.DeleteValue("FlexPowerGuard", false);
            }
            catch (Exception) { }
        }

        public const string Version = "0.4.8";

        [STAThread]
        static void Main(string[] args)
        {
            if (Va3mw.Setup.HandleArguments(args)) return;   // must be first: this was the elevated installer
            // One copy per PC: across Windows users, and against earlier builds under either name.
            bool first;
            Mutex mine;
            try { mine = new Mutex(true, @"Global\SlicePowerGuard.single", out first); }
            catch (UnauthorizedAccessException) { Refuse("SlicePowerGuard is already running under another Windows user."); return; }
            using (mine)
            {
                if (!first || Held("SlicePowerGuard.single")) { Refuse("SlicePowerGuard is already running. Look for it on the taskbar."); return; }
                if (Held("FlexPowerGuard.single"))
                {
                    Refuse("The old FlexPowerGuard test build is still running and will fight this one.\n\nEnd FlexPowerGuard.exe in Task Manager, then start SlicePowerGuard again.");
                    return;
                }
                // also claim the older name, so earlier 0.4 builds refuse to start beside this one
                bool unused;
                using (new Mutex(true, "SlicePowerGuard.single", out unused))
                using (new Mutex(true, "FlexPowerGuard.single", out unused))
                {
                    RemoveOldAutoStart();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Crash.Watch();
                    // nothing touches the radio until the disclaimer is accepted
                    if (Disclaimer.Accepted(MainForm.SettingsPath)) Application.Run(new MainForm());
                }
            }
        }
    }

    // Same palette as SliceTCI: light panel, white tiles, dark buttons, blue accent.
    static class Theme
    {
        public static readonly Color Window = Hex(0xececec), Panel = Hex(0xffffff), Line = Hex(0xc9c9c9), Text = Hex(0x1e1e1e),
            Dim = Hex(0x6b6b6b), Sel = Hex(0xdcebfb), Blue = Hex(0x1565d8), Red = Hex(0xe0211b), Grey = Hex(0x8a8a8a),
            Green = Hex(0x3e8e3e), Amber = Hex(0xc88700), BlueLight = Hex(0xa9cbf5), AmberLight = Hex(0xffd27a),
            Btn = Hex(0x3a3a3a), BtnHover = Hex(0x555555), BtnOff = Hex(0xa6a6a6);

        static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }

        public static void Style(Button b)
        {
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = BtnHover; b.ForeColor = Color.White; b.UseVisualStyleBackColor = false;
            b.BackColor = b.Enabled ? Btn : BtnOff;
            b.EnabledChanged += delegate { b.BackColor = b.Enabled ? Btn : BtnOff; };
        }

        // blue for the main action
        public static void Primary(Button b)
        {
            b.FlatAppearance.MouseOverBackColor = Hex(0x1d4fbf);
            EventHandler paint = delegate { b.BackColor = b.Enabled ? Blue : BtnOff; };
            b.EnabledChanged += paint; paint(b, EventArgs.Empty);
        }

        public static void Style(DataGridView g)
        {
            g.BackgroundColor = Panel; g.GridColor = Hex(0xe2e2e2); g.BorderStyle = BorderStyle.FixedSingle;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersDefaultCellStyle.BackColor = Window;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Window;
            g.DefaultCellStyle.BackColor = Panel;
            g.DefaultCellStyle.SelectionBackColor = Sel; g.DefaultCellStyle.SelectionForeColor = Text;
        }
    }

    // Shown the first time the app runs. Declining closes the app.
    static class Disclaimer
    {
        const string Words =
            "SlicePowerGuard is NOT a FlexRadio product. FlexRadio has not reviewed it and does not support it.\n\n" +
            "You use it entirely at your own risk. It comes with no warranty of any kind, and it may fail to limit power.\n\n" +
            "It has NOT been tested on MultiFlex.\n\n" +
            "You remain responsible for your radio, amplifier, antennas and other equipment, for any damage to them, " +
            "and for operating within the terms of your licence.";

        public static bool Accepted(string path)
        {
            Config cfg = Config.Load(path);
            if (cfg.Accepted) return true;
            using (var f = new Form { Text = "SlicePowerGuard: you are on your own", ClientSize = new Size(440, 294), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false,
                                      Font = new Font("Segoe UI", 9.5f), BackColor = Theme.Window, ForeColor = Theme.Text })
            {
                var l = new Label { Text = Words }; l.SetBounds(16, 16, 408, 194);
                var c = new CheckBox { Text = "I understand and accept" }; c.SetBounds(16, 218, 408, 24);
                var ok = new Button { Text = "Continue", DialogResult = DialogResult.OK, Enabled = false }; ok.SetBounds(232, 252, 95, 30);
                var no = new Button { Text = "Quit", DialogResult = DialogResult.Cancel }; no.SetBounds(335, 252, 89, 30);
                f.Controls.AddRange(new Control[] { l, c, ok, no });
                Theme.Style(ok); Theme.Style(no);
                c.CheckedChanged += delegate { ok.Enabled = c.Checked; };
                f.CancelButton = no;
                if (f.ShowDialog() != DialogResult.OK) return false;
            }
            cfg.Accepted = true;
            try { cfg.Save(path); }
            catch (Exception e) { MessageBox.Show("Could not save your answer, so you will be asked again: " + e.Message); }
            return true;
        }
    }

    public class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlicePowerGuard", "settings.txt");
        readonly string path = SettingsPath;
        readonly Config cfg;
        readonly Guard guard;
        bool locked;
        bool oldRunning; DateTime oldChecked;
        int failures; DateTime blockedUntil, lastActivity = DateTime.Now;

        readonly TextBox ip = new TextBox(), log = new TextBox();
        readonly Button find = new Button(), lockBtn = new Button(), save = new Button(), passBtn = new Button(), exit = new Button();
        readonly DataGridView grid = new DataGridView();
        readonly CheckBox enforce = new CheckBox(), autoStart = new CheckBox();
        readonly CheckBox startMin = new CheckBox();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Label status = new Label();
        readonly Label tile = new Label(), pill = new Label();
        readonly Panel card = new Panel();
        int liveRow = -1, liveColumn = -1;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        readonly Va3mw.Setup setup = new Va3mw.Setup("SlicePowerGuard", "Power limits for a FlexRadio");
        readonly Button install = new Button(), problem = new Button();

        public MainForm()
        {
            // an installed copy cannot write next to its exe
            Trace.Path = Path.Combine(setup.Installed ? Path.GetDirectoryName(SettingsPath) : Application.StartupPath, "SlicePowerGuard-trace.log");
            Trace.Write("app", "SlicePowerGuard " + Program.Version + " on " + Environment.MachineName + ", " + DateTime.Now.ToString("yyyy-MM-dd"));
            cfg = Config.Load(path);
            guard = new Guard(cfg);
            locked = cfg.HasPassword;

            Text = "SlicePowerGuard " + Program.Version;
            ClientSize = new Size(470, 738);
            BackColor = Theme.Window; ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            Place(new Label { Text = "Radio IP:" }, 12, 15, 60, 20);
            Place(new Label { Text = "Choose a radio, or type its IP address (like 192.168.1.50), then Save and lock.",
                              ForeColor = Theme.Dim }, 12, 42, 446, 18);
            Place(ip, 76, 12, 190, 24); ip.Text = cfg.RadioIp;
            Place(find, 276, 10, 80, 28); find.Text = "Choose...";
            Place(lockBtn, 366, 10, 92, 28);

            // status card, SliceTCI style: coloured tile, two lines of text, a pill underneath
            Place(tile, 20, 76, 46, 46); tile.TextAlign = ContentAlignment.MiddleCenter; tile.ForeColor = Color.White;
            tile.BackColor = Theme.Grey; tile.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            Place(pill, 76, 108, 10, 18); pill.AutoSize = true; pill.ForeColor = Color.White; pill.Padding = new Padding(5, 1, 5, 1);
            Place(status, 74, 72, 380, 34); status.BackColor = Theme.Panel; status.TextAlign = ContentAlignment.MiddleLeft;
            Place(card, 12, 68, 446, 62); card.BackColor = Theme.Panel;

            Place(new Label { Text = "All values are percentages of the radio's full power (0 to 100).",
                              Font = new Font(Font, FontStyle.Bold) }, 12, 138, 446, 18);
            Place(grid, 12, 160, 446, 342);
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.RowTemplate.Height = 22;
            Shown += delegate { grid.ClearSelection(); ActiveControl = status; };
            // on a short or scaled-up screen, shrink the window and let it scroll
            Load += delegate { FitScreen(); };
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.Columns.Add("band", "Band"); grid.Columns.Add("rf", "No PGXL max"); grid.Columns.Add("pgxl", "PGXL max"); grid.Columns.Add("tune", "Tune max");
            grid.Columns[0].ReadOnly = true;
            foreach (DataGridViewColumn col in grid.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
            foreach (Band b in cfg.Bands) grid.Rows.Add(b.Name, b.Rf, b.Pgxl, b.Tune);

            Place(enforce, 12, 510, 446, 22); enforce.Text = "Enforce limits (always on while locked)"; enforce.Checked = true;
            Place(autoStart, 12, 534, 200, 22); autoStart.Text = "Start with Windows"; autoStart.Checked = IsAutoStart();
            Place(startMin, 214, 534, 244, 22); startMin.Text = "Start hidden in the tray"; startMin.Checked = cfg.StartMin;
            Place(save, 12, 562, 116, 30); save.Text = "Save and lock";
            Place(passBtn, 134, 562, 130, 30); passBtn.Text = "Change password";
            Place(install, 270, 562, 90, 30); install.Text = "Install...";
            Place(exit, 366, 562, 92, 30); exit.Text = "Exit";

            Place(log, 12, 602, 446, 90);
            log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical;
            Place(problem, 12, 700, 140, 28); problem.Text = "Report a problem...";
            Place(new Label { Text = "Problems are handled only as GitHub issues.", ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft }, 160, 700, 298, 28);

            foreach (Button b in new[] { find, lockBtn, save, passBtn, install, exit, problem }) Theme.Style(b);
            ip.BackColor = log.BackColor = Theme.Panel;
            Theme.Style(grid);
            Theme.Primary(lockBtn); Theme.Primary(save);
            Color[] heads = { Theme.Btn, Theme.Blue, Theme.Amber, Theme.Green };
            for (int c = 0; c < 4; c++)
            {
                var h = grid.Columns[c].HeaderCell.Style;
                h.BackColor = h.SelectionBackColor = heads[c]; h.ForeColor = h.SelectionForeColor = Color.White;
                h.Font = new Font(Font, FontStyle.Bold);
            }
            grid.Columns[0].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
            grid.Columns[0].DefaultCellStyle.ForeColor = Theme.Blue;

            guard.Log = AddLog;
            lockBtn.Click += delegate { if (locked) Unlock(); else LockNow(); };
            save.Click += delegate { if (Apply()) LockNow(); };
            passBtn.Click += delegate { if (NewPassword()) { cfg.Save(path); AddLog("Password changed"); } };
            exit.Click += delegate { Close(); };
            var setupMenu = new ContextMenuStrip();
            if (!setup.Installed) setupMenu.Items.Add("Install SlicePowerGuard...", null, delegate { InstallHere(); });
            setupMenu.Items.Add("Add to VA3MW Tools (Start menu)", null, delegate { setup.AddToTools(this); });
            setupMenu.Items.Add("Add desktop shortcut", null, delegate { setup.AddToDesktop(this); });
            install.Click += delegate { setupMenu.Show(install, 0, install.Height); };
            find.Click += delegate { ChooseRadio(); };
            problem.Click += delegate { using (var f = new ReportForm(MakeReport)) f.ShowDialog(this); };   // also while locked: it changes nothing
            enforce.CheckedChanged += delegate { guard.Enforcing = enforce.Checked; };
            grid.CellValueChanged += delegate { lastActivity = DateTime.Now; };
            ip.TextChanged += delegate { lastActivity = DateTime.Now; };
            FormClosing += OnClosing;
            timer.Interval = 250; timer.Tick += delegate { Tick(); }; timer.Start();

            using (var s = typeof(MainForm).Assembly.GetManifestResourceStream("SlicePowerGuard.icon")) Icon = new Icon(s);
            tray.Icon = Icon; tray.Text = "SlicePowerGuard";
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) FromTray(); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) BeginInvoke((MethodInvoker)ToTray); };
            FormClosed += delegate { tray.Dispose(); };
            if (cfg.StartMin && cfg.Configured) { WindowState = FormWindowState.Minimized; Shown += delegate { BeginInvoke((MethodInvoker)ToTray); }; }

            ShowLockState();
            Shown += delegate { AddLog("SlicePowerGuard " + Program.Version); };
            guard.Start();
        }

        // on a short or scaled-up screen, shrink the window and let it scroll
        void FitScreen()
        {
            if (WindowState != FormWindowState.Normal) return;
            int room = Screen.FromControl(this).WorkingArea.Height;
            if (Height > room) { AutoScroll = true; Height = room; Width += SystemInformation.VerticalScrollBarWidth; Top = 0; }
        }

        // Hidden from the taskbar. It is locked on the way down, so the tray icon opens a locked window.
        void ToTray()
        {
            if (cfg.HasPassword) LockNow();
            tray.Visible = true; Hide();
        }

        // Catch the minimize command (button, menu or taskbar click) and hide straight to the tray,
        // so the window never becomes a minimized one with a taskbar button.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x112 && ((int)m.WParam.ToInt64() & 0xFFF0) == 0xF020) { ToTray(); return; }   // WM_SYSCOMMAND, SC_MINIMIZE
            base.WndProc(ref m);
        }

        void FromTray()
        {
            Show(); WindowState = FormWindowState.Normal; Activate(); tray.Visible = false;
            FitScreen();
        }

        void Place(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }

        void AddLog(string s)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (log.TextLength > 20000) log.Text = log.Text.Substring(10000);
                    log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine);
                });
            }
            catch (InvalidOperationException) { }
        }

        string MakeReport(string latest)
        {
            var area = Screen.FromControl(this).WorkingArea;
            float dpi; using (Graphics g = CreateGraphics()) dpi = g.DpiX;
            string[] trace;
            try { trace = Trace.Read(); }
            catch (Exception e) { trace = new[] { "The log could not be read: " + e.Message }; }
            return new ReportData {
                Latest = latest, Installed = setup.Installed, AutoStart = IsAutoStart(), Locked = locked, OldGuard = oldRunning,
                Screen = area.Width + " x " + area.Height + " at " + dpi + " dpi", Cfg = cfg, Guard = guard,
                WindowLog = log.Text, CrashText = Crash.Read(), TraceLines = trace }.Text();
        }

        void Tick()
        {
            // relock an unattended, unlocked window after 5 minutes
            if (!locked && cfg.HasPassword && (DateTime.Now - lastActivity).TotalMinutes >= 5) LockNow();

            var lines = new List<string>();
            foreach (Station s in guard.Stations())
            {
                double f = s.TxMhz;
                lines.Add(f > 0 ? string.Format("{0}: TX slice {1}, {2} {3:0.000} MHz, RF {4}, Tune {5}", s.Label, s.TxLetter, cfg.ForFrequency(f).Name, f, s.Rf, s.Tune)
                                : s.Label + ": no TX slice");
            }
            // the first test build had a different name and pushes power back UP
            if ((DateTime.Now - oldChecked).TotalSeconds >= 3)
            {
                oldChecked = DateTime.Now;
                oldRunning = System.Diagnostics.Process.GetProcessesByName("FlexPowerGuard").Length > 0;
            }

            string text; Color color = Theme.Grey;
            if (!cfg.Configured) text = "Not set up: enter values, then Save and lock";
            else if (!guard.Connected) { text = "NOT CONNECTED to radio"; color = Theme.Red; }
            else if (!guard.Enforcing) { text = "PAUSED: limits are not being enforced"; color = Theme.Red; }
            else if (lines.Count == 0) text = "Connected. Waiting for SmartSDR or Maestro";
            else { text = string.Join(Environment.NewLine, lines.ToArray()); color = Theme.Blue; }
            if (oldRunning) { text = "Old FlexPowerGuard is also running." + Environment.NewLine + "End it in Task Manager."; color = Theme.Red; }
            status.Text = text;
            ShowLive(color);
        }

        // Colour the tile and pill, and light up the limit in force right now.
        void ShowLive(Color color)
        {
            Band band = null; int column = -1; AmpMode amp = AmpMode.Off;
            if (color == Theme.Blue)
                foreach (Station s in guard.Stations())
                {
                    double f = s.TxMhz;
                    if (f <= 0) continue;
                    band = cfg.ForFrequency(f); amp = guard.AmpModeFor(s.TxAnt);
                    column = amp == AmpMode.Active ? 2 : amp == AmpMode.Off ? 1 : band.Pgxl < band.Rf ? 2 : 1;
                    break;
                }
            tile.BackColor = color;
            tile.Text = band == null ? (color == Theme.Red ? "!" : "-") : band.High == 0 ? "?" : band.Name;

            string ampText = guard.Connected ? guard.AmpText : "PGXL unknown";
            pill.Text = ampText;
            pill.BackColor = ampText.Contains("FAULT") ? Theme.Red : ampText.Contains("(active)") ? Theme.Amber
                           : ampText.Contains("STANDBY") ? Theme.Green : Theme.Grey;

            int row = band == null ? -1 : cfg.Bands.IndexOf(band);
            if (row == liveRow && column == liveColumn) return;
            if (liveRow >= 0)
            {
                for (int c = 0; c < 4; c++) grid.Rows[liveRow].Cells[c].Style.BackColor = Color.Empty;
            }
            if (row >= 0)
            {
                for (int c = 0; c < 4; c++) grid.Rows[row].Cells[c].Style.BackColor = Theme.Sel;
                grid.Rows[row].Cells[column].Style.BackColor = column == 2 ? Theme.AmberLight : Theme.BlueLight;
            }
            liveRow = row; liveColumn = column;
            grid.Invalidate();
        }

        void ShowLockState()
        {
            ip.ReadOnly = locked;
            find.Enabled = enforce.Enabled = startMin.Enabled = autoStart.Enabled = save.Enabled = passBtn.Enabled = install.Enabled = exit.Enabled = !locked;
            grid.ReadOnly = locked;
            if (!locked) grid.Columns[0].ReadOnly = true;
            grid.DefaultCellStyle.ForeColor = locked ? Theme.Dim : Theme.Text;
            grid.ClearSelection();
            lockBtn.Text = locked ? "Unlock..." : "Lock";
            lockBtn.Enabled = cfg.HasPassword;
        }

        void LockNow()
        {
            grid.EndEdit();
            // drop unsaved edits
            ip.Text = cfg.RadioIp; autoStart.Checked = IsAutoStart(); startMin.Checked = cfg.StartMin;
            for (int i = 0; i < cfg.Bands.Count; i++) { grid.Rows[i].Cells[1].Value = cfg.Bands[i].Rf; grid.Rows[i].Cells[2].Value = cfg.Bands[i].Pgxl; grid.Rows[i].Cells[3].Value = cfg.Bands[i].Tune; }
            enforce.Checked = true;
            locked = true; ShowLockState();
        }

        void Unlock()
        {
            if (DateTime.Now < blockedUntil) { MessageBox.Show(this, "Too many wrong tries. Wait 30 seconds."); return; }
            string p = Prompt("Password");
            if (p == null) return;
            if (cfg.CheckPassword(p)) { failures = 0; locked = false; lastActivity = DateTime.Now; ShowLockState(); AddLog("Unlocked"); return; }
            AddLog("Wrong password");
            if (++failures >= 5) { failures = 0; blockedUntil = DateTime.Now.AddSeconds(30); }
            MessageBox.Show(this, "Wrong password.");
        }

        bool Apply()
        {
            grid.EndEdit();
            var values = new int[cfg.Bands.Count, 3];
            for (int i = 0; i < cfg.Bands.Count; i++)
                for (int j = 0; j < 3; j++)
                {
                    int v;
                    if (!int.TryParse(Convert.ToString(grid.Rows[i].Cells[j + 1].Value), out v) || v < 0 || v > 100)
                    { MessageBox.Show(this, cfg.Bands[i].Name + ": enter a whole number from 0 to 100."); return false; }
                    values[i, j] = v;
                }
            if (ip.Text.Trim().Length == 0) { MessageBox.Show(this, "Enter the radio's IP address, or click Choose."); return false; }
            if (!cfg.HasPassword && !NewPassword()) return false;

            string address = ip.Text.Trim();
            if (Uri.CheckHostName(address) == UriHostNameType.Unknown)
            { MessageBox.Show(this, "\"" + address + "\" is not an address. Type only the IP address, for example 192.168.1.50 (no port, no http://)."); return false; }
            ip.Text = address;
            bool moved = cfg.RadioIp != address;
            for (int i = 0; i < cfg.Bands.Count; i++) { cfg.Bands[i].Rf = values[i, 0]; cfg.Bands[i].Pgxl = values[i, 1]; cfg.Bands[i].Tune = values[i, 2]; }
            cfg.RadioIp = address; cfg.Configured = true; cfg.StartMin = startMin.Checked;
            try { cfg.Save(path); SetAutoStart(autoStart.Checked); }
            catch (Exception e) { MessageBox.Show(this, "Could not save: " + e.Message); return false; }
            if (moved) guard.Reconnect();
            AddLog("Settings saved");
            return true;
        }

        bool NewPassword()
        {
            string a = Prompt("New password (4 characters or more)"); if (a == null) return false;
            if (a.Length < 4) { MessageBox.Show(this, "Too short."); return false; }
            string b = Prompt("Type it again"); if (b == null) return false;
            if (a != b) { MessageBox.Show(this, "The two entries did not match."); return false; }
            if (!WrittenDown()) return false;
            cfg.SetPassword(a); return true;
        }

        // The password is only set once the owner confirms it is on paper.
        bool WrittenDown()
        {
            using (var f = new Form { Text = "Write your password down", ClientSize = new Size(420, 210), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, Font = Font, BackColor = Theme.Window })
            {
                var l = new Label { Text = "Write your password down now.\n\nThere is NO password reset. If you forget it, you must end SlicePowerGuard in Task Manager and delete this file, then enter all your settings again:\n\n%APPDATA%\\SlicePowerGuard\\settings.txt" };
                l.SetBounds(12, 12, 396, 120);
                var c = new CheckBox { Text = "I have written my password down" }; c.SetBounds(12, 138, 396, 24);
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Enabled = false }; ok.SetBounds(248, 170, 75, 28);
                var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel }; no.SetBounds(333, 170, 75, 28);
                f.Controls.AddRange(new Control[] { l, c, ok, no });
                Theme.Style(ok); Theme.Style(no);
                c.CheckedChanged += delegate { ok.Enabled = c.Checked; };
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK;
            }
        }

        string Prompt(string title)
        {
            using (var f = new Form { Text = "SlicePowerGuard", ClientSize = new Size(300, 110), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, Font = Font, BackColor = Theme.Window })
            {
                var l = new Label { Text = title }; l.SetBounds(12, 10, 276, 20);
                var t = new TextBox { UseSystemPasswordChar = true }; t.SetBounds(12, 34, 276, 24);
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK }; ok.SetBounds(128, 70, 75, 28);
                var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel }; no.SetBounds(213, 70, 75, 28);
                f.Controls.AddRange(new Control[] { l, t, ok, no });
                Theme.Style(ok); Theme.Style(no);
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        // Radio chooser. Direct IP entry is the box on the main window.
        void ChooseRadio()
        {
            using (var f = new Form { Text = "Choose a radio", ClientSize = new Size(420, 220), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, Font = Font, BackColor = Theme.Window })
            {
                var list = new ListBox(); list.SetBounds(12, 34, 396, 138);
                var note = new Label(); note.SetBounds(12, 10, 396, 20);
                var scan = new Button { Text = "Scan again" }; scan.SetBounds(12, 180, 100, 28);
                var ok = new Button { Text = "Use this radio", DialogResult = DialogResult.OK, Enabled = false }; ok.SetBounds(198, 180, 120, 28);
                var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel }; no.SetBounds(324, 180, 84, 28);
                f.Controls.AddRange(new Control[] { note, list, scan, ok, no });
                Theme.Style(scan); Theme.Style(ok); Theme.Style(no);
                f.AcceptButton = ok; f.CancelButton = no;
                list.SelectedIndexChanged += delegate { ok.Enabled = list.SelectedItem != null; };
                list.DoubleClick += delegate { if (list.SelectedItem != null) f.DialogResult = DialogResult.OK; };

                Action start = delegate
                {
                    scan.Enabled = false; ok.Enabled = false; list.Items.Clear(); note.Text = "Listening for radios...";
                    var t = new Thread(delegate()
                    {
                        var found = new List<RadioInfo>(); string error = null;
                        try { found = Guard.Discover(3000); } catch (Exception e) { error = e.Message; }
                        try
                        {
                            f.BeginInvoke((MethodInvoker)delegate
                            {
                                scan.Enabled = true;
                                foreach (RadioInfo r in found) list.Items.Add(r);
                                if (list.Items.Count > 0) list.SelectedIndex = 0;
                                note.Text = found.Count > 0 ? "Pick your radio:"
                                    : error != null ? "Scan failed: " + error : "No radio heard. Cancel and type the IP address.";
                            });
                        }
                        catch (InvalidOperationException) { }   // chooser already closed
                    });
                    t.IsBackground = true; t.Start();
                };
                scan.Click += delegate { start(); };
                f.Shown += delegate { start(); };

                if (f.ShowDialog(this) == DialogResult.OK && list.SelectedItem != null && !locked)
                {
                    var r = (RadioInfo)list.SelectedItem;
                    ip.Text = r.Ip; AddLog("Selected " + r + ". Click Save and lock to use it.");
                }
            }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            // never hold up a Windows shutdown; otherwise closing needs an unlocked window
            if (locked && e.CloseReason != CloseReason.WindowsShutDown)
            {
                e.Cancel = true; ToTray(); return;
            }
            timer.Stop(); guard.Stop();
        }

        // Only reachable while unlocked, like Exit.
        void InstallHere()
        {
            if (!setup.Install(this, "Limits are not enforced for those few seconds, and changes you have not saved are lost.")) return;
            try
            {
                if (IsAutoStart()) SetAutoStart(true, setup.Target);
                setup.StartInstalled("");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "SlicePowerGuard is installed, but could not restart. Click Exit, then start it from the Start menu.\n\n" + ex.Message);
                return;
            }
            locked = false;   // it may have locked itself while the questions were open, which would stop it closing
            Close();
        }

        static bool IsAutoStart()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("SlicePowerGuard") != null; }
            catch (Exception) { return false; }
        }

        static void SetAutoStart(bool on) { SetAutoStart(on, Application.ExecutablePath); }

        static void SetAutoStart(bool on, string exe)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("SlicePowerGuard", "\"" + exe + "\"");
                else k.DeleteValue("SlicePowerGuard", false);
            }
        }
    }
}
