using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TapChain.App
{
    internal sealed class MainForm : Form
    {
        private enum Page
        {
            Home,
            Settings
        }

        private struct HitRegion
        {
            public RectangleF Rect;
            public int Id;
        }

        private readonly AppHost _host;
        private readonly AppSettings _settings;
        private readonly float _scale;
        private readonly List<HitRegion> _hits = new List<HitRegion>();
        private Page _page = Page.Home;
        private int _hoverId = -1;
        private int _pressedId = -1;
        private bool _allowClose;
        private bool _closeRequestPosted;

        public MainForm(AppHost host, AppSettings settings, Icon icon)
        {
            _host = host;
            _settings = settings;
            Text = "TapChain";
            Icon = icon;
            BackColor = Color.FromArgb(246, 246, 247);
            ForeColor = UiTheme.Ink;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(0.75f, g.DpiX / 96f);
            ClientSize = new Size((int)Math.Round(1080 * _scale), (int)Math.Round(820 * _scale));
            MinimumSize = new Size((int)Math.Round(920 * _scale), (int)Math.Round(700 * _scale));
            MouseMove += OnMouseMove;
            MouseLeave += delegate { SetHover(-1); };
            MouseDown += OnMouseDown;
            MouseUp += OnMouseUp;
            KeyDown += OnKeyDown;
        }

        public bool AllowClose { get { return _allowClose; } }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        public void ShowHome(bool showWindow)
        {
            _page = Page.Home;
            _hoverId = -1;
            _pressedId = -1;
            if (showWindow)
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                BringToFront();
            }
            Invalidate();
        }

        public void RefreshUi()
        {
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                if (!_closeRequestPosted)
                {
                    _closeRequestPosted = true;
                    BeginInvoke(new Action(_host.ExitApplication));
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                _host.EmergencyStopFromHotkey();
                return;
            }
            base.WndProc(ref m);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && _page == Page.Settings)
            {
                _page = Page.Home;
                Invalidate();
            }
        }

        private void SetHover(int id)
        {
            if (_hoverId == id) return;
            _hoverId = id;
            Cursor = id >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        private int HitTest(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
                if (_hits[i].Rect.Contains(p)) return _hits[i].Id;
            return -1;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            SetHover(HitTest(e.Location));
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _pressedId = HitTest(e.Location);
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            int pressed = _pressedId;
            _pressedId = -1;
            if (pressed < 0 || pressed != HitTest(e.Location)) return;
            switch (pressed)
            {
                case 10: _page = Page.Settings; Invalidate(); break;
                case 11: _host.EnterMode(ModeKind.Click); break;
                case 12: _host.EnterMode(ModeKind.Swipe); break;
                case 13: _host.OpenTestPad(); break;
                case 20: _page = Page.Home; Invalidate(); break;
                case 21:
                    _settings.InstructionsVisible = !_settings.InstructionsVisible;
                    _host.SaveSettings();
                    Invalidate();
                    break;
                case 22: SetLanguage(LangMode.System); break;
                case 23: SetLanguage(LangMode.Zh); break;
                case 24: SetLanguage(LangMode.En); break;
                case 25: _host.OpenTestPad(); break;
            }
        }

        private void SetLanguage(LangMode mode)
        {
            _settings.Language = mode;
            Texts.Mode = mode;
            _host.SaveSettings();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            _hits.Clear();
            if (_page == Page.Home) PaintHome(g);
            else PaintSettings(g);
        }

        private static RectangleF R(float x, float y, float w, float h)
        {
            return new RectangleF(x, y, w, h);
        }

        private void PaintHome(Graphics g)
        {
            float s = _scale;
            float w = ClientSize.Width, h = ClientSize.Height;
            float pad = 28 * s;
            float header = 62 * s;
            PaintHeader(g, Texts.T("TapChain", "TapChain"), false, true);

            float footerH = 58 * s;
            bool guides = _settings.InstructionsVisible;
            float cardsTop = header + 8 * s;
            float cardsBottom = guides ? cardsTop + Math.Min(236 * s, h * 0.30f) : h - footerH - 18 * s;
            float cardH = Math.Max(190 * s, cardsBottom - cardsTop);
            float gap = 18 * s;
            float cardW = (w - pad * 2 - gap) / 2f;
            RectangleF clickCard = R(pad, cardsTop, cardW, cardH);
            RectangleF swipeCard = R(pad + cardW + gap, cardsTop, cardW, cardH);
            if (cardH > 252 * s) cardH = Math.Min(cardH, 340 * s);
            if (!guides)
            {
                float centeredTop = Math.Max(cardsTop, (h - footerH - 340 * s) / 2f);
                clickCard.Y = centeredTop;
                swipeCard.Y = centeredTop;
                clickCard.Height = swipeCard.Height = Math.Min(340 * s, h - footerH - centeredTop - 24 * s);
            }
            PaintModeCard(g, clickCard, true, _hoverId == 11);
            PaintModeCard(g, swipeCard, false, _hoverId == 12);
            _hits.Add(new HitRegion { Rect = clickCard, Id = 11 });
            _hits.Add(new HitRegion { Rect = swipeCard, Id = 12 });

            if (guides)
            {
                float guideTop = clickCard.Bottom + 20 * s;
                float colGap = 28 * s;
                float colW = (w - pad * 2 - colGap) / 2f;
                PaintGuideColumn(g, new RectangleF(pad, guideTop, colW, footerH > 0 ? h - footerH - guideTop - 8 * s : 200 * s),
                    Texts.T("点击圆点", "Tap dots"), Texts.ClickGuide, 0);
                PaintGuideColumn(g, new RectangleF(pad + colW + colGap, guideTop, colW, h - footerH - guideTop - 8 * s),
                    Texts.T("滑动回放", "Swipe replay"), Texts.SwipeGuide, 1);
            }

            // Footer
            float footerY = h - footerH + 8 * s;
            using (Pen line = new Pen(Color.FromArgb(20, 20, 24, 32), 1f * s))
                g.DrawLine(line, pad, footerY, w - pad, footerY);
            using (Font f = UiTheme.FontPx(11.8f * s))
                UiTheme.DrawText(g, Texts.T("手势只在本机内存处理 · 无联网、无遥测", "Gestures stay in local memory · no network, no telemetry"),
                    f, UiTheme.MutedInk, R(pad, footerY + 9 * s, w * 0.44f, 34 * s), StringAlignment.Near);
            string hot = Texts.T("Ctrl+Alt+T 紧急停止", "Ctrl+Alt+T Emergency");
            RectangleF hotPill = R(w - pad - 186 * s, footerY + 8 * s, 186 * s, 34 * s);
            Color hotColor = _host.HotkeyRegistered ? Color.FromArgb(239, 225, 228) : Color.FromArgb(240, 226, 196);
            UiTheme.FillRoundRect(g, hotPill, 17 * s, hotColor);
            UiTheme.DrawIcon(g, IconKind.Stop, R(hotPill.X + 12 * s, hotPill.Y + 8 * s, 18 * s, 18 * s),
                _host.HotkeyRegistered ? UiTheme.Danger : Color.FromArgb(138, 86, 0), 1.8f * s);
            using (Font f = UiTheme.FontPx(12.2f * s, FontStyle.Bold))
                UiTheme.DrawText(g, hot, f, _host.HotkeyRegistered ? UiTheme.Danger : Color.FromArgb(110, 68, 0),
                    R(hotPill.X + 34 * s, hotPill.Y, hotPill.Width - 40 * s, hotPill.Height), StringAlignment.Near);

            RectangleF testPill = R(hotPill.X - 10 * s - 136 * s, footerY + 8 * s, 136 * s, 34 * s);
            UiTheme.FillRoundRect(g, testPill, 17 * s, _hoverId == 13 ? Color.FromArgb(225, 230, 238) : Color.FromArgb(234, 236, 241));
            UiTheme.DrawIcon(g, IconKind.Monitor, R(testPill.X + 12 * s, testPill.Y + 7 * s, 20 * s, 20 * s), UiTheme.Ink, 1.7f * s);
            using (Font f = UiTheme.FontPx(12.3f * s, FontStyle.Bold))
                UiTheme.DrawText(g, Texts.T("安全测试窗口", "Test window"), f, UiTheme.Ink,
                    R(testPill.X + 36 * s, testPill.Y, testPill.Width - 40 * s, testPill.Height), StringAlignment.Near);
            _hits.Add(new HitRegion { Rect = testPill, Id = 13 });
        }

        private void PaintHeader(Graphics g, string title, bool showBack, bool showGear)
        {
            float s = _scale;
            float w = ClientSize.Width;
            float headerH = 56 * s;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(246, 246, 247))) g.FillRectangle(b, 0, 0, w, headerH);
            using (Pen p = new Pen(Color.FromArgb(18, 0, 0, 0), 1f * s)) g.DrawLine(p, 0, headerH - 0.5f, w, headerH - 0.5f);
            if (showBack)
            {
                RectangleF back = R(12 * s, 6 * s, 44 * s, 44 * s);
                if (_hoverId == 20) using (SolidBrush hb = new SolidBrush(Color.FromArgb(16, 0, 0, 0))) g.FillEllipse(hb, back);
                UiTheme.DrawIcon(g, IconKind.Back, RectangleF.Inflate(back, -9 * s, -9 * s), UiTheme.Ink, 2.2f * s);
                _hits.Add(new HitRegion { Rect = back, Id = 20 });
            }
            using (Font f = UiTheme.FontPx(18f * s, FontStyle.Bold))
                UiTheme.DrawCenteredText(g, title, f, UiTheme.Ink, R(0, 0, w, headerH));
            if (showGear)
            {
                RectangleF gear = R(w - 56 * s, 6 * s, 44 * s, 44 * s);
                if (_hoverId == 10) using (SolidBrush hb = new SolidBrush(Color.FromArgb(16, 0, 0, 0))) g.FillEllipse(hb, gear);
                UiTheme.DrawIcon(g, IconKind.Gear, RectangleF.Inflate(gear, -10 * s, -10 * s), UiTheme.Ink, 1.9f * s);
                _hits.Add(new HitRegion { Rect = gear, Id = 10 });
            }
        }

        private void PaintModeCard(Graphics g, RectangleF r, bool click, bool hover)
        {
            float s = _scale;
            using (GraphicsPath p = UiTheme.RoundRectPath(r, 26 * s))
            {
                // A faint resting shadow; hover lifts the border, not the content.
                RectangleF sh = RectangleF.Inflate(r, 4 * s, 4 * s);
                sh.Y += 8 * s;
                using (GraphicsPath sp = UiTheme.RoundRectPath(sh, 28 * s))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(12, 0, 0, 0))) g.FillPath(sb, sp);
                using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                    Color.FromArgb(214, 255, 255, 255), Color.FromArgb(178, 242, 244, 248), LinearGradientMode.Vertical))
                    g.FillPath(bg, p);
                using (Pen edge = new Pen(hover ? Color.FromArgb(120, 80, 92, 110) : Color.FromArgb(60, 0, 0, 0), (hover ? 1.6f : 1.0f) * s)) g.DrawPath(edge, p);
                RectangleF inner = RectangleF.Inflate(r, -1.5f * s, -1.5f * s);
                using (GraphicsPath ip = UiTheme.RoundRectPath(inner, 25 * s))
                using (Pen shine = new Pen(Color.FromArgb(180, 255, 255, 255), 1f * s)) g.DrawPath(shine, ip);
            }

            float artH = Math.Min(r.Height - 58 * s, 150 * s);
            RectangleF art = R(r.X + 12 * s, r.Y + 14 * s, r.Width - 24 * s, Math.Max(80 * s, artH - 8 * s));
            if (click) PaintClickArt(g, art); else PaintSwipeArt(g, art);

            using (Font ft = UiTheme.FontPx(18.5f * s, FontStyle.Bold))
                UiTheme.DrawText(g, click ? Texts.T("点击圆点", "Tap dots") : Texts.T("滑动回放", "Swipe replay"), ft, UiTheme.Ink,
                    R(r.X + 22 * s, r.Bottom - 50 * s, r.Width - 44 * s, 24 * s), StringAlignment.Near);
            using (Font fs = UiTheme.FontPx(12.2f * s))
                UiTheme.DrawText(g, click ? Texts.T("绑定控件后台点击 · 多点延时", "Bound controls · background clicks") : Texts.T("录制轨迹 · 移框后按区域回放", "Record a path · replay mapped to the box"), fs, UiTheme.MutedInk,
                    R(r.X + 22 * s, r.Bottom - 26 * s, r.Width - 44 * s, 20 * s), StringAlignment.Near);
        }

        private void PaintClickArt(Graphics g, RectangleF a)
        {
            float s = _scale;
            float d = 54 * s;
            PointF p0 = new PointF(a.X + a.Width * 0.27f, a.Y + a.Height * 0.36f);
            PointF p1 = new PointF(a.X + a.Width * 0.50f, a.Y + a.Height * 0.72f);
            PointF p2 = new PointF(a.X + a.Width * 0.73f, a.Y + a.Height * 0.36f);
            using (Pen halo = new Pen(Color.FromArgb(70, 10, 14, 22), 4f * s))
            using (Pen line = new Pen(Color.FromArgb(130, 92, 103, 122), 1.6f * s))
            {
                g.DrawLine(halo, p0, p1); g.DrawLine(line, p0, p1);
                g.DrawLine(halo, p1, p2); g.DrawLine(line, p1, p2);
            }
            DrawMiniDot(g, p0, d, s, true);
            DrawMiniDot(g, p1, d, s, false);
            DrawMiniDot(g, p2, d, s, false);
            RectangleF lab = R((p0.X + p1.X) / 2 - 15 * s, (p0.Y + p1.Y) / 2 - 11 * s, 30 * s, 22 * s);
            UiTheme.FillRoundRect(g, lab, 11 * s, Color.FromArgb(178, 34, 39, 50));
            using (Font f = UiTheme.FontPx(10.5f * s, FontStyle.Bold))
                UiTheme.DrawCenteredText(g, "1", f, Color.White, lab);
            RectangleF lab2 = R((p1.X + p2.X) / 2 - 15 * s, (p1.Y + p2.Y) / 2 - 11 * s, 30 * s, 22 * s);
            UiTheme.FillRoundRect(g, lab2, 11 * s, Color.FromArgb(178, 34, 39, 50));
            using (Font f = UiTheme.FontPx(10.5f * s, FontStyle.Bold))
                UiTheme.DrawCenteredText(g, "2", f, Color.White, lab2);
        }

        private static void DrawMiniDot(Graphics g, PointF c, float d, float s, bool main)
        {
            RectangleF r = new RectangleF(c.X - d / 2, c.Y - d / 2, d, d);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(20, 0, 0, 0))) g.FillEllipse(sh, RectangleF.Inflate(r, 2 * s, 3 * s));
            using (LinearGradientBrush glass = new LinearGradientBrush(r, Color.FromArgb(180, 255, 255, 255), Color.FromArgb(92, 245, 248, 252), 90f))
                g.FillEllipse(glass, r);
            using (Pen edge = new Pen(Color.FromArgb(180, 255, 255, 255), 1f * s)) g.DrawEllipse(edge, RectangleF.Inflate(r, -0.5f, -0.5f));
            float sp = 7 * s;
            using (SolidBrush sb = new SolidBrush(main ? Color.FromArgb(225, 75, 84) : Color.FromArgb(132, 141, 156)))
                g.FillEllipse(sb, c.X - sp / 2, c.Y - sp / 2, sp, sp);
        }

        private void PaintSwipeArt(Graphics g, RectangleF a)
        {
            float s = _scale;
            float bw = Math.Min(a.Width * 0.72f, 330 * s), bh = Math.Min(a.Height * 0.72f, 112 * s);
            RectangleF box = R(a.X + (a.Width - bw) / 2, a.Y + (a.Height - bh) / 2, bw, bh);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(24, 52, 199, 89))) g.FillPath(fill, UiTheme.RoundRectPath(box, 18 * s));
            using (Pen edge = new Pen(Color.FromArgb(190, 117, 210, 160), 2f * s)) g.DrawPath(edge, UiTheme.RoundRectPath(box, 18 * s));
            using (Pen inner = new Pen(Color.FromArgb(110, 255, 255, 255), 1f * s)) g.DrawPath(inner, UiTheme.RoundRectPath(RectangleF.Inflate(box, -3 * s, -3 * s), 15 * s));
            PointF[] pts =
            {
                new PointF(box.X + bw * 0.20f, box.Y + bh * 0.66f),
                new PointF(box.X + bw * 0.35f, box.Y + bh * 0.34f),
                new PointF(box.X + bw * 0.52f, box.Y + bh * 0.62f),
                new PointF(box.X + bw * 0.68f, box.Y + bh * 0.30f),
                new PointF(box.X + bw * 0.82f, box.Y + bh * 0.46f)
            };
            using (Pen halo = new Pen(Color.FromArgb(75, 10, 14, 22), 5f * s)) g.DrawCurve(halo, pts, 0.45f);
            using (Pen path = new Pen(Color.FromArgb(225, 250, 252, 255), 2.2f * s)) g.DrawCurve(path, pts, 0.45f);
            float r = 7 * s;
            PointF tip = pts[pts.Length - 1];
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) g.FillEllipse(fb, tip.X - r, tip.Y - r, r * 2, r * 2);
            using (Pen fp = new Pen(UiTheme.Accent, 2f * s)) g.DrawEllipse(fp, tip.X - r, tip.Y - r, r * 2, r * 2);
            // Small play disc in lower-right corner of the illustration box.
            float pr = 12 * s;
            PointF pc = new PointF(box.Right - 20 * s, box.Bottom - 20 * s);
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(210, 30, 35, 46))) g.FillEllipse(pb, pc.X - pr, pc.Y - pr, pr * 2, pr * 2);
            UiTheme.DrawIcon(g, IconKind.Play, R(pc.X - 7 * s, pc.Y - 7 * s, 14 * s, 14 * s), Color.White, 1.4f * s);
        }

        private void PaintGuideColumn(Graphics g, RectangleF area, string heading, string[] rows, int column)
        {
            float s = _scale;
            if (area.Height < 42 * s) return;
            using (Font fh = UiTheme.FontPx(13f * s, FontStyle.Bold))
                UiTheme.DrawText(g, heading, fh, UiTheme.MutedInk, R(area.X + 2 * s, area.Y, area.Width, 22 * s), StringAlignment.Near);
            float y = area.Y + 24 * s;
            using (Font f = UiTheme.FontPx(12.2f * s))
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    if (y + 18 * s > area.Bottom) break;
                    float bulletY = y + 7.5f * s;
                    using (SolidBrush bullet = new SolidBrush(column == 0 ? Color.FromArgb(52, 130, 210) : Color.FromArgb(52, 160, 108)))
                        g.FillEllipse(bullet, area.X + 4 * s, bulletY, 5 * s, 5 * s);
                    RectangleF textRect = R(area.X + 17 * s, y, area.Width - 19 * s, 200 * s);
                    SizeF measured = g.MeasureString(rows[i], f, (int)Math.Max(20, textRect.Width), StringFormat.GenericTypographic);
                    float rowH = Math.Max(19 * s, measured.Height + 4 * s);
                    using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                    {
                        sf.Trimming = StringTrimming.Word;
                        sf.FormatFlags = StringFormatFlags.LineLimit;
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(52, 52, 56))) g.DrawString(rows[i], f, tb, textRect, sf);
                    }
                    y += rowH + 4 * s;
                }
            }
        }

        private void PaintSettings(Graphics g)
        {
            float s = _scale;
            float w = ClientSize.Width, h = ClientSize.Height;
            float pad = 28 * s;
            PaintHeader(g, Texts.T("设置", "Settings"), true, false);
            float y = 66 * s;
            float contentW = Math.Min(w - pad * 2, 760 * s);
            float x = (w - contentW) / 2f;

            DrawSectionLabel(g, Texts.T("显示", "Display"), x, ref y, s);
            float groupY = y;
            float rowH = 52 * s;
            RectangleF toggleRow = R(x, y, contentW, rowH);
            DrawGroupBackground(g, R(x, y, contentW, rowH + 2), 16 * s);
            using (Font f = UiTheme.FontPx(15f * s))
                UiTheme.DrawText(g, Texts.T("操作说明", "Show instructions"), f, UiTheme.Ink, R(x + 16 * s, y, contentW - 90 * s, rowH), StringAlignment.Near);
            DrawSwitch(g, R(x + contentW - 60 * s, y + 12 * s, 46 * s, 28 * s), _settings.InstructionsVisible, s);
            _hits.Add(new HitRegion { Rect = toggleRow, Id = 21 });
            y += rowH + 16 * s;

            DrawSectionLabel(g, Texts.T("语言", "Language"), x, ref y, s);
            string[] langNames = { Texts.T("跟随系统", "Follow system"), "简体中文", "English" };
            int[] langIds = { 22, 23, 24 };
            LangMode[] modes = { LangMode.System, LangMode.Zh, LangMode.En };
            float langRow = 46 * s;
            DrawGroupBackground(g, R(x, y, contentW, langRow * 3 + 2), 16 * s);
            for (int i = 0; i < 3; i++)
            {
                RectangleF row = R(x, y + i * langRow, contentW, langRow);
                using (Font f = UiTheme.FontPx(15f * s))
                    UiTheme.DrawText(g, langNames[i], f, UiTheme.Ink, R(x + 16 * s, row.Y, contentW - 70 * s, langRow), StringAlignment.Near);
                if (_settings.Language == modes[i]) DrawCheck(g, new PointF(x + contentW - 30 * s, row.Y + langRow / 2f), s);
                if (i < 2)
                {
                    using (Pen sep = new Pen(Color.FromArgb(18, 0, 0, 0), 1f * s))
                        g.DrawLine(sep, x + 16 * s, row.Bottom, x + contentW - 16 * s, row.Bottom);
                }
                _hits.Add(new HitRegion { Rect = row, Id = langIds[i] });
            }
            y += langRow * 3 + 16 * s;

            DrawSectionLabel(g, Texts.T("本机运行状态", "Local status"), x, ref y, s);
            string hot = _host.HotkeyRegistered
                ? Texts.T("Ctrl+Alt+T · 已启用", "Ctrl+Alt+T · active")
                : Texts.T("Ctrl+Alt+T · 注册失败，请用红色按钮", "Ctrl+Alt+T · unavailable, use red button");
            string[][] statusRows =
            {
                new[] { Texts.T("版本", "Version"), Texts.Version },
                new[] { Texts.T("运行权限", "Privilege"), Texts.T("普通用户（不请求管理员）", "Standard user (asInvoker)") },
                new[] { Texts.T("全局紧急停止", "Emergency hotkey"), hot },
                new[] { Texts.T("显示范围", "Display scope"), Texts.T("主显示器 · x64", "Primary display · x64") }
            };
            float sr = 36 * s;
            DrawGroupBackground(g, R(x, y, contentW, sr * statusRows.Length + 2), 16 * s);
            for (int i = 0; i < statusRows.Length; i++)
            {
                float ry = y + i * sr;
                using (Font f = UiTheme.FontPx(13.2f * s))
                    UiTheme.DrawText(g, statusRows[i][0], f, UiTheme.MutedInk, R(x + 16 * s, ry, contentW * 0.35f, sr), StringAlignment.Near);
                using (Font f = UiTheme.FontPx(13.2f * s, FontStyle.Bold))
                    UiTheme.DrawText(g, statusRows[i][1], f, i == 2 && !_host.HotkeyRegistered ? Color.FromArgb(140, 82, 0) : UiTheme.Ink,
                        R(x + contentW * 0.36f, ry, contentW * 0.61f, sr), StringAlignment.Far);
                if (i < statusRows.Length - 1)
                    using (Pen sep = new Pen(Color.FromArgb(16, 0, 0, 0), 1f * s))
                        g.DrawLine(sep, x + 16 * s, ry + sr, x + contentW - 16 * s, ry + sr);
            }
            y += sr * statusRows.Length + 10 * s;
            using (Font f = UiTheme.FontPx(12f * s))
                UiTheme.DrawText(g, Texts.T("普通权限窗口可操作；管理员窗口、UAC 安全桌面和部分全屏游戏无法接收模拟输入。", "Standard-permission windows work; elevated windows, UAC secure desktop and some full-screen games cannot receive simulated input."),
                    f, UiTheme.MutedInk, R(x + 4 * s, y, contentW - 8 * s, 40 * s), StringAlignment.Near);
            y += 42 * s + 14 * s;

            DrawSectionLabel(g, Texts.T("隐私与本地存储", "Privacy and local storage"), x, ref y, s);
            string[] notes = Texts.StorePrivacySummary;
            float noteH = 22 * s;
            DrawGroupBackground(g, R(x, y, contentW, notes.Length * noteH + 20 * s), 16 * s);
            using (Font f = UiTheme.FontPx(12.6f * s))
            {
                for (int i = 0; i < notes.Length; i++)
                {
                    using (SolidBrush dot = new SolidBrush(UiTheme.MutedInk)) g.FillEllipse(dot, x + 18 * s, y + 17 * s + i * noteH, 4 * s, 4 * s);
                    UiTheme.DrawText(g, notes[i], f, Color.FromArgb(72, 72, 78), R(x + 30 * s, y + 9 * s + i * noteH, contentW - 44 * s, noteH + 6 * s), StringAlignment.Near);
                }
            }
            y += notes.Length * noteH + 28 * s;

            RectangleF testRow = R(x, y, contentW, 52 * s);
            DrawGroupBackground(g, testRow, 16 * s);
            if (_hoverId == 25) UiTheme.DrawRoundRect(g, testRow, 16 * s, Color.FromArgb(80, 53, 105, 165), 1.4f * s);
            UiTheme.DrawIcon(g, IconKind.Monitor, R(x + 18 * s, y + 12 * s, 28 * s, 28 * s), UiTheme.Ink, 1.8f * s);
            using (Font f = UiTheme.FontPx(15f * s, FontStyle.Bold))
                UiTheme.DrawText(g, Texts.T("打开安全测试窗口", "Open safe test window"), f, UiTheme.Ink, R(x + 58 * s, y, contentW - 80 * s, 52 * s), StringAlignment.Near);
            _hits.Add(new HitRegion { Rect = testRow, Id = 25 });
            if (y + 60 * s > h - 10 * s)
            {
                // Long English text may exceed a short window; the form remains resizable.
                AutoScrollMinSize = new Size(0, (int)(y + 80 * s));
            }
        }

        private void DrawSectionLabel(Graphics g, string text, float x, ref float y, float s)
        {
            using (Font f = UiTheme.FontPx(12.4f * s, FontStyle.Bold))
                UiTheme.DrawText(g, text, f, UiTheme.MutedInk, R(x + 4 * s, y, 500 * s, 20 * s), StringAlignment.Near);
            y += 24 * s;
        }

        private void DrawGroupBackground(Graphics g, RectangleF r, float radius)
        {
            UiTheme.FillRoundRect(g, r, radius, Color.White);
            UiTheme.DrawRoundRect(g, RectangleF.Inflate(r, -0.5f, -0.5f), radius, Color.FromArgb(16, 0, 0, 0), 1f * _scale);
        }

        private void DrawSwitch(Graphics g, RectangleF r, bool on, float s)
        {
            Color bg = on ? UiTheme.Accent : Color.FromArgb(210, 213, 219);
            UiTheme.FillRoundRect(g, r, r.Height / 2f, bg);
            float knob = r.Height - 4 * s;
            float x = on ? r.Right - knob - 2 * s : r.X + 2 * s;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(35, 0, 0, 0))) g.FillEllipse(sh, x, r.Y + 3 * s, knob, knob);
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, x, r.Y + 2 * s, knob, knob);
        }

        private void DrawCheck(Graphics g, PointF c, float s)
        {
            using (Pen pen = new Pen(Color.FromArgb(38, 126, 80), 2.3f * s))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLines(pen, new[] { new PointF(c.X - 7 * s, c.Y), new PointF(c.X - 2 * s, c.Y + 5 * s), new PointF(c.X + 8 * s, c.Y - 6 * s) });
            }
        }
    }
}
