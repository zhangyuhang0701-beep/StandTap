using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TapChain.App
{
    internal sealed class TestPadForm : Form
    {
        private readonly string _logPath;
        private readonly StreamWriter _writer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<PointF> _currentPath = new List<PointF>();
        private readonly List<PointF> _lastPath = new List<PointF>();
        private readonly float _scale;
        private bool _down;
        private Point _downClient;
        private Point _lastMoveClient;
        private long _downMs;
        private int _moveCount;
        private double _distance;
        private string _lastEventText = "在 A / B / C 区域单击或拖动，结果会显示在这里。";
        private string _lastZone = "";
        private int _clicks;
        private int _drags;
        private bool _readyLogged;

        public TestPadForm(string logPath, Rectangle? initialRect, Icon icon)
        {
            _logPath = logPath;
            Text = Texts.T("TapChain 安全测试窗口", "TapChain Safe Test Window");
            Icon = icon;
            BackColor = Color.FromArgb(14, 19, 28);
            ForeColor = Color.White;
            StartPosition = initialRect.HasValue ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
            if (initialRect.HasValue) Bounds = initialRect.Value;
            else ClientSize = new Size(1040, 690);
            MinimumSize = new Size(760, 540);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(0.75f, g.DpiX / 96f);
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
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
            Shown += delegate { LogReady(); };
            Resize += delegate { if (_readyLogged) LogReady(); Invalidate(); };
            FormClosed += delegate { if (_writer != null) { try { _writer.Dispose(); } catch { } } };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F5)
                {
                    _clicks = 0; _drags = 0; _lastPath.Clear(); _lastZone = "";
                    _lastEventText = Texts.T("计数已清零。", "Counters cleared.");
                    Invalidate();
                }
            };
        }

        private void TargetRects(out RectangleF[] rects)
        {
            float w = ClientSize.Width, h = ClientSize.Height;
            float margin = Math.Max(20f, w * 0.055f);
            float gap = Math.Max(14f, w * 0.025f);
            float top = Math.Max(118f * _scale, h * 0.19f);
            float zh = Math.Min(240f * _scale, h * 0.37f);
            float zw = (w - margin * 2 - gap * 2) / 3f;
            rects = new[]
            {
                new RectangleF(margin, top, zw, zh),
                new RectangleF(margin + zw + gap, top, zw, zh),
                new RectangleF(margin + (zw + gap) * 2, top, zw, zh)
            };
        }

        private string ZoneAt(Point p)
        {
            RectangleF[] rects;
            TargetRects(out rects);
            for (int i = 0; i < 3; i++) if (rects[i].Contains(p)) return ((char)('A' + i)).ToString();
            return "";
        }

        private void LogReady()
        {
            if (!Visible || ClientSize.Width <= 0) return;
            _readyLogged = true;
            RectangleF[] rects;
            TargetRects(out rects);
            string[] names = { "A", "B", "C" };
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"kind\":\"ready\"");
            sb.Append(",\"pid\":").Append(Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            Point origin = PointToScreen(Point.Empty);
            sb.Append(",\"clientOriginX\":").Append(origin.X.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientOriginY\":").Append(origin.Y.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientW\":").Append(ClientSize.Width.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clientH\":").Append(ClientSize.Height.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"targets\":{");
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) sb.Append(",");
                int cx = (int)Math.Round(rects[i].X + rects[i].Width / 2f);
                int cy = (int)Math.Round(rects[i].Y + rects[i].Height / 2f);
                Point sp = PointToScreen(new Point(cx, cy));
                sb.Append("\"").Append(names[i]).Append("\":[").Append(sp.X.ToString(CultureInfo.InvariantCulture)).Append(",").Append(sp.Y.ToString(CultureInfo.InvariantCulture)).Append("]");
            }
            sb.Append("}}");
            WriteLine(sb.ToString());
        }

        private void WriteLine(string line)
        {
            if (_writer == null) return;
            try { _writer.WriteLine(line); _writer.Flush(); } catch { }
        }

        private string BaseFields(string kind, Point client, string zone)
        {
            Point sp = PointToScreen(client);
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"kind\":\"{0}\",\"t\":{1},\"x\":{2},\"y\":{3},\"cx\":{4},\"cy\":{5},\"zone\":\"{6}\"",
                kind, _clock.ElapsedMilliseconds, sp.X, sp.Y, client.X, client.Y, zone ?? "");
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _down = true;
            _downClient = e.Location;
            _lastMoveClient = e.Location;
            _downMs = _clock.ElapsedMilliseconds;
            _moveCount = 0;
            _distance = 0;
            _currentPath.Clear();
            _currentPath.Add(e.Location);
            _lastZone = ZoneAt(e.Location);
            string line = BaseFields("down", e.Location, _lastZone) + "}";
            WriteLine(line);
            Invalidate();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_down) return;
            Point p = e.Location;
            double dx = p.X - _lastMoveClient.X, dy = p.Y - _lastMoveClient.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 0.5) return;
            _distance += d;
            _moveCount++;
            _lastMoveClient = p;
            if (_currentPath.Count == 0 || Math.Abs(_currentPath[_currentPath.Count - 1].X - p.X) + Math.Abs(_currentPath[_currentPath.Count - 1].Y - p.Y) >= 1.2f)
            {
                _currentPath.Add(p);
                if (_currentPath.Count > 2000) _currentPath.RemoveAt(0);
            }
            WriteLine(BaseFields("move", p, ZoneAt(p)) + "}");
            Invalidate();
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            if (!_down || e.Button != MouseButtons.Left) return;
            _down = false;
            long duration = _clock.ElapsedMilliseconds - _downMs;
            if (_currentPath.Count == 0 || _currentPath[_currentPath.Count - 1] != e.Location) _currentPath.Add(e.Location);
            bool isDrag = (_moveCount >= 2 && _distance >= 6.0) || _moveCount >= 4;
            string zone = ZoneAt(e.Location);
            Point sp = PointToScreen(e.Location);
            Point downSp = PointToScreen(_downClient);
            string line = BaseFields("up", e.Location, zone) +
                string.Format(CultureInfo.InvariantCulture, ",\"drag\":{0},\"moves\":{1},\"distance\":{2:0.0},\"durationMs\":{3},\"startX\":{4},\"startY\":{5}}}",
                    isDrag ? "true" : "false", _moveCount, _distance, duration, downSp.X, downSp.Y);
            WriteLine(line);
            _lastPath.Clear();
            _lastPath.AddRange(_currentPath);
            _currentPath.Clear();
            _lastZone = zone;
            if (isDrag)
            {
                _drags++;
                _lastEventText = Texts.T(
                    string.Format(CultureInfo.InvariantCulture, "拖动：({0},{1}) → ({2},{3}) · {4} 次移动 · {5} ms", downSp.X, downSp.Y, sp.X, sp.Y, _moveCount, duration),
                    string.Format(CultureInfo.InvariantCulture, "Drag: ({0},{1}) → ({2},{3}) · {4} moves · {5} ms", downSp.X, downSp.Y, sp.X, sp.Y, _moveCount, duration));
            }
            else
            {
                _clicks++;
                _lastEventText = Texts.T(
                    string.Format(CultureInfo.InvariantCulture, "单击 {0} · ({1},{2}) · {3:HH:mm:ss.fff}", string.IsNullOrEmpty(zone) ? "空白" : zone, sp.X, sp.Y, DateTime.Now),
                    string.Format(CultureInfo.InvariantCulture, "Click {0} · ({1},{2}) · {3:HH:mm:ss.fff}", string.IsNullOrEmpty(zone) ? "blank" : zone, sp.X, sp.Y, DateTime.Now));
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = _scale;
            float w = ClientSize.Width, h = ClientSize.Height;
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)),
                Color.FromArgb(22, 30, 45), Color.FromArgb(12, 17, 26), LinearGradientMode.Vertical)) g.FillRectangle(bg, 0, 0, w, h);

            using (Font ft = UiTheme.FontPx(20f * s, FontStyle.Bold))
                UiTheme.DrawText(g, Texts.T("TapChain 安全测试窗口", "TapChain Safe Test Window"), ft, Color.White, new RectangleF(26 * s, 18 * s, w - 52 * s, 32 * s), StringAlignment.Near);
            using (Font fs = UiTheme.FontPx(12.5f * s))
                UiTheme.DrawText(g, Texts.T("仅用于本地验证点击与拖动；把悬浮圆点拖到 A / B / C 区域中心开始测试。不会操作支付、系统设置或其他风险界面。", "For local click and drag verification only. Drag overlay dots onto A / B / C centers. No payment, system settings or other risky surfaces."),
                    fs, Color.FromArgb(158, 170, 190), new RectangleF(26 * s, 52 * s, w - 52 * s, 40 * s), StringAlignment.Near);

            RectangleF[] rects;
            TargetRects(out rects);
            string[] names = { "A", "B", "C" };
            for (int i = 0; i < 3; i++)
            {
                bool hot = !_down && _lastZone == names[i] && _lastPath.Count > 0;
                Color top = hot ? Color.FromArgb(44, 64, 92) : Color.FromArgb(33, 45, 66);
                Color bottom = hot ? Color.FromArgb(31, 52, 75) : Color.FromArgb(23, 32, 49);
                using (GraphicsPath p = UiTheme.RoundRectPath(rects[i], 24 * s))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(rects[i].X, rects[i].Y - 1, rects[i].Width, rects[i].Height + 2), top, bottom, LinearGradientMode.Vertical))
                    g.FillPath(b, p);
                UiTheme.DrawRoundRect(g, rects[i], 24 * s, hot ? Color.FromArgb(200, 86, 208, 142) : Color.FromArgb(64, 124, 150, 195), (hot ? 2f : 1.2f) * s);
                using (Font fz = UiTheme.FontPx(54f * s, FontStyle.Bold, "Segoe UI"))
                    UiTheme.DrawCenteredText(g, names[i], fz, Color.FromArgb(235, 244, 248, 255),
                        new RectangleF(rects[i].X, rects[i].Y + rects[i].Height * 0.26f, rects[i].Width, rects[i].Height * 0.42f));
                using (Font fh = UiTheme.FontPx(12.5f * s))
                    UiTheme.DrawCenteredText(g, Texts.T("本地测试目标", "LOCAL TEST TARGET"), fh, Color.FromArgb(155, 176, 203),
                        new RectangleF(rects[i].X, rects[i].Y + rects[i].Height - 38 * s, rects[i].Width, 24 * s));
            }

            DrawPath(g, _lastPath, Color.FromArgb(95, 92, 214, 255), 2.5f * s);
            DrawPath(g, _currentPath, Color.FromArgb(255, 84, 224, 140), 3f * s);
            if (_currentPath.Count > 0)
            {
                PointF tip = _currentPath[_currentPath.Count - 1];
                float r = 6 * s;
                using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, tip.X - r, tip.Y - r, r * 2, r * 2);
                using (Pen p = new Pen(Color.FromArgb(255, 52, 199, 89), 2 * s)) g.DrawEllipse(p, tip.X - r, tip.Y - r, r * 2, r * 2);
            }

            float infoTop = rects[0].Bottom + 24 * s;
            RectangleF info = new RectangleF(26 * s, infoTop, w - 52 * s, Math.Max(110 * s, h - infoTop - 24 * s));
            UiTheme.FillRoundRect(g, info, 20 * s, Color.FromArgb(26, 36, 53));
            UiTheme.DrawRoundRect(g, info, 20 * s, Color.FromArgb(52, 108, 133, 173), 1f * s);
            using (Font fl = UiTheme.FontPx(12f * s, FontStyle.Bold))
                UiTheme.DrawText(g, Texts.T("最近结果", "LATEST RESULT"), fl, Color.FromArgb(130, 148, 176), new RectangleF(info.X + 20 * s, info.Y + 12 * s, info.Width - 40 * s, 22 * s), StringAlignment.Near);
            using (Font fe = UiTheme.FontPx(15f * s, FontStyle.Bold))
                UiTheme.DrawText(g, _lastEventText, fe, Color.White, new RectangleF(info.X + 20 * s, info.Y + 38 * s, info.Width - 40 * s, 44 * s), StringAlignment.Near);
            using (Font fc = UiTheme.FontPx(12.5f * s))
            {
                string stats = Texts.T(
                    string.Format(CultureInfo.InvariantCulture, "单击 {0} 次  ·  拖动 {1} 次  ·  日志文件：{2}", _clicks, _drags, string.IsNullOrEmpty(_logPath) ? "未启用" : Path.GetFileName(_logPath)),
                    string.Format(CultureInfo.InvariantCulture, "Clicks {0}  ·  Drags {1}  ·  Log file: {2}", _clicks, _drags, string.IsNullOrEmpty(_logPath) ? "off" : Path.GetFileName(_logPath)));
                UiTheme.DrawText(g, stats, fc, Color.FromArgb(150, 166, 190), new RectangleF(info.X + 20 * s, info.Bottom - 34 * s, info.Width - 40 * s, 24 * s), StringAlignment.Near);
            }
        }

        private static void DrawPath(Graphics g, List<PointF> pts, Color color, float width)
        {
            if (pts == null || pts.Count < 2) return;
            using (Pen p = new Pen(color, width))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, pts.ToArray());
            }
        }
    }
}
