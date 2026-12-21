using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TapChain.Core;

namespace TapChain.App
{
    internal enum SwipePhase
    {
        Idle,
        Recording,
        Ready,
        Playing
    }

    internal enum SwipeHandleKind
    {
        NW,
        N,
        NE,
        E,
        SE,
        S,
        SW,
        W
    }

    internal sealed class SwipeVisualForm : LayeredWindow
    {
        private Rectangle _box;
        private int _pad;
        private SwipePhase _phase = SwipePhase.Idle;
        private SwipeGesture _gesture;
        private SwipeGesture _live;
        private double _progressMs;
        private bool _showProgress;
        private bool _hintVisible = true;
        private bool _moveArmed;
        private bool _stoppedHard;

        public SwipeVisualForm()
        {
            NoActivate = true;
            ClickThrough = true;
        }

        public void Configure(Rectangle box, int pad, SwipePhase phase, SwipeGesture gesture, SwipeGesture live,
            double progressMs, bool showProgress, bool hintVisible, bool moveArmed, bool stoppedHard)
        {
            _box = box;
            _pad = pad;
            _phase = phase;
            _gesture = gesture;
            _live = live;
            _progressMs = progressMs;
            _showProgress = showProgress;
            _hintVisible = hintVisible;
            _moveArmed = moveArmed;
            _stoppedHard = stoppedHard;
            int w = box.Width + pad * 2;
            int h = box.Height + pad * 2;
            if (Width != w || Height != h || Left != box.X - pad || Top != box.Y - pad)
            {
                MoveLayer(box.X - pad, box.Y - pad, w, h);
            }
            Repaint();
        }

        public void Repaint()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                RectangleF box = new RectangleF(_pad, _pad, _box.Width, _box.Height);
                float radius = 22 * s;
                // Soft glass shadow, confined to the padding area.
                for (int i = 8; i >= 1; i--)
                {
                    RectangleF sr = RectangleF.Inflate(box, i * 1.8f * s, i * 1.8f * s);
                    sr.Y += 4 * s;
                    UiTheme.FillRoundRect(g, sr, radius + i * 1.5f * s, Color.FromArgb(9, 4, 10, 22));
                }

                Color fill = _phase == SwipePhase.Playing
                    ? Color.FromArgb(20, 44, 180, 104)
                    : _phase == SwipePhase.Recording
                        ? Color.FromArgb(22, 44, 180, 104)
                        : _phase == SwipePhase.Ready ? Color.FromArgb(26, 236, 242, 255) : Color.FromArgb(15, 236, 242, 255);
                UiTheme.FillRoundRect(g, box, radius, fill);

                Color edge = _phase == SwipePhase.Playing || _phase == SwipePhase.Recording
                    ? Color.FromArgb(235, 82, 224, 138)
                    : _phase == SwipePhase.Ready ? Color.FromArgb(210, 235, 242, 255) : Color.FromArgb(165, 228, 236, 250);
                if (_phase == SwipePhase.Playing)
                {
                    using (Pen glow = new Pen(Color.FromArgb(55, 60, 220, 130), 6 * s))
                    using (GraphicsPath gp = UiTheme.RoundRectPath(RectangleF.Inflate(box, 0.5f, 0.5f), radius))
                        g.DrawPath(glow, gp);
                }
                using (Pen rim = new Pen(edge, 2.4f * s))
                using (GraphicsPath rp = UiTheme.RoundRectPath(box, radius)) g.DrawPath(rim, rp);
                RectangleF inner = RectangleF.Inflate(box, -3.2f * s, -3.2f * s);
                using (Pen innerPen = new Pen(Color.FromArgb(85, 255, 255, 255), 1f * s))
                using (GraphicsPath ip = UiTheme.RoundRectPath(inner, Math.Max(2, radius - 3 * s))) g.DrawPath(innerPen, ip);
                // Top glass highlight.
                using (Pen hi = new Pen(Color.FromArgb(135, 255, 255, 255), 1.3f * s))
                    g.DrawArc(hi, RectangleF.Inflate(box, -1.5f * s, -1.5f * s), 198f, 58f);

