using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace SnowblindTrainer
{
    /// <summary>
    /// The A1 mark on a dark tile. Also used by tools/IconGen to make app.ico, so it depends on nothing
    /// else in the trainer.
    /// </summary>
    internal static class Logo
    {
        private static readonly Color Top = Color.FromArgb(30, 66, 88);
        private static readonly Color Bottom = Color.FromArgb(13, 27, 38);
        private static Image mark;

        /// <summary>The white A1 artwork (assets/a1-logo.png). Loaded from the trainer's resources unless set first.</summary>
        public static Image Mark
        {
            get
            {
                if (mark == null)
                {
                    Stream stream = typeof(Logo).Assembly.GetManifestResourceStream("SnowblindTrainer.a1-logo.png");
                    if (stream != null)
                        mark = Image.FromStream(stream);
                }
                return mark;
            }
            set => mark = value;
        }

        public static void Draw(Graphics g, RectangleF r)
        {
            SmoothingMode oldSmoothing = g.SmoothingMode;
            InterpolationMode oldInterpolation = g.InterpolationMode;
            PixelOffsetMode oldOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (GraphicsPath tile = RoundRect(r, r.Width * 0.24f))
            using (var fill = new LinearGradientBrush(r, Top, Bottom, 60f))
                g.FillPath(fill, tile);

            Image art = Mark;
            if (art != null)
            {
                // The artwork already has its own margins; small sizes get less so it stays legible.
                float inset = r.Width * (r.Width <= 24 ? -0.02f : 0.04f);
                g.DrawImage(art, new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2));
            }

            g.SmoothingMode = oldSmoothing;
            g.InterpolationMode = oldInterpolation;
            g.PixelOffsetMode = oldOffset;
        }

        public static Bitmap Render(int size)
        {
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                Draw(g, new RectangleF(0, 0, size, size));
            }
            return bitmap;
        }

        public static Icon CreateIcon(int size)
        {
            using (Bitmap bitmap = Render(size))
                return Icon.FromHandle(bitmap.GetHicon());
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
