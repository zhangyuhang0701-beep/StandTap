using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TapChain.App
{
    internal enum DotColor
    {
        Red,
        White,
        Green
    }

    internal enum IconKind
    {
        Play,
        Pause,
        Close,
        Extend,
        Drag,
        Interval,
        Count,
        Stop,
        Rerecord,
        Undo,
        Move,
        Gear,
        Back,
        Monitor,
        Home,
        Record
    }

    internal static class UiTheme
    {
        public static readonly Color Accent = Color.FromArgb(52, 199, 89);
        public static readonly Color Danger = Color.FromArgb(209, 36, 47);
        public static readonly Color Ink = Color.FromArgb(28, 28, 30);
        public static readonly Color MutedInk = Color.FromArgb(105, 105, 110);
        public static readonly Color GlassDark = Color.FromArgb(36, 38, 46);

        public static float S(Control c)
        {
            try
            {
                IntPtr h = c.IsHandleCreated ? c.Handle : IntPtr.Zero;
                using (Graphics g = Graphics.FromHwnd(h))
                {
                    return Math.Max(0.75f, g.DpiX / 96f);
                }
            }
            catch
            {
                return 1f;
            }
        }

        public static float Px(Control c, float value)
        {
            return value * S(c);
        }

        public static Font FontPx(float pixelSize, FontStyle style = FontStyle.Regular, string family = "Microsoft YaHei UI")
        {
            return new Font(family, Math.Max(6f, pixelSize), style, GraphicsUnit.Pixel);
        }

        public static GraphicsPath RoundRectPath(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            RectangleF arc = new RectangleF(r.X, r.Y, d, d);
            p.AddArc(arc, 180, 90);
            arc.X = r.Right - d;
            p.AddArc(arc, 270, 90);
            arc.Y = r.Bottom - d;
            p.AddArc(arc, 0, 90);
            arc.X = r.X;
            p.AddArc(arc, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRoundRect(Graphics g, RectangleF r, float radius, Color color)
        {
            using (GraphicsPath p = RoundRectPath(r, radius))
            using (SolidBrush b = new SolidBrush(color)) g.FillPath(b, p);
        }

        public static void FillRoundRectGradient(Graphics g, RectangleF r, float radius, Color top, Color bottom)
        {
            using (GraphicsPath p = RoundRectPath(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, LinearGradientMode.Vertical))
                g.FillPath(b, p);
        }

        public static void DrawRoundRect(Graphics g, RectangleF r, float radius, Color color, float width)
        {
            using (GraphicsPath p = RoundRectPath(r, radius))
            using (Pen pen = new Pen(color, width)) g.DrawPath(pen, p);
        }

        public static void DrawDarkGlass(Graphics g, RectangleF r, float radius, int alpha = 224)
        {
            FillRoundRectGradient(g, r, radius, Color.FromArgb(alpha, 45, 48, 58), Color.FromArgb(alpha, 26, 28, 35));
            RectangleF inner = RectangleF.Inflate(r, -0.75f, -0.75f);
            DrawRoundRect(g, inner, Math.Max(1, radius - 0.5f), Color.FromArgb(48, 255, 255, 255), 1f);
            using (GraphicsPath p = RoundRectPath(RectangleF.Inflate(r, -2, -2), Math.Max(1, radius - 2)))
            using (Pen highlight = new Pen(Color.FromArgb(75, 255, 255, 255), 1f))
            {
                g.DrawArc(highlight, r.X + 6, r.Y + 2, r.Width - 12, Math.Min(r.Height - 4, radius * 2), 205, 130);
            }
        }

        public static void DrawGlassCircle(Graphics g, RectangleF r)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(r);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = Color.FromArgb(172, 255, 255, 255);
                    b.SurroundColors = new[] { Color.FromArgb(30, 255, 255, 255) };
                    b.FocusScales = new PointF(0.10f, 0.10f);
                    g.FillPath(b, p);
                }
                using (Pen edge = new Pen(Color.FromArgb(78, 255, 255, 255), Math.Max(1f, r.Width * 0.025f)))
                    g.DrawEllipse(edge, RectangleF.Inflate(r, -0.75f, -0.75f));
                using (Pen shine = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1f, r.Width * 0.04f)))
                    g.DrawArc(shine, r.X + r.Width * 0.12f, r.Y + r.Height * 0.07f, r.Width * 0.68f, r.Height * 0.45f, 205, 110);
            }
        }

        public static void DrawDot(Graphics g, float diameter, DotColor color, bool dragging, bool hover)
        {
            RectangleF full = new RectangleF(0, 0, diameter, diameter);
            // Soft shadow, kept inside the circular input region.
            for (int i = 3; i >= 1; i--)
            {
                float inset = i * diameter * 0.018f;
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(10 + (3 - i) * 8, 0, 0, 0)))
                    g.FillEllipse(sh, RectangleF.Inflate(full, -inset, -inset));
            }
            float insetGlass = diameter * 0.085f;
            RectangleF glass = RectangleF.Inflate(full, -insetGlass, -insetGlass);
            if (dragging) glass = RectangleF.Inflate(glass, -diameter * 0.04f, -diameter * 0.04f);
            DrawGlassCircle(g, glass);
            if (hover)
            {
                using (Pen p = new Pen(Color.FromArgb(105, 255, 255, 255), Math.Max(1f, diameter * 0.025f)))
                    g.DrawEllipse(p, RectangleF.Inflate(glass, 1, 1));
            }
            float center = Math.Max(4f, 6f * (diameter / 56f));
            RectangleF speck = new RectangleF((diameter - center) / 2f, (diameter - center) / 2f, center, center);
            Color c = color == DotColor.Green ? Color.FromArgb(34, 197, 94)
                : color == DotColor.White ? Color.White : Color.FromArgb(225, 75, 84);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, speck);
        }

        public static void DrawIcon(Graphics g, IconKind kind, RectangleF r, Color color, float stroke = 2.2f)
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            float cx = x + w / 2f, cy = y + h / 2f;
            using (SolidBrush fill = new SolidBrush(color))
            using (Pen pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case IconKind.Play:
                    {
                        PointF[] tri =
                        {
                            new PointF(x + w * 0.32f, y + h * 0.20f),
                            new PointF(x + w * 0.32f, y + h * 0.80f),
                            new PointF(x + w * 0.80f, cy)
                        };
                        g.FillPolygon(fill, tri);
                        break;
                    }
                    case IconKind.Pause:
                        FillRoundRect(g, new RectangleF(x + w * 0.26f, y + h * 0.20f, w * 0.17f, h * 0.60f), w * 0.06f, color);
                        FillRoundRect(g, new RectangleF(x + w * 0.57f, y + h * 0.20f, w * 0.17f, h * 0.60f), w * 0.06f, color);
                        break;
                    case IconKind.Close:
                        g.DrawLine(pen, x + w * 0.24f, y + h * 0.24f, x + w * 0.76f, y + h * 0.76f);
                        g.DrawLine(pen, x + w * 0.76f, y + h * 0.24f, x + w * 0.24f, y + h * 0.76f);
                        break;
                    case IconKind.Extend:
                        g.DrawLine(pen, x + w * 0.18f, cy, x + w * 0.64f, cy);
                        g.DrawLine(pen, x + w * 0.41f, y + h * 0.27f, x + w * 0.41f, y + h * 0.73f);
                        g.FillEllipse(fill, x + w * 0.72f, cy - w * 0.10f, w * 0.20f, w * 0.20f);
                        break;
                    case IconKind.Drag:
                    case IconKind.Move:
                        g.DrawLine(pen, cx, y + h * 0.18f, cx, y + h * 0.82f);
                        g.DrawLine(pen, x + w * 0.18f, cy, x + w * 0.82f, cy);
                        g.DrawLines(pen, new[] { new PointF(cx - w * 0.12f, y + h * 0.30f), new PointF(cx, y + h * 0.18f), new PointF(cx + w * 0.12f, y + h * 0.30f) });
                        g.DrawLines(pen, new[] { new PointF(cx - w * 0.12f, y + h * 0.70f), new PointF(cx, y + h * 0.82f), new PointF(cx + w * 0.12f, y + h * 0.70f) });
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.30f, cy - h * 0.12f), new PointF(x + w * 0.18f, cy), new PointF(x + w * 0.30f, cy + h * 0.12f) });
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.70f, cy - h * 0.12f), new PointF(x + w * 0.82f, cy), new PointF(x + w * 0.70f, cy + h * 0.12f) });
                        break;
                    case IconKind.Interval:
                        g.FillEllipse(fill, cx - w * 0.10f, cy - h * 0.10f + h * 0.04f, w * 0.20f, w * 0.20f);
                        g.DrawArc(pen, x + w * 0.17f, y + h * 0.15f, w * 0.66f, h * 0.66f, -55, 290);
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.57f, y + h * 0.15f), new PointF(x + w * 0.78f, y + h * 0.16f), new PointF(x + w * 0.76f, y + h * 0.36f) });
                        break;
                    case IconKind.Count:
                        for (int ix = 0; ix < 2; ix++)
                            for (int iy = 0; iy < 2; iy++)
                                g.FillEllipse(fill, x + w * (0.24f + ix * 0.34f), y + h * (0.24f + iy * 0.34f), w * 0.17f, h * 0.17f);
                        break;
                    case IconKind.Stop:
                        FillRoundRect(g, new RectangleF(x + w * 0.25f, y + h * 0.25f, w * 0.50f, h * 0.50f), w * 0.08f, color);
                        break;
                    case IconKind.Rerecord:
                        g.DrawArc(pen, x + w * 0.18f, y + h * 0.20f, w * 0.64f, h * 0.64f, -45, 260);
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.22f, y + h * 0.20f), new PointF(x + w * 0.22f, y + h * 0.43f), new PointF(x + w * 0.45f, y + h * 0.43f) });
                        break;
                    case IconKind.Undo:
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.25f, cy), new PointF(cx, y + h * 0.24f), new PointF(x + w * 0.74f, y + h * 0.30f), new PointF(x + w * 0.76f, y + h * 0.68f), new PointF(cx, y + h * 0.78f), new PointF(x + w * 0.34f, y + h * 0.72f) });
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.42f, y + h * 0.16f), new PointF(x + w * 0.25f, cy), new PointF(x + w * 0.42f, y + h * 0.84f) });
                        break;
                    case IconKind.Gear:
                        g.DrawEllipse(pen, cx - w * 0.20f, cy - h * 0.20f, w * 0.40f, h * 0.40f);
                        g.DrawEllipse(pen, x + w * 0.20f, y + h * 0.20f, w * 0.60f, h * 0.60f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            float x1 = cx + (float)Math.Cos(a) * w * 0.30f, y1 = cy + (float)Math.Sin(a) * h * 0.30f;
                            float x2 = cx + (float)Math.Cos(a) * w * 0.43f, y2 = cy + (float)Math.Sin(a) * h * 0.43f;
                            g.DrawLine(pen, x1, y1, x2, y2);
                        }
                        break;
                    case IconKind.Back:
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.62f, y + h * 0.20f), new PointF(x + w * 0.32f, cy), new PointF(x + w * 0.62f, y + h * 0.80f) });
                        break;
                    case IconKind.Monitor:
                        DrawRoundRect(g, new RectangleF(x + w * 0.14f, y + h * 0.20f, w * 0.72f, h * 0.50f), w * 0.08f, color, stroke);
                        g.DrawLine(pen, cx, y + h * 0.70f, cx, y + h * 0.85f);
                        g.DrawLine(pen, x + w * 0.34f, y + h * 0.85f, x + w * 0.66f, y + h * 0.85f);
                        break;
                    case IconKind.Home:
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.15f, y + h * 0.50f), new PointF(cx, y + h * 0.18f), new PointF(x + w * 0.85f, y + h * 0.50f) });
                        g.DrawLines(pen, new[] { new PointF(x + w * 0.25f, y + h * 0.45f), new PointF(x + w * 0.25f, y + h * 0.82f), new PointF(x + w * 0.75f, y + h * 0.82f), new PointF(x + w * 0.75f, y + h * 0.45f) });
                        break;
                    case IconKind.Record:
                        g.DrawEllipse(pen, x + w * 0.16f, y + h * 0.16f, w * 0.68f, h * 0.68f);
                        g.FillEllipse(fill, x + w * 0.32f, y + h * 0.32f, w * 0.36f, h * 0.36f);
                        break;
                }
            }
        }

        public static void DrawCenteredText(Graphics g, string text, Font font, Color color, RectangleF rect, bool boldOutline = false)
        {
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            using (SolidBrush b = new SolidBrush(color))
            {
                if (boldOutline)
                {
                    using (SolidBrush dark = new SolidBrush(Color.FromArgb(135, 0, 0, 0)))
                    {
                        RectangleF sh = rect;
                        sh.X += 1; sh.Y += 1;
                        g.DrawString(text, font, dark, sh, sf);
                    }
                }
                g.DrawString(text, font, b, rect, sf);
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment align = StringAlignment.Near, StringAlignment line = StringAlignment.Center)
        {
            using (StringFormat sf = new StringFormat { Alignment = align, LineAlignment = line, Trimming = StringTrimming.EllipsisWord })
            using (SolidBrush b = new SolidBrush(color)) g.DrawString(text, font, b, rect, sf);
        }
    }
}