                if (_phase == SwipePhase.Recording)
                {
                    using (Font f = UiTheme.FontPx(13.5f * s, FontStyle.Bold))
                        UiTheme.DrawCenteredText(g, Texts.T("录制中 · 松开结束", "Recording · release to finish"), f, Color.White,
                            new RectangleF(_pad, _pad + 12 * s, _box.Width, 26 * s), true);
                }
                else if (_phase == SwipePhase.Idle && _hintVisible)
                {
                    using (Font f = UiTheme.FontPx(15.5f * s, FontStyle.Bold))
                    {
                        string l1 = Texts.T("点右下角开始，再在框内拖动一次", "Press Start at lower right, then drag once in the box");
                        string l2 = Texts.T("抬手结束录制", "Release to finish recording");
                        UiTheme.DrawCenteredText(g, l1, f, Color.FromArgb(242, 250, 252, 255), new RectangleF(_pad + 20 * s, _pad + _box.Height * 0.42f - 18 * s, _box.Width - 40 * s, 30 * s), true);
                        UiTheme.DrawCenteredText(g, l2, f, Color.FromArgb(205, 250, 252, 255), new RectangleF(_pad, _pad + _box.Height * 0.42f + 14 * s, _box.Width, 28 * s), true);
                    }
                }

                if (_phase == SwipePhase.Recording && _live != null)
                {
                    DrawGesture(g, _live, box, Color.FromArgb(238, 248, 252, 255), 2.4f * s, s);
                }
                if ((_phase == SwipePhase.Ready || _phase == SwipePhase.Playing) && _gesture != null)
                {
                    DrawGesture(g, _gesture, box, _phase == SwipePhase.Playing ? Color.FromArgb(195, 255, 255, 255) : Color.FromArgb(220, 250, 252, 255), 2.5f * s, s);
                    if (_phase == SwipePhase.Playing && _showProgress)
                    {
                        DrawPartial(g, _gesture, box, _progressMs, s);
                    }
                }
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private void DrawGesture(Graphics g, SwipeGesture gesture, RectangleF localBox, Color color, float width, float s)
        {
            if (gesture == null || gesture.Samples.Count < 2) return;
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < gesture.Samples.Count; i++)
            {
                SwipeSample sample = gesture.Samples[i];
                pts.Add(new PointF(localBox.X + sample.NX * localBox.Width, localBox.Y + sample.NY * localBox.Height));
            }
            DrawPolyline(g, pts, color, width, s);
        }

