using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TapChain.Core;

namespace TapChain.App
{
    internal sealed class ClickItem
    {
        public string Id;
        public ClickPoint Point;
        public DotWindow Window;
        public DelayLabelWindow Label;
    }

    internal sealed class ClickCanvasForm : LayeredWindow
    {
        private IList<ClickPoint> _points;

        public ClickCanvasForm()
        {
            NoActivate = true;
            ClickThrough = true;
        }

        public void Prepare(Rectangle bounds)
        {
            MoveLayer(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            ShowLayer();
        }

        public void SetPoints(IList<ClickPoint> points)
        {
            _points = points;
            Repaint();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            Rectangle b = Screen.PrimaryScreen.Bounds;
            Graphics g = BeginPaint();
            try
            {
                g.TranslateTransform(-b.X, -b.Y);
                if (_points != null && _points.Count > 1)
                {
                    for (int i = 1; i < _points.Count; i++)
                    {
                        ClickPoint a = _points[i - 1], c = _points[i];
                        using (Pen halo = new Pen(Color.FromArgb(80, 10, 14, 22), 4.2f))
                        using (Pen line = new Pen(Color.FromArgb(185, 235, 238, 246), 1.8f))
                        {
                            g.DrawLine(halo, a.X, a.Y, c.X, c.Y);
                            g.DrawLine(line, a.X, a.Y, c.X, c.Y);
                        }
                    }
                }
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }

    internal sealed class DotWindow : LayeredWindow
    {
        private readonly Timer _longTimer;
        private int _mode; // 0 idle, 1 pending, 2 drag, 3 long
        private Point _downScreen;
        private int _origX, _origY;
        private bool _hover;
        public ClickItem Item { get; private set; }
        public Action<DotWindow> TapRequested;
        public Action<DotWindow> LongPressRequested;
        public Action<DotWindow> DragStarted;
        public Action<DotWindow, int, int> DragMovedAbsolute;
        public Action<DotWindow> DragEnded;
        public DotColor Color = DotColor.Red;
        public int Diameter { get; private set; }

        public DotWindow(ClickItem item)
        {
            Item = item;
            NoActivate = true;
            float s = PrimaryScale();
            Diameter = (int)Math.Round(56 * s);
            MoveLayer(0, 0, Diameter, Diameter);
            SetEllipseRegion();
            _longTimer = new Timer { Interval = 500 };
            _longTimer.Tick += OnLongTick;
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; Repaint(); };
            Cursor = Cursors.Hand;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void SetCenter(int x, int y)
        {
            MoveLayer(x - Diameter / 2, y - Diameter / 2, Diameter, Diameter);
        }

        public void SetColor(DotColor color)
        {
            if (Color == color) return;
            Color = color;
            Repaint();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            Graphics g = BeginPaint();
            try
            {
                UiTheme.DrawDot(g, Diameter, Color, _mode == 2, _hover && !ClickThrough);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || ClickThrough) return;
            _mode = 1;
            _downScreen = PointToScreen(e.Location);
            _origX = Item.Point.X;
            _origY = Item.Point.Y;
            Capture = true;
            _longTimer.Stop();
            _longTimer.Start();
            Repaint();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (_mode != 1 && _mode != 2) return;
            Point now = PointToScreen(e.Location);
            int dx = now.X - _downScreen.X;
            int dy = now.Y - _downScreen.Y;
            float s = PrimaryScale();
            if (_mode == 1 && Math.Sqrt(dx * dx + dy * dy) > 8 * s)
            {
                _longTimer.Stop();
                _mode = 2;
                if (DragStarted != null) DragStarted(this);
            }
            if (_mode == 2)
            {
                if (DragMovedAbsolute != null) DragMovedAbsolute(this, _origX + dx, _origY + dy);
                Repaint();
            }
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            _longTimer.Stop();
            Capture = false;
            int was = _mode;
            _mode = 0;
            if (was == 2) { if (DragEnded != null) DragEnded(this); }
            else if (was == 1) { if (TapRequested != null) TapRequested(this); }
            Repaint();
        }

        private void OnLongTick(object sender, EventArgs e)
        {
            _longTimer.Stop();
            if (_mode != 1) return;
            _mode = 3;
            if (LongPressRequested != null) LongPressRequested(this);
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

    internal sealed class DelayLabelWindow : LayeredWindow
    {
        public int Index { get; private set; }
        public double Value;
        public Action<DelayLabelWindow> EditRequested;
        private bool _hover;
        private bool _pressed;
        private int _w, _h;

        public DelayLabelWindow(int index, double value)
        {
            Index = index;
            Value = value;
            NoActivate = true;
            float s = PrimaryScale();
            _w = (int)Math.Round(54 * s);
            _h = (int)Math.Round(30 * s);
            MoveLayer(0, 0, _w, _h);
            SetRoundedRegion(15 * s);
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; _pressed = false; Repaint(); };
            MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left && !ClickThrough) { _pressed = true; Capture = true; Repaint(); } };
            MouseUp += (sender, e) =>
            {
                bool fire = _pressed && !ClickThrough;
                _pressed = false;
                Capture = false;
                Repaint();
                if (fire && EditRequested != null) EditRequested(this);
            };
            Cursor = Cursors.Hand;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void SetValue(double value) { Value = value; Repaint(); }

        public void PlaceAt(int centerX, int centerY)
        {
            MoveLayer(centerX - _w / 2, centerY - _h / 2, _w, _h);
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                UiTheme.FillRoundRect(g, new RectangleF(0, 0, _w, _h), _h / 2f,
                    _pressed ? Color.FromArgb(235, 34, 38, 49) : _hover ? Color.FromArgb(230, 26, 31, 42) : Color.FromArgb(214, 18, 22, 32));
                UiTheme.DrawRoundRect(g, new RectangleF(0.75f, 0.75f, _w - 1.5f, _h - 1.5f), _h / 2f,
                    _hover ? Color.FromArgb(105, 255, 255, 255) : Color.FromArgb(55, 255, 255, 255), 1f);
                using (Font f = UiTheme.FontPx(13.5f * s, FontStyle.Bold))
                    UiTheme.DrawCenteredText(g, Validation.FormatSeconds(Value), f, Color.White, new RectangleF(0, 0, _w, _h));
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }

    internal sealed class DeleteXForm : LayeredWindow
    {
        public Action DeleteRequested;
        private bool _hover;
        private int _size;

        public DeleteXForm()
        {
            NoActivate = true;
            float s = PrimaryScale();
            _size = (int)Math.Round(40 * s);
            MoveLayer(0, 0, _size, _size);
            SetEllipseRegion();
            MouseEnter += (sender, e) => { _hover = true; Repaint(); };
            MouseLeave += (sender, e) => { _hover = false; Repaint(); };
            MouseDown += (sender, e) => { if (e.Button == MouseButtons.Left && !ClickThrough) { Capture = true; } };
            MouseUp += (sender, e) =>
            {
                Capture = false;
                if (!ClickThrough && new Rectangle(0, 0, Width, Height).Contains(e.Location) && DeleteRequested != null) DeleteRequested();
            };
            Cursor = Cursors.Hand;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void PlaceOnDot(int dotX, int dotY, int dotDiameter)
        {
            int x = dotX + dotDiameter / 2 - _size / 2;
            int y = dotY - dotDiameter / 2 - _size / 2;
            MoveLayer(x, y, _size, _size);
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            Graphics g = BeginPaint();
            try
            {
                float d = 24 * s;
                RectangleF r = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
                using (SolidBrush b = new SolidBrush(_hover ? Color.White : Color.FromArgb(242, 245, 248))) g.FillEllipse(b, r);
                UiTheme.DrawIcon(g, IconKind.Close, RectangleF.Inflate(r, -d * 0.22f, -d * 0.22f), Color.FromArgb(30, 32, 38), 1.6f * s);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }
    }

    internal sealed class ClickPanelForm : LayeredWindow
    {
        private double _interval = 1.0;
        private bool _infinite = true;
        private int _count = 10;
        private bool _extendEnabled = true;
        private int _hover;
        private int _pressed;
        private int _panelW, _panelH;

        public Action StartRequested;
        public Action PauseRequested;
        public Action CloseRequested;
        public Action ExtendRequested;
        public Action DismissRequested;
        public Action<Point> EditIntervalRequested;
        public Action<Point> EditCountRequested;
        public Action SetInfiniteRequested;

        public ClickPanelForm()
        {
            // Never activate on click: opening and using the panel must not take
            // foreground/focus away from the user's window B.
            NoActivate = true;
            float s = PrimaryScale();
            _panelW = (int)Math.Round(260 * s);
            _panelH = (int)Math.Round(252 * s);
            MoveLayer(0, 0, _panelW, _panelH);
            SetRoundedRegion(26 * s);
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        public void SetState(double interval, bool infinite, int count, bool extendEnabled)
        {
            _interval = interval;
            _infinite = infinite;
            _count = count;
            _extendEnabled = extendEnabled;
            Repaint();
        }

        public void ShowAt(Point anchor, Rectangle workingArea)
        {
            float s = PrimaryScale();
            int x = anchor.X + (int)Math.Round(38 * s);
            if (x + _panelW > workingArea.Right - 8) x = anchor.X - (int)Math.Round(38 * s) - _panelW;
            int y = anchor.Y - _panelH / 2;
            x = Math.Max(workingArea.Left + 8, Math.Min(workingArea.Right - _panelW - 8, x));
            y = Math.Max(workingArea.Top + 8, Math.Min(workingArea.Bottom - _panelH - 8, y));
            MoveLayer(x, y, _panelW, _panelH);
            ShowLayer();
            Repaint();
        }

        public void CloseFromSession()
        {
            HideLayer();
        }

        private RectangleF ScaleRect(float x, float y, float w, float h, float s)
        {
            return new RectangleF(x * s, y * s, w * s, h * s);
        }

        private int HitTest(Point p)
        {
            float s = UiTheme.S(this);
            if (Circle(56 * s, 44 * s, 28 * s).Contains(p)) return 1;
            if (Circle(130 * s, 44 * s, 28 * s).Contains(p)) return 2;
            if (Circle(204 * s, 44 * s, 28 * s).Contains(p)) return 3;
            if (ScaleRect(16, 84, 228, 40, s).Contains(p)) return 4;
            if (ScaleRect(122, 134, 54, 36, s).Contains(p)) return 5;
            if (ScaleRect(178, 134, 58, 36, s).Contains(p)) return 6;
            if (Circle(130 * s, 210 * s, 26 * s).Contains(p) && _extendEnabled) return 7;
            return 0;
        }

        private static RectangleF Circle(float cx, float cy, float r)
        {
            return new RectangleF(cx - r, cy - r, r * 2, r * 2);
        }

        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _pressed = HitTest(e.Location);
            Capture = _pressed != 0;
            Repaint();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Cursor = h != 0 ? Cursors.Hand : Cursors.Default;
                Repaint();
            }
        }

        private void OnUp(object sender, MouseEventArgs e)
        {
            int pressed = _pressed;
            _pressed = 0;
            Capture = false;
            Repaint();
            if (pressed == 0 || pressed != HitTest(e.Location)) return;
            if (pressed == 1 && StartRequested != null) StartRequested();
            else if (pressed == 2 && PauseRequested != null) PauseRequested();
            else if (pressed == 3 && CloseRequested != null) CloseRequested();
            else if (pressed == 4 && EditIntervalRequested != null) EditIntervalRequested(new Point(Left + Width / 2, Top + (int)(104 * UiTheme.S(this))));
            else if (pressed == 5 && SetInfiniteRequested != null) SetInfiniteRequested();
            else if (pressed == 6 && EditCountRequested != null) EditCountRequested(new Point(Left + Width / 2, Top + (int)(152 * UiTheme.S(this))));
            else if (pressed == 7 && ExtendRequested != null) ExtendRequested();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            int w = Width, h = Height;
            Graphics g = BeginPaint();
            try
            {
                UiTheme.DrawDarkGlass(g, new RectangleF(0, 0, w, h), 26 * s, 230);
                DrawRound(g, s, 56, 44, 28, 1, IconKind.Play, Color.White, true);
                DrawRound(g, s, 130, 44, 28, 2, IconKind.Pause, Color.White, true);
                DrawRound(g, s, 204, 44, 28, 3, IconKind.Close, Color.White, true);

                RectangleF intervalRow = ScaleRect(16, 84, 228, 40, s);
                DrawFieldBackground(g, intervalRow, 15 * s, _hover == 4 || _pressed == 4);
                UiTheme.DrawIcon(g, IconKind.Interval, ScaleRect(26, 90, 28, 28, s), Color.White, 2.1f * s);
                using (Font f = UiTheme.FontPx(18f * s, FontStyle.Bold))
                    UiTheme.DrawCenteredText(g, Validation.FormatSeconds(_interval) + Texts.T(" 秒", " s"), f, Color.White, ScaleRect(96, 86, 142, 36, s));

                RectangleF countRow = ScaleRect(16, 134, 228, 40, s);
                using (SolidBrush rowBg = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillRectangle(rowBg, countRow);
                UiTheme.DrawIcon(g, IconKind.Count, ScaleRect(26, 140, 28, 28, s), Color.White, 2.1f * s);
                DrawSegment(g, ScaleRect(122, 138, 54, 32, s), "∞", _infinite, _hover == 5 || _pressed == 5, 21f * s);
                DrawSegment(g, ScaleRect(178, 138, 58, 32, s), _infinite ? "10" : _count.ToString(), !_infinite, _hover == 6 || _pressed == 6, 18f * s);
                if (_infinite)
                {
                    using (Font f = UiTheme.FontPx(13f * s))
                        UiTheme.DrawCenteredText(g, "10", f, Color.FromArgb(165, 255, 255, 255), ScaleRect(178, 138, 58, 32, s));
                }

                Color extColor = _extendEnabled ? Color.White : Color.FromArgb(95, 255, 255, 255);
                int extAlpha = !_extendEnabled ? 32 : _hover == 7 || _pressed == 7 ? 100 : 65;
                using (SolidBrush extBg = new SolidBrush(Color.FromArgb(extAlpha, 255, 255, 255)))
                    g.FillEllipse(extBg, Circle(130 * s, 210 * s, 25 * s));
                UiTheme.DrawIcon(g, IconKind.Extend, ScaleRect(117, 197, 26, 26, s), extColor, 2.1f * s);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private void DrawRound(Graphics g, float s, float cx, float cy, float r, int id, IconKind icon, Color iconColor, bool enabled)
        {
            RectangleF rect = Circle(cx * s, cy * s, r * s);
            int alpha = _pressed == id ? 105 : _hover == id ? 88 : 55;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255))) g.FillEllipse(b, rect);
            if (_hover == id) using (Pen p = new Pen(Color.FromArgb(95, 255, 255, 255), 1.1f * s)) g.DrawEllipse(p, rect);
            UiTheme.DrawIcon(g, icon, RectangleF.Inflate(rect, -rect.Width * 0.25f, -rect.Height * 0.25f), iconColor, 2.3f * s);
        }

        private void DrawFieldBackground(Graphics g, RectangleF r, float radius, bool active)
        {
            UiTheme.FillRoundRect(g, r, radius, Color.FromArgb(active ? 52 : 30, 255, 255, 255));
            if (active) UiTheme.DrawRoundRect(g, RectangleF.Inflate(r, -0.4f, -0.4f), radius, Color.FromArgb(70, 255, 255, 255), 1f);
        }

        private void DrawSegment(Graphics g, RectangleF r, string text, bool on, bool hover, float fontSize)
        {
            if (on)
                UiTheme.FillRoundRect(g, r, 11 * UiTheme.S(this), Color.FromArgb(232, 244, 246, 250));
            else
                UiTheme.FillRoundRect(g, r, 11 * UiTheme.S(this), Color.FromArgb(hover ? 55 : 30, 255, 255, 255));
            using (Font f = UiTheme.FontPx(fontSize, FontStyle.Bold))
                UiTheme.DrawCenteredText(g, text, f, on ? UiTheme.Ink : Color.White, r);
        }
    }
}
