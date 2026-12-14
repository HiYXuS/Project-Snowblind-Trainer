using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SnowblindTrainer
{
    internal static class Ui
    {
        /// <summary>Screen DPI / 96, set at startup. Every layout number goes through Px.</summary>
        public static float S = 1f;

        public static int Px(float value) => (int)Math.Round(value * S);

        public static Rectangle Rect(float x, float y, float width, float height) =>
            new Rectangle(Px(x), Px(y), Px(width), Px(height));
    }

    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(11, 14, 19);
        public static readonly Color Surface = Color.FromArgb(19, 24, 31);
        public static readonly Color SurfaceHover = Color.FromArgb(25, 31, 40);
        public static readonly Color Border = Color.FromArgb(34, 42, 53);
        public static readonly Color Track = Color.FromArgb(46, 55, 68);
        public static readonly Color Fg = Color.FromArgb(230, 236, 242);
        public static readonly Color Muted = Color.FromArgb(138, 149, 162);
        public static readonly Color Faint = Color.FromArgb(82, 92, 105);
        public static readonly Color Accent = Color.FromArgb(92, 204, 250);
        public static readonly Color AccentSoft = Color.FromArgb(22, 52, 68);
        public static readonly Color AccentLine = Color.FromArgb(44, 104, 132);
        public static readonly Color Success = Color.FromArgb(68, 201, 112);
        public static readonly Color Warn = Color.FromArgb(232, 172, 62);
        public static readonly Color Danger = Color.FromArgb(244, 96, 86);

        public static readonly Font Title = new Font("Segoe UI Semibold", 12.5f);
        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font BodyBold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.5f);
        public static readonly Font SmallBold = new Font("Segoe UI Semibold", 8.5f);
        public static readonly Font Badge = new Font("Segoe UI Semibold", 7.75f);
        public static readonly Font Caps = new Font("Segoe UI Semibold", 7.5f);

        public static Color Blend(Color from, Color to, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(from.A + (to.A - from.A) * t),
                (int)(from.R + (to.R - from.R) * t),
                (int)(from.G + (to.G - from.G) * t),
                (int)(from.B + (to.B - from.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color? border = null)
        {
            using (GraphicsPath path = Round(r, radius))
            {
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                if (border.HasValue)
                    using (var pen = new Pen(border.Value))
                        g.DrawPath(pen, path);
            }
        }

        /// <summary>The control's full area, inset half a pixel so a 1px border lands on whole pixels.</summary>
        public static RectangleF Card(Size size) => new RectangleF(0.5f, 0.5f, size.Width - 1f, size.Height - 1f);
    }
}
