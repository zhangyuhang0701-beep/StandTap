using System;
using System.Drawing;
using System.Windows.Forms;

namespace TapChain.App
{
    internal enum RunUiState
    {
        Ready,
        Recording,
        Running,
        Paused,
        Completed,
        Emergency
    }

    internal sealed class NotificationBarForm : LayeredWindow
    {
        private RunUiState _state = RunUiState.Ready;
        private bool _hotkeyRegistered = true;
        private int _pressed;
        private int _hover;
        private bool _dragging;
        private Point _dragScreenStart;
        private Point _dragFormStart;
        private readonly Action _onPause;
        private readonly Action _onClose;
        private readonly Action _onEmergency;

        public NotificationBarForm(Action onPause, Action onClose, Action onEmergency)
        {
            _onPause = onPause;
            _onClose = onClose;
            _onEmergency = onEmergency;
            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;
        }

        public RunUiState State { get { return _state; } }
        public bool HotkeyRegistered { get { return _hotkeyRegistered; } }

        public void PrepareAtDefaultPosition()
        {
            float s = PrimaryScale();
            int w = (int)Math.Round(456 * s), h = (int)Math.Round(64 * s);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Left + (wa.Width - w) / 2;
            int y = wa.Bottom - h - (int)Math.Round(18 * s);
            MoveLayer(x, y, w, h);
            SetRoundedRegion(22 * s);
        }

        public void SetState(RunUiState state, bool hotkeyRegistered)
        {
            _state = state;
            _hotkeyRegistered = hotkeyRegistered;
            Repaint();
        }

