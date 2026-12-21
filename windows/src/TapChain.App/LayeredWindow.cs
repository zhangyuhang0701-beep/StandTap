using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TapChain.App
{
    /// <summary>
    /// Per-pixel-alpha layered window. Visual-only windows set NoActivate + click-through;
    /// input controls set only NoActivate and use a window region for exact hit areas.
    /// </summary>
    internal class LayeredWindow : Form
    {
        private Bitmap _surface;
        private Graphics _surfaceGraphics;
        private bool _clickThrough;
        private bool _noActivate = true;

        public LayeredWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            TransparencyKey = Color.Empty;
            DoubleBuffered = true;
        }

        public bool NoActivate
        {
            get { return _noActivate; }
            set
            {
                if (_noActivate == value) return;
                _noActivate = value;
                if (IsHandleCreated) ApplyExStyle();
            }
        }

        public bool ClickThrough
        {
            get { return _clickThrough; }
            set
            {
                if (_clickThrough == value) return;
                _clickThrough = value;
                if (IsHandleCreated) ApplyExStyle();
            }
        }

        public Graphics BeginPaint()
        {
            EnsureSurface();
            try
            {
                _surfaceGraphics.Clear(Color.Transparent);
            }
            catch (ArgumentException ex)
            {
                try
                {
                    string diag = DateTime.Now.ToString("O") + " BeginPaint clear failed w=" + Width + " h=" + Height +
                        " surface=" + (_surface == null ? "null" : _surface.Width + "x" + _surface.Height + " " + _surface.PixelFormat) +
                        " g=" + (_surfaceGraphics == null ? "null" : _surfaceGraphics.VisibleClipBounds.ToString()) + "\r\n" + ex + "\r\n";
                    System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TapChain-paint.log"), diag);
                }
                catch { }
                DisposeSurface();
                EnsureSurface();
                _surfaceGraphics.Clear(Color.Transparent);
            }
            return _surfaceGraphics;
        }

        public void CommitPaint()
        {
            if (!IsHandleCreated || !Visible || _surface == null) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = _surface.GetHbitmap(Color.FromArgb(0));
                oldBitmap = Native.SelectObject(memDc, hBitmap);
                Native.POINT dst = new Native.POINT(Left, Top);
                Native.SIZE size = new Native.SIZE(_surface.Width, _surface.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                {
                    BlendOp = Native.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = Native.AC_SRC_ALPHA
                };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) Native.SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void ShowLayer()
        {
            if (!IsHandleCreated) CreateHandle();
            if (!Visible)
            {
                Show();
            }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Left, Top, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }

        public void HideLayer()
        {
            if (IsHandleCreated && Visible) Hide();
        }

        public void MoveLayer(int x, int y, int w, int h)
        {
            if (Width != w || Height != h)
            {
                SetBounds(0, 0, w, h);
                DisposeSurface();
            }
            Bounds = new Rectangle(x, y, w, h);
            if (IsHandleCreated)
            {
                Native.SetWindowPos(Handle, IntPtr.Zero, x, y, w, h,
                    Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
                if (_surface != null && _surface.Width == w && _surface.Height == h)
                {
                    CommitPaint();
                }
            }
        }

        public void BringToTop()
        {
            if (!IsHandleCreated || !Visible) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Left, Top, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
        }

        public void SetRoundedRegion(float radiusLogical)
        {
            if (Width <= 0 || Height <= 0) return;
            using (System.Drawing.Drawing2D.GraphicsPath path = UiTheme.RoundRectPath(new RectangleF(0, 0, Width, Height), Math.Min(radiusLogical, Math.Min(Width, Height) / 2f)))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public void SetEllipseRegion()
        {
            using (System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                path.AddEllipse(0, 0, Width, Height);
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public float DpiScale
        {
            get
            {
                using (Graphics g = CreateGraphics()) return g.DpiX / 96f;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
                if (_noActivate) cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                if (_clickThrough) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return _noActivate; }
        }

        protected override void WndProc(ref Message m)
        {
            if (_noActivate && m.Msg == Native.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(Native.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyExStyle();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Layered surfaces are painted explicitly with UpdateLayeredWindow.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Intentionally empty.
        }

        private void ApplyExStyle()
        {
            if (!IsHandleCreated) return;
            long style = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
            long next = style | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
            next &= ~((long)Native.WS_EX_TRANSPARENT);
            next &= ~((long)Native.WS_EX_NOACTIVATE);
            if (_noActivate) next |= Native.WS_EX_NOACTIVATE;
            if (_clickThrough) next |= Native.WS_EX_TRANSPARENT;
            Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, new IntPtr(next));
            Native.SetWindowPos(Handle, IntPtr.Zero, Left, Top, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_NOZORDER | Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_FRAMECHANGED);
        }

        private void EnsureSurface()
        {
            int w = Math.Max(1, Width);
            int h = Math.Max(1, Height);
            if (_surface == null || _surface.Width != w || _surface.Height != h)
            {
                DisposeSurface();
                _surface = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                _surfaceGraphics = Graphics.FromImage(_surface);
                _surfaceGraphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                _surfaceGraphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                _surfaceGraphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            }
        }

        private void DisposeSurface()
        {
            if (_surfaceGraphics != null) { _surfaceGraphics.Dispose(); _surfaceGraphics = null; }
            if (_surface != null) { _surface.Dispose(); _surface = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeSurface();
            base.Dispose(disposing);
        }
    }
}
