using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TapChain.App
{
    internal sealed class ValueEditorForm : Form
    {
        private readonly TextBox _input;
        private readonly Func<string, string> _normalize;
        private readonly string _initial;
        private readonly string _unit;
        private readonly string _errorHint;
        private readonly bool _allowEmpty;
        private readonly Label _error;
        private readonly float _scale;
        private readonly Timer _flashTimer;
        private string _lastGood;
        private bool _flash;
        private bool _closing;
        private bool _reverting;

        public string ResultText { get; private set; }

        private ValueEditorForm(string initial, Func<string, string> normalize, string unit, string errorHint, bool allowEmpty, Point screenPoint)
        {
            _initial = initial ?? string.Empty;
            _lastGood = _initial;
            _normalize = normalize;
            _unit = unit ?? string.Empty;
            _errorHint = string.IsNullOrEmpty(errorHint) ? "请输入整数。" : errorHint;
            _allowEmpty = allowEmpty;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(1f, g.DpiX / 96f);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(25, 28, 36);
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size((int)(248 * _scale), (int)(92 * _scale));

            int inputWidth = _unit.Length > 0 ? (int)(172 * _scale) : (int)(222 * _scale);
            _input = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(16, 19, 26),
                ForeColor = Color.White,
                Font = UiTheme.FontPx(20f * _scale, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Right,
                Text = _initial,
                MaxLength = 9,
                ImeMode = ImeMode.Disable
            };
            _input.SetBounds((int)(12 * _scale), (int)(12 * _scale), inputWidth, (int)(40 * _scale));
            _input.KeyDown += InputOnKeyDown;
            _input.KeyPress += InputOnKeyPress;
            _input.TextChanged += InputOnTextChanged;
            Controls.Add(_input);

            if (_unit.Length > 0)
            {
                Label unitLabel = new Label
                {
                    AutoSize = false,
                    Text = _unit,
                    ForeColor = Color.FromArgb(198, 204, 216),
                    Font = UiTheme.FontPx(14f * _scale, FontStyle.Regular),
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = Color.Transparent
                };
                unitLabel.SetBounds((int)(188 * _scale), (int)(12 * _scale), (int)(48 * _scale), (int)(40 * _scale));
                Controls.Add(unitLabel);
            }

            _error = new Label
            {
                AutoSize = false,
                Text = string.Empty,
                ForeColor = Color.FromArgb(255, 128, 132),
                Font = UiTheme.FontPx(12.5f * _scale, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                Visible = false
            };
            _error.SetBounds((int)(12 * _scale), (int)(56 * _scale), (int)(224 * _scale), (int)(28 * _scale));
            Controls.Add(_error);

            _flashTimer = new Timer { Interval = 220 };
            _flashTimer.Tick += (s, e) => { _flashTimer.Stop(); _flash = false; Invalidate(); };

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = screenPoint.X - ClientSize.Width / 2;
            int y = screenPoint.Y - ClientSize.Height - (int)(10 * _scale);
            if (y < wa.Top + 8) y = screenPoint.Y + (int)(18 * _scale);
            x = Math.Max(wa.Left + 8, Math.Min(wa.Right - Width - 8, x));
            y = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - Height - 8, y));
            Location = new Point(x, y);
            using (GraphicsPath path = UiTheme.RoundRectPath(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 16 * _scale))
                Region = new Region(path);
        }

        public static string Edit(Point screenPoint, string initial, Func<string, string> normalize)
        {
            return Edit(screenPoint, initial, normalize, null, null, false);
        }

        public static string Edit(Point screenPoint, string initial, Func<string, string> normalize, string unit, string errorHint)
        {
            return Edit(screenPoint, initial, normalize, unit, errorHint, false);
        }

        public static string Edit(Point screenPoint, string initial, Func<string, string> normalize, string unit, string errorHint, bool allowEmpty)
        {
            using (ValueEditorForm f = new ValueEditorForm(initial, normalize, unit, errorHint, allowEmpty, screenPoint))
            {
                f.ShowDialog();
                return f.ResultText;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.ForceForeground(Handle);
            _input.Focus();
            _input.SelectAll();
        }

        private void InputOnKeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == '\b' || e.KeyChar == '\t' || e.KeyChar == '\r' || e.KeyChar == '\n' || e.KeyChar == (char)27)
                return;
            if (e.KeyChar < '0' || e.KeyChar > '9')
            {
                e.Handled = true;
            }
        }

        private void InputOnTextChanged(object sender, EventArgs e)
        {
            if (_reverting) return;
            string text = _input.Text ?? string.Empty;
            if (text.Length == 0)
            {
                _lastGood = string.Empty;
                HideError();
                return;
            }
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < '0' || c > '9')
                {
                    RevertWholeInput();
                    return;
                }
            }
            _lastGood = text;
            HideError();
        }

        private void RevertWholeInput()
        {
            _reverting = true;
            _input.Text = _lastGood;
            _input.SelectionStart = _input.Text.Length;
            _input.SelectionLength = 0;
            _reverting = false;
            ShowError();
        }

        private void InputOnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                string text = _input.Text ?? string.Empty;
                string normalized = text.Length == 0
                    ? (_allowEmpty ? _normalize(string.Empty) : null)
                    : _normalize(text);
                if (normalized == null)
                {
                    ShowError();
                    _input.Focus();
                    _input.SelectAll();
                    return;
                }
                CommitAndClose(normalized);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                _closing = true;
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_closing) return;
            string text = _input.Text ?? string.Empty;
            string normalized = text.Length == 0
                ? (_allowEmpty ? _normalize(string.Empty) : null)
                : _normalize(text);
            if (normalized != null)
            {
                CommitAndClose(normalized);
                return;
            }
            ShowError();
            // A submitted empty or out-of-range value must be corrected or
            // cancelled explicitly; it must not silently become zero.
            BeginInvoke(new Action(delegate
            {
                if (_closing || IsDisposed) return;
                Native.ForceForeground(Handle);
                _input.Focus();
            }));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _closing = true;
            _flashTimer.Stop();
            _flashTimer.Dispose();
            base.OnFormClosing(e);
        }

        private void ShowError()
        {
            _error.Text = _errorHint;
            _error.Visible = true;
            _flash = true;
            _flashTimer.Stop();
            _flashTimer.Start();
            Invalidate();
            System.Media.SystemSounds.Beep.Play();
        }

        private void HideError()
        {
            if (!_error.Visible) return;
            _error.Text = string.Empty;
            _error.Visible = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
            using (GraphicsPath path = UiTheme.RoundRectPath(rect, 16 * _scale))
            using (Pen border = new Pen(_flash ? Color.FromArgb(255, 113, 118) : Color.FromArgb(255, 75, 82, 98), 1.5f * _scale))
                e.Graphics.DrawPath(border, path);
        }

        private void CommitAndClose(string normalized)
        {
            ResultText = normalized;
            _closing = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