        private void DrawPartial(Graphics g, SwipeGesture gesture, RectangleF localBox, double progressMs, float s)
        {
            if (gesture == null || gesture.Samples.Count < 2) return;
            progressMs = Math.Max(0, Math.Min(gesture.DurationMs, progressMs));
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < gesture.Samples.Count; i++)
            {
                SwipeSample sample = gesture.Samples[i];
                if (sample.TimeMs <= progressMs)
                    pts.Add(new PointF(localBox.X + sample.NX * localBox.Width, localBox.Y + sample.NY * localBox.Height));
                else break;
            }
            FloatPoint tip = gesture.SampleAt(new SwipeBox(localBox.X, localBox.Y, localBox.Width, localBox.Height), progressMs);
            PointF tipLocal = new PointF(localBox.X + (tip.X - localBox.X), localBox.Y + (tip.Y - localBox.Y));
            if (pts.Count == 0 || Math.Abs(pts[pts.Count - 1].X - tipLocal.X) > 0.5f || Math.Abs(pts[pts.Count - 1].Y - tipLocal.Y) > 0.5f)
                pts.Add(tipLocal);
            if (pts.Count >= 2) DrawPolyline(g, pts, Color.FromArgb(255, 126, 246, 160), 3.0f * s, s);
            float r = 7.5f * s;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0))) g.FillEllipse(sh, tipLocal.X - r, tipLocal.Y - r + 2 * s, r * 2, r * 2);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(250, 255, 255, 255))) g.FillEllipse(fill, tipLocal.X - r, tipLocal.Y - r, r * 2, r * 2);
            using (Pen p = new Pen(Color.FromArgb(255, 52, 199, 89), 2f * s)) g.DrawEllipse(p, tipLocal.X - r, tipLocal.Y - r, r * 2, r * 2);
        }

        private static void DrawPolyline(Graphics g, List<PointF> pts, Color color, float width, float s)
        {
            if (pts.Count < 2) return;
            using (Pen halo = new Pen(Color.FromArgb(95, 4, 8, 18), width + 3.4f * s))
            using (Pen line = new Pen(color, width))
            {
                halo.StartCap = halo.EndCap = LineCap.Round;
                halo.LineJoin = line.LineJoin = LineJoin.Round;
                line.StartCap = line.EndCap = LineCap.Round;
                g.DrawLines(halo, pts.ToArray());
                g.DrawLines(line, pts.ToArray());
            }
        }
    }

    internal sealed class SwipeHandleForm : LayeredWindow
    {
        public SwipeHandleKind Kind { get; private set; }
        public Action<SwipeHandleForm, Point> Pressed;
        public Action<SwipeHandleForm, Point> Dragged;
        public Action<SwipeHandleForm, Point> Released;
        public Action<SwipeHandleForm, Point> LongPressed;

        private readonly System.Windows.Forms.Timer _longTimer;
        private bool _down;
        private int _mode; // 0 pending, 1 drag, 2 long
        private Point _downScreen;
        private bool _hover;

        public SwipeHandleForm(SwipeHandleKind kind)
        {
            Kind = kind;
            NoActivate = true;
            ClickThrough = true;
            _longTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _longTimer.Tick += OnLongTick;
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; Repaint(); };
            Cursor = CursorFor(kind);
        }

        private static Cursor CursorFor(SwipeHandleKind kind)
        {
            if (kind == SwipeHandleKind.NW || kind == SwipeHandleKind.SE) return Cursors.SizeNWSE;
            if (kind == SwipeHandleKind.NE || kind == SwipeHandleKind.SW) return Cursors.SizeNESW;
            if (kind == SwipeHandleKind.N || kind == SwipeHandleKind.S) return Cursors.SizeNS;
            return Cursors.SizeWE;
        }

        public void Place(Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            bool sizeChanged = Width != r.Width || Height != r.Height;
            MoveLayer(r.X, r.Y, r.Width, r.Height);
            if (sizeChanged || Region == null) SetRoundedRegion(6 * PrimaryScale());
            Repaint();
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                int alpha = _down && _mode == 1 ? 58 : _hover ? 26 : 5;
                Color tint = _down && _mode == 1 ? Color.FromArgb(alpha, 124, 214, 255) : Color.FromArgb(alpha, 255, 255, 255);
                UiTheme.FillRoundRect(g, new RectangleF(0, 0, Width, Height), 6 * s, tint);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || ClickThrough) return;
            _down = true;
            _mode = 0;
            _downScreen = PointToScreen(e.Location);
            Capture = true;
            _longTimer.Stop();
            _longTimer.Start();
            if (Pressed != null) Pressed(this, _downScreen);
            Repaint();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_down || _mode == 2) return;
            Point now = PointToScreen(e.Location);
            int dx = now.X - _downScreen.X, dy = now.Y - _downScreen.Y;
            if (_mode == 0 && Math.Sqrt(dx * dx + dy * dy) > 8 * PrimaryScale())
            {
                _longTimer.Stop();
                _mode = 1;
            }
            if (_mode == 1)
            {
                if (Dragged != null) Dragged(this, now);
                Repaint();
            }
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            _longTimer.Stop();
            bool wasDown = _down;
            _down = false;
            _mode = 0;
            Capture = false;
            Repaint();
            if (wasDown && Released != null) Released(this, PointToScreen(e.Location));
        }

        private void OnLongTick(object sender, EventArgs e)
        {
            _longTimer.Stop();
            if (!_down || _mode != 0) return;
            _mode = 2;
            if (LongPressed != null) LongPressed(this, _downScreen);
            Repaint();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _longTimer.Stop();
                _longTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal enum SwipeInteriorMode
    {
        None,
        Move,
        Recording
    }

    internal sealed class SwipeInteriorForm : LayeredWindow
    {
        private SwipeInteriorMode _mode = SwipeInteriorMode.None;
        private bool _down;
        public Action<Point> MovePressed;
        public Action<Point> MoveDragged;
        public Action<Point> MoveReleased;
        public Action<Point> RecordPressed;
        public Action<Point> RecordDragged;
        public Action<Point> RecordReleased;

        public SwipeInteriorForm()
        {
            NoActivate = true;
            ClickThrough = true;
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
        }

        public void Place(Rectangle box, SwipeInteriorMode mode)
        {
            MoveLayer(box.X, box.Y, box.Width, box.Height);
            SetRoundedRegion(18 * PrimaryScale());
            SetMode(mode);
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void SetMode(SwipeInteriorMode mode)
        {
            if (_mode == mode && ClickThrough == (mode == SwipeInteriorMode.None)) return;
            _mode = mode;
            _down = false;
            Capture = false;
            ClickThrough = mode == SwipeInteriorMode.None;
            Cursor = mode == SwipeInteriorMode.Recording ? Cursors.Cross : mode == SwipeInteriorMode.Move ? Cursors.SizeAll : Cursors.Default;
            Repaint();
        }

        public void ReleaseCaptureSafe()
        {
            _down = false;
            Capture = false;
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            Graphics g = BeginPaint();
            try
            {
                Color c = _mode == SwipeInteriorMode.Recording ? Color.FromArgb(14, 52, 199, 89)
                    : _mode == SwipeInteriorMode.Move ? Color.FromArgb(5, 255, 255, 255)
                    : Color.FromArgb(3, 255, 255, 255);
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, 0, 0, Width, Height);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _mode == SwipeInteriorMode.None || ClickThrough) return;
            _down = true;
            Capture = true;
            Point sp = PointToScreen(e.Location);
            if (_mode == SwipeInteriorMode.Recording) { if (RecordPressed != null) RecordPressed(sp); }
            else { if (MovePressed != null) MovePressed(sp); }
            Repaint();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_down) return;
            Point sp = PointToScreen(e.Location);
            if (_mode == SwipeInteriorMode.Recording) { if (RecordDragged != null) RecordDragged(sp); }
            else if (_mode == SwipeInteriorMode.Move) { if (MoveDragged != null) MoveDragged(sp); }
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            if (!_down) return;
            _down = false;
            Capture = false;
            Point sp = PointToScreen(e.Location);
            if (_mode == SwipeInteriorMode.Recording) { if (RecordReleased != null) RecordReleased(sp); }
            else if (_mode == SwipeInteriorMode.Move) { if (MoveReleased != null) MoveReleased(sp); }
            Repaint();
        }
    }

    internal sealed class CircleButtonForm : LayeredWindow
    {
        private IconKind _icon;
        private int _diameter;
        private bool _hover;
        private bool _pressed;
        public Action Clicked;
        public Action<Point> ClickedAt;
        public bool EnabledVisual = true;

        public CircleButtonForm(IconKind icon, float diameterLogical)
        {
            _icon = icon;
            NoActivate = true;
            _diameter = (int)Math.Round(diameterLogical * PrimaryScale());
            MoveLayer(0, 0, _diameter, _diameter);
            SetEllipseRegion();
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; _pressed = false; Repaint(); };
            MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left && !ClickThrough) { _pressed = true; Capture = true; Repaint(); } };
            MouseUp += (sender, e) =>
            {
                bool was = _pressed && !ClickThrough;
                _pressed = false;
                Capture = false;
                Repaint();
                if (was && new Rectangle(0, 0, Width, Height).Contains(e.Location))
                {
                    if (Clicked != null) Clicked();
                    if (ClickedAt != null) ClickedAt(PointToScreen(e.Location));
                }
            };
            Cursor = Cursors.Hand;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public int Diameter { get { return _diameter; } }
        public new IconKind Icon { get { return _icon; } set { _icon = value; Repaint(); } }

        public void PlaceCenter(int cx, int cy)
        {
            MoveLayer(cx - _diameter / 2, cy - _diameter / 2, _diameter, _diameter);
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                RectangleF r = new RectangleF(0, 0, Width, Height);
                int alpha = _pressed ? 235 : _hover ? 225 : 205;
                UiTheme.FillRoundRectGradient(g, r, Width / 2f,
                    Color.FromArgb(alpha, 58, 62, 74), Color.FromArgb(alpha, 26, 29, 38));
                UiTheme.DrawRoundRect(g, RectangleF.Inflate(r, -1f, -1f), Width / 2f,
                    _hover ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(75, 255, 255, 255), 1.2f * s);
                Color ic = EnabledVisual ? Color.White : Color.FromArgb(110, 255, 255, 255);
                float inset = Width * 0.25f;
                UiTheme.DrawIcon(g, _icon, RectangleF.Inflate(r, -inset, -inset), ic, 2.2f * s);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }

    internal sealed class SwipeParamChipForm : LayeredWindow
    {
        private IconKind _icon;
        private string _text = "";
        private bool _hover;
        private bool _pressed;
        public Action<Point> ClickedAt;

        public SwipeParamChipForm(IconKind icon, float widthLogical, float heightLogical)
        {
            _icon = icon;
            NoActivate = true;
            float s = PrimaryScale();
            MoveLayer(0, 0, (int)Math.Round(widthLogical * s), (int)Math.Round(heightLogical * s));
            SetRoundedRegion((int)(heightLogical / 2f * s));
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; _pressed = false; Repaint(); };
            MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left && !ClickThrough) { _pressed = true; Capture = true; Repaint(); } };
            MouseUp += (sender, e) =>
            {
                bool was = _pressed && !ClickThrough;
                _pressed = false;
                Capture = false;
                Repaint();
                if (was && new Rectangle(0, 0, Width, Height).Contains(e.Location) && ClickedAt != null) ClickedAt(PointToScreen(e.Location));
            };
            Cursor = Cursors.Hand;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void SetText(string text) { _text = text ?? ""; Repaint(); }

        public void Place(int x, int y)
        {
            MoveLayer(x, y, Width, Height);
            Repaint();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                UiTheme.DrawDarkGlass(g, new RectangleF(0, 0, Width, Height), Height / 2f, _pressed ? 240 : _hover ? 230 : 208);
                float iconSize = Height * 0.58f;
                UiTheme.DrawIcon(g, _icon, new RectangleF(Height * 0.22f, (Height - iconSize) / 2f, iconSize, iconSize), Color.White, 2f * s);
                using (Font f = UiTheme.FontPx(13.5f * s, FontStyle.Bold))
                    UiTheme.DrawCenteredText(g, _text, f, Color.White, new RectangleF(Height * 0.80f, 0, Width - Height * 0.92f, Height));
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }

    internal sealed class SwipeMenuForm : LayeredWindow
    {
        private int _hover = -1;
        private int _pressed = -1;
        private bool _suppressDeactivate;
        public Action CancelRequested;
        public Action PauseRequested;
        public Action MoveRequested;
        public Action DismissRequested;
        private int _w, _h;

        public SwipeMenuForm()
        {
            NoActivate = false;
            float s = PrimaryScale();
            _w = (int)Math.Round(196 * s);
            _h = (int)Math.Round(66 * s);
            MoveLayer(0, 0, _w, _h);
            SetRoundedRegion(22 * s);
            KeyPreview = true;
            Deactivate += (sender, e) =>
            {
                if (_suppressDeactivate) return;
                _suppressDeactivate = true;
                if (DismissRequested != null) DismissRequested();
            };
            KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    if (DismissRequested != null) DismissRequested();
                }
            };
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void ShowAt(Point screenPoint, Rectangle work)
        {
            int x = screenPoint.X - _w / 2;
            int y = screenPoint.Y - _h - (int)(22 * PrimaryScale());
            if (y < work.Top + 8) y = screenPoint.Y + (int)(22 * PrimaryScale());
            x = Math.Max(work.Left + 8, Math.Min(work.Right - _w - 8, x));
            y = Math.Max(work.Top + 8, Math.Min(work.Bottom - _h - 8, y));
            _suppressDeactivate = false;
            MoveLayer(x, y, _w, _h);
            ShowLayer();
            Native.ForceForeground(Handle);
            Activate();
            Repaint();
        }

        public void CloseFromSession()
        {
            _suppressDeactivate = true;
            HideLayer();
        }

        private int Hit(Point p)
        {
            float s = UiTheme.S(this);
            for (int i = 0; i < 3; i++)
            {
                float cx = (38 + i * 60) * s;
                float cy = 33 * s;
                float r = 24 * s;
                if ((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy) <= r * r) return i;
            }
            return -1;
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _pressed = Hit(e.Location);
            Capture = _pressed >= 0;
            Repaint();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Repaint();
            }
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            int pressed = _pressed;
            _pressed = -1;
            Capture = false;
            Repaint();
            if (pressed < 0 || pressed != Hit(e.Location)) return;
            if (pressed == 0 && CancelRequested != null) CancelRequested();
            else if (pressed == 1 && PauseRequested != null) PauseRequested();
            else if (pressed == 2 && MoveRequested != null) MoveRequested();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                UiTheme.DrawDarkGlass(g, new RectangleF(0, 0, Width, Height), 22 * s, 232);
                IconKind[] icons = { IconKind.Undo, IconKind.Pause, IconKind.Move };
                for (int i = 0; i < 3; i++)
                {
                    float cx = (38 + i * 60) * s, cy = 33 * s, r = 24 * s;
                    RectangleF rr = new RectangleF(cx - r, cy - r, r * 2, r * 2);
                    int alpha = _pressed == i ? 112 : _hover == i ? 92 : 52;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255))) g.FillEllipse(b, rr);
                    if (_hover == i) using (Pen hp = new Pen(Color.FromArgb(90, 255, 255, 255), 1f * s)) g.DrawEllipse(hp, rr);
                    UiTheme.DrawIcon(g, icons[i], RectangleF.Inflate(rr, -r * 0.26f, -r * 0.26f), Color.White, 2.1f * s);
                }
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }
}