        public void Repaint()
        {
            if (!IsHandleCreated) return;
            float s = UiTheme.S(this);
            int w = Width, h = Height;
            Graphics g = BeginPaint();
            try
            {
                UiTheme.DrawDarkGlass(g, new RectangleF(0, 0, w, h), 22 * s, 232);
                RectangleF dot = new RectangleF(18 * s, 19 * s, 10 * s, 10 * s);
                Color dotColor = _state == RunUiState.Running || _state == RunUiState.Recording ? Color.FromArgb(52, 199, 89)
                    : _state == RunUiState.Emergency ? UiTheme.Danger
                    : Color.FromArgb(174, 180, 192);
                using (SolidBrush db = new SolidBrush(dotColor)) g.FillEllipse(db, dot);

                string status;
                if (_state == RunUiState.Running) status = Texts.T("运行中", "Running");
                else if (_state == RunUiState.Recording) status = Texts.T("录制中", "Recording");
                else if (_state == RunUiState.Paused) status = Texts.T("已暂停", "Paused");
                else if (_state == RunUiState.Completed) status = Texts.T("已完成", "Done");
                else if (_state == RunUiState.Emergency) status = Texts.T("已紧急停止", "Emergency stopped");
                else status = Texts.T("就绪", "Ready");

                using (Font f = UiTheme.FontPx(15.5f * s, FontStyle.Bold))
                    UiTheme.DrawCenteredText(g, status, f, Color.White, new RectangleF(36 * s, 11 * s, 142 * s, 22 * s));
                string shortcut = _hotkeyRegistered
                    ? Texts.T("Ctrl+Alt+T 紧急停止", "Ctrl+Alt+T Emergency")
                    : Texts.T("热键未启用 · 用红色按钮", "Hotkey off · use red button");
                using (Font f = UiTheme.FontPx(10.5f * s))
                    UiTheme.DrawCenteredText(g, shortcut, f, _hotkeyRegistered ? Color.FromArgb(172, 178, 192) : Color.FromArgb(255, 184, 92), new RectangleF(18 * s, 35 * s, 178 * s, 16 * s));

                bool canPause = _state == RunUiState.Running || _state == RunUiState.Recording || _state == RunUiState.Paused;
                DrawRoundButton(g, s, 222, _pressed == 1, _hover == 1, canPause, IconKind.Pause, UiTheme.Ink, Color.FromArgb(240, 242, 246));
                DrawRoundButton(g, s, 274, _pressed == 2, _hover == 2, true, IconKind.Close, UiTheme.Ink, Color.FromArgb(240, 242, 246));
                DrawEmergencyButton(g, s);
            }
            finally { g.Dispose(); }
            CommitPaint();
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        private void DrawRoundButton(Graphics g, float s, float centerX, bool pressed, bool hover, bool enabled, IconKind icon, Color iconColor, Color baseColor)
        {
            float d = 42 * s;
            RectangleF r = new RectangleF(centerX * s - d / 2f, Height / 2f - d / 2f, d, d);
            int alpha = !enabled ? 45 : pressed ? 120 : hover ? 95 : 72;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, baseColor))) g.FillEllipse(b, r);
            if (hover && enabled) UiTheme.DrawRoundRect(g, RectangleF.Inflate(r, -0.5f, -0.5f), r.Width / 2f, Color.FromArgb(80, 255, 255, 255), 1f);
            Color c = enabled ? iconColor : Color.FromArgb(120, iconColor);
            UiTheme.DrawIcon(g, icon, RectangleF.Inflate(r, -r.Width * 0.27f, -r.Height * 0.27f), c, 2.2f * s);
        }

        private void DrawEmergencyButton(Graphics g, float s)
        {
            RectangleF r = new RectangleF(310 * s, 10 * s, 134 * s, 44 * s);
            bool pressed = _pressed == 3;
            bool hover = _hover == 3;
            Color top = pressed ? Color.FromArgb(180, 27, 38) : hover ? Color.FromArgb(223, 52, 64) : UiTheme.Danger;
            UiTheme.FillRoundRectGradient(g, r, 22 * s, top, Color.FromArgb(190, 28, 39));
            if (hover) UiTheme.DrawRoundRect(g, RectangleF.Inflate(r, -0.5f, -0.5f), 22 * s, Color.FromArgb(95, 255, 255, 255), 1f);
            UiTheme.DrawIcon(g, IconKind.Stop, new RectangleF(324 * s, 18 * s, 28 * s, 28 * s), Color.White, 2.2f * s);
            using (Font f = UiTheme.FontPx(14f * s, FontStyle.Bold))
                UiTheme.DrawCenteredText(g, Texts.T("紧急停止", "EMERGENCY"), f, Color.White, new RectangleF(352 * s, 10 * s, 88 * s, 44 * s));
        }

        private int HitButton(Point p)
        {
            float s = UiTheme.S(this);
            int w = Width, h = Height;
            RectangleF pause = new RectangleF(222 * s - 26 * s, h / 2f - 26 * s, 52 * s, 52 * s);
            RectangleF close = new RectangleF(274 * s - 26 * s, h / 2f - 26 * s, 52 * s, 52 * s);
            RectangleF emergency = new RectangleF(306 * s, 6 * s, 142 * s, 52 * s);
            if (pause.Contains(p)) return 1;
            if (close.Contains(p)) return 2;
            if (emergency.Contains(p)) return 3;
            return 0;
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _pressed = HitButton(e.Location);
            if (_pressed == 0)
            {
                _dragging = true;
                _dragScreenStart = Cursor.Position;
                _dragFormStart = Location;
            }
            else
            {
                Capture = true;
            }
            Repaint();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Point now = Cursor.Position;
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                int nx = _dragFormStart.X + (now.X - _dragScreenStart.X);
                int ny = _dragFormStart.Y + (now.Y - _dragScreenStart.Y);
                nx = Math.Max(wa.Left, Math.Min(wa.Right - Width, nx));
                ny = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, ny));
                Location = new Point(nx, ny);
                CommitPaint();
                return;
            }
            int hit = HitButton(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit != 0 ? Cursors.Hand : Cursors.SizeAll;
                Repaint();
            }
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            int pressed = _pressed;
            _pressed = 0;
            _dragging = false;
            Capture = false;
            Repaint();
            if (pressed != 0 && pressed == HitButton(e.Location))
            {
                if (pressed == 1) { if (_onPause != null) _onPause(); }
                else if (pressed == 2) { if (_onClose != null) _onClose(); }
                else if (pressed == 3) { if (_onEmergency != null) _onEmergency(); }
            }
        }
    }
}
