using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace SnowblindTrainer.IconGen
{
    /// <summary>Renders Logo at the standard icon sizes and writes them into one .ico (PNG entries).</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("usage: IconGen <logo.png> <output.ico>");
                return 1;
            }
            Logo.Mark = Image.FromFile(args[0]);

            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            byte[][] images = sizes.Select(size =>
            {
                using (Bitmap bitmap = Logo.Render(size))
                using (var png = new MemoryStream())
                {
                    bitmap.Save(png, ImageFormat.Png);
                    return png.ToArray();
                }
            }).ToArray();

            using (var w = new BinaryWriter(File.Create(args[1])))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(images[i].Length);
                    w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images)
                    w.Write(image);
            }
            return 0;
        }
    }
}
