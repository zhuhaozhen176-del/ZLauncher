using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Original Z mark: dark indigo tile and an angular cyan ribbon.
internal static class IconGenerator
{
    private static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float s = size / 256f;
            g.ScaleTransform(s, s);
            using (var tile = new GraphicsPath())
            {
                tile.AddArc(9, 9, 50, 50, 180, 90);
                tile.AddArc(197, 9, 50, 50, 270, 90);
                tile.AddArc(197, 197, 50, 50, 0, 90);
                tile.AddArc(9, 197, 50, 50, 90, 90);
                tile.CloseFigure();
                using (var fill = new LinearGradientBrush(new Point(0, 0), new Point(256, 256),
                    Color.FromArgb(10, 22, 49), Color.FromArgb(17, 44, 79))) g.FillPath(fill, tile);
                using (var edge = new Pen(Color.FromArgb(77, 139, 206), 4)) g.DrawPath(edge, tile);
            }
            PointF[] z = {
                new PointF(61, 65), new PointF(200, 65), new PointF(200, 93),
                new PointF(107, 162), new PointF(200, 162), new PointF(200, 192),
                new PointF(55, 192), new PointF(55, 163), new PointF(149, 95),
                new PointF(61, 95)
            };
            using (var ink = new LinearGradientBrush(new Point(64, 56), new Point(187, 198),
                Color.FromArgb(65, 216, 255), Color.FromArgb(39, 145, 235)))
                g.FillPolygon(ink, z);
            using (var accent = new SolidBrush(Color.FromArgb(166, 245, 255)))
                g.FillRectangle(accent, 61, 65, 139, 5);
        }
        return bitmap;
    }

    public static void Main(string[] args)
    {
        string folder = args.Length > 0 ? args[0] : ".";
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var images = new List<byte[]>();
        foreach (int size in sizes)
        {
            using (var bitmap = Draw(size))
            using (var buffer = new MemoryStream())
            {
                bitmap.Save(buffer, ImageFormat.Png);
                images.Add(buffer.ToArray());
                if (size == 256) bitmap.Save(Path.Combine(folder, "ZLauncher.png"), ImageFormat.Png);
            }
        }
        using (var file = new BinaryWriter(File.Create(Path.Combine(folder, "ZLauncher.ico"))))
        {
            file.Write((ushort)0);
            file.Write((ushort)1);
            file.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                file.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                file.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                file.Write((byte)0);
                file.Write((byte)0);
                file.Write((ushort)1);
                file.Write((ushort)32);
                file.Write(images[i].Length);
                file.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images) file.Write(image);
        }
    }
}
