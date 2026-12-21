using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TapChain.App
{
    internal static class TestLogClock
    {
        public static long UtcMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }
    }

    internal sealed class BackgroundTargetForm : Form
    {
        private readonly string _logPath;
        private readonly StreamWriter _writer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Button[] _buttons = new Button[3];
        private readonly Label _status;
        private readonly Label _title;
        private readonly Label _hint;
        private readonly float _scale;
        private bool _readyLogged;

        public BackgroundTargetForm(string logPath, Rectangle? rect, Icon icon)
        {
            _logPath = logPath;
            Text = "TapChain 后台点击测试窗口 A";
            Icon = icon;
            BackColor = Color.FromArgb(22, 30, 46);
            ForeColor = Color.White;
            StartPosition = rect.HasValue ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
            if (rect.HasValue) Bounds = rect.Value;
            else ClientSize = new Size(1200, 1050);
            MinimumSize = new Size(700, 640);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(0.75f, g.DpiX / 96f);

            _title = new Label { AutoSize = false, Text = "后台点击测试窗口 A", ForeColor = Color.White, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            _title.Font = new Font("Microsoft YaHei UI", 18f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _hint = new Label { AutoSize = false, Text = "三个标准 Windows 按钮支持 UI Automation Invoke。TapChain 在后台触发时，本窗口不需要获得焦点。", ForeColor = Color.FromArgb(166, 180, 204), BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            _hint.Font = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _status = new Label { AutoSize = false, Text = "尚未触发", ForeColor = Color.FromArgb(138, 226, 172), BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            _status.Font = new Font("Microsoft YaHei UI", 13f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Controls.Add(_title);
            Controls.Add(_hint);
            Controls.Add(_status);

            string[] names = { "A1", "A2", "A3" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                Button b = new Button
                {
                    Name = names[i],
                    AccessibleName = names[i],
                    Text = names[i],
                    Font = new Font("Segoe UI", 30f * _scale, FontStyle.Bold, GraphicsUnit.Pixel),
                    BackColor = Color.FromArgb(42, 59, 88),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Standard,
                    TabStop = false,
                    UseVisualStyleBackColor = false
                };
                b.Click += delegate { OnTargetClicked(idx, names[idx]); };
                _buttons[i] = b;
                Controls.Add(b);
            }
            if (!string.IsNullOrEmpty(_logPath))
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(_logPath));
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    _writer = new StreamWriter(new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
                    _writer.AutoFlush = true;
                }
                catch { _writer = null; }
            }
            Resize += delegate { LayoutChildren(); if (_readyLogged) LogReady(); };
            Shown += delegate { LayoutChildren(); LogReady(); };
            FormClosed += delegate { if (_writer != null) { try { _writer.Dispose(); } catch { } } };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            float s = _scale;
            int w = ClientSize.Width, h = ClientSize.Height;
            int pad = (int)Math.Round(48 * s);
            _title.SetBounds(pad, (int)Math.Round(24 * s), w - pad * 2, (int)Math.Round(42 * s));
            _hint.SetBounds(pad, (int)Math.Round(68 * s), w - pad * 2, (int)Math.Round(46 * s));
            int top = (int)Math.Round(146 * s);
            int bottomReserve = (int)Math.Round(72 * s);
            int gap = (int)Math.Round(34 * s);
            int avail = Math.Max(300, h - top - bottomReserve - gap * 2);
            int bh = Math.Max((int)Math.Round(120 * s), avail / 3);
            int bw = Math.Min((int)Math.Round(760 * s), w - pad * 2);
            int bx = (w - bw) / 2;
            for (int i = 0; i < 3; i++)
                _buttons[i].SetBounds(bx, top + i * (bh + gap), bw, bh);
            _status.SetBounds(pad, h - (int)Math.Round(48 * s), w - pad * 2, (int)Math.Round(30 * s));
        }

        private void OnTargetClicked(int index, string name)
        {
            long fg = Native.GetForegroundWindow().ToInt64();
            uint fgPid = 0;
            if (fg != 0) Native.GetWindowThreadProcessId(new IntPtr(fg), out fgPid);
            string line = string.Format(CultureInfo.InvariantCulture,
                "{{\"kind\":\"invoke\",\"utcMs\":{0},\"button\":\"{1}\",\"t\":{2},\"fgHwnd\":{3},\"fgPid\":{4},\"focusedThisWindow\":{5}}}",
                TestLogClock.UtcMs(), name, _clock.ElapsedMilliseconds, fg, fgPid, ContainsFocus ? "true" : "false");
            WriteLine(line);
            _status.Text = string.Format(CultureInfo.InvariantCulture, "最近触发：{0}  ·  {1:HH:mm:ss.fff}", name, DateTime.Now);
        }

        private void LogReady()
        {
            _readyLogged = true;
            if (_writer == null) return;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"kind\":\"ready\"");
            sb.Append(",\"pid\":").Append(Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"hwnd\":").Append(Handle.ToInt64().ToString(CultureInfo.InvariantCulture));
            Point origin = PointToScreen(Point.Empty);
            sb.Append(",\"clientOriginX\":").Append(origin.X.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientOriginY\":").Append(origin.Y.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientW\":").Append(ClientSize.Width.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientH\":").Append(ClientSize.Height.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"buttons\":{");
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) sb.Append(",");
                Point c = _buttons[i].PointToScreen(new Point(_buttons[i].Width / 2, _buttons[i].Height / 2));
                sb.Append("\"A").Append(i + 1).Append("\":[").Append(c.X.ToString(CultureInfo.InvariantCulture)).Append(",").Append(c.Y.ToString(CultureInfo.InvariantCulture)).Append("]");
            }
            sb.Append("}}");
            WriteLine(sb.ToString());
        }

        private void WriteLine(string line)
        {
            if (_writer == null) return;
            try { _writer.WriteLine(line); _writer.Flush(); } catch { }
        }
    }

    internal sealed class BackgroundTextForm : Form
    {
        public const string InitialText = "AAAA BBBB CCCC DDDD";
        private readonly string _logPath;
        private readonly StreamWriter _writer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly TextBox _edit;
        private readonly Label _title;
        private readonly Label _hint;
        private readonly float _scale;
        private bool _readyLogged;

        public BackgroundTextForm(string logPath, Rectangle? rect, Icon icon)
        {
            _logPath = logPath;
            Text = "TapChain 测试窗口 B（拖选与打字）";
            Icon = icon;
            BackColor = Color.FromArgb(246, 246, 248);
            ForeColor = Color.FromArgb(28, 28, 30);
            StartPosition = rect.HasValue ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
            if (rect.HasValue) Bounds = rect.Value;
            else ClientSize = new Size(1200, 760);
            MinimumSize = new Size(760, 480);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(0.75f, g.DpiX / 96f);

            _title = new Label { Text = "窗口 B：请在这里拖选文字并打字", Font = new Font("Microsoft YaHei UI", 17f * _scale, FontStyle.Bold, GraphicsUnit.Pixel), ForeColor = Color.FromArgb(28, 28, 30), BackColor = Color.Transparent };
            _hint = new Label { Text = "TapChain 在窗口 A 后台触发按钮时，这里的焦点、选区和输入都不应被打断。", Font = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel), ForeColor = Color.FromArgb(96, 100, 108), BackColor = Color.Transparent };
            _edit = new TextBox
            {
                Multiline = true,
                WordWrap = false,
                ScrollBars = ScrollBars.Both,
                AcceptsReturn = true,
                Font = new Font("Consolas", 26f * _scale, FontStyle.Regular, GraphicsUnit.Pixel),
                Text = InitialText,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(20, 24, 32),
                BorderStyle = BorderStyle.FixedSingle,
                HideSelection = false
            };
            _edit.MouseUp += delegate
            {
                long fg = Native.GetForegroundWindow().ToInt64();
                string line = string.Format(CultureInfo.InvariantCulture,
                    "{{\"kind\":\"selection\",\"utcMs\":{0},\"t\":{1},\"start\":{2},\"len\":{3},\"selectedB64\":\"{4}\",\"focused\":{5},\"fgHwnd\":{6}}}",
                    TestLogClock.UtcMs(), _clock.ElapsedMilliseconds, _edit.SelectionStart, _edit.SelectionLength,
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(_edit.SelectedText)), _edit.Focused ? "true" : "false", fg);
                WriteLine(line);
            };
            _edit.TextChanged += delegate
            {
                long fg = Native.GetForegroundWindow().ToInt64();
                string line = string.Format(CultureInfo.InvariantCulture,
                    "{{\"kind\":\"text\",\"utcMs\":{0},\"t\":{1},\"start\":{2},\"len\":{3},\"focused\":{4},\"fgHwnd\":{5},\"textB64\":\"{6}\"}}",
                    TestLogClock.UtcMs(), _clock.ElapsedMilliseconds, _edit.SelectionStart, _edit.SelectionLength,
                    _edit.Focused ? "true" : "false", fg, Convert.ToBase64String(Encoding.UTF8.GetBytes(_edit.Text ?? "")));
                WriteLine(line);
            };
            Controls.Add(_title);
            Controls.Add(_hint);
            Controls.Add(_edit);
            if (!string.IsNullOrEmpty(_logPath))
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(_logPath));
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    _writer = new StreamWriter(new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
                    _writer.AutoFlush = true;
                }
                catch { _writer = null; }
            }
            Resize += delegate { LayoutChildren(); if (_readyLogged) LogReady(); };
            Shown += delegate { LayoutChildren(); _edit.Focus(); LogReady(); };
            FormClosed += delegate { if (_writer != null) { try { _writer.Dispose(); } catch { } } };
        }

        private void LayoutChildren()
        {
            float s = _scale;
            int pad = (int)Math.Round(36 * s);
            int w = ClientSize.Width, h = ClientSize.Height;
            _title.SetBounds(pad, (int)Math.Round(26 * s), w - pad * 2, (int)Math.Round(38 * s));
            _hint.SetBounds(pad, (int)Math.Round(68 * s), w - pad * 2, (int)Math.Round(30 * s));
            int top = (int)Math.Round(116 * s);
            _edit.SetBounds(pad, top, w - pad * 2, Math.Max(140, h - top - pad));
        }

        private void LogReady()
        {
            _readyLogged = true;
            if (_writer == null) return;
            Point e0 = _edit.PointToScreen(Point.Empty);
            Rectangle er = new Rectangle(e0.X, e0.Y, _edit.ClientSize.Width, _edit.ClientSize.Height);
            // Screen coordinates for a drag beginning just before char 5 ("BBBB")
            // and ending just before char 14 ("DDDD"), selecting "BBBB CCCC".
            Point pStart = _edit.PointToScreen(_edit.GetPositionFromCharIndex(5));
            Point pEnd = _edit.PointToScreen(_edit.GetPositionFromCharIndex(14));
            int midY = _edit.Font.Height / 2;
            int sx = pStart.X + 1, sy = pStart.Y + midY;
            int ex = pEnd.X - 2, ey = pEnd.Y + midY;
            string json = string.Format(CultureInfo.InvariantCulture,
                "{{\"kind\":\"ready\",\"pid\":{0},\"hwnd\":{1},\"editHwnd\":{2},\"editX\":{3},\"editY\":{4},\"editW\":{5},\"editH\":{6},\"selectStartX\":{7},\"selectStartY\":{8},\"selectEndX\":{9},\"selectEndY\":{10},\"textB64\":\"{11}\",\"initialText\":\"{12}\"}}",
                Process.GetCurrentProcess().Id, Handle.ToInt64(), _edit.Handle.ToInt64(), er.X, er.Y, er.Width, er.Height,
                sx, sy, ex, ey, Convert.ToBase64String(Encoding.UTF8.GetBytes(_edit.Text ?? "")), InitialText);
            WriteLine(json);
        }

        private void WriteLine(string line)
        {
            if (_writer == null) return;
            try { _writer.WriteLine(line); _writer.Flush(); } catch { }
        }
    }
}
