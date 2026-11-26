// Erzeugt app.ico (3D-Druck-Düse mit geschwungener Linie) in 16/24/32/48/64/256 px.
// Aufruf: MakeIcon.exe ausgabe.ico [vorschau.png]
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class MakeIcon
{
    static Bitmap Draw(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float k = size / 256f;
            g.ScaleTransform(k, k);

            // Hintergrund: abgerundetes Quadrat
            using (var bg = RoundRect(new RectangleF(8, 8, 240, 240), 52))
            using (var br = new LinearGradientBrush(new PointF(0, 8), new PointF(0, 248), Color.FromArgb(38, 52, 84), Color.FromArgb(18, 24, 40)))
                g.FillPath(br, bg);

            // Geschwungene Linie (extrudiertes Filament) – zuerst Schein, dann Linie
            var curve = new GraphicsPath();
            curve.AddBezier(new PointF(128, 166), new PointF(124, 232), new PointF(60, 200), new PointF(70, 214));
            curve.AddBezier(new PointF(70, 214), new PointF(84, 236), new PointF(196, 174), new PointF(228, 212));
            using (var glow = new Pen(Color.FromArgb(70, 110, 160, 255), 30) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawPath(glow, curve);
            using (var line = new Pen(Color.FromArgb(120, 175, 255), 16) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawPath(line, curve);

            // Heizblock
            using (var hb = RoundRect(new RectangleF(70, 26, 116, 62), 10))
            using (var br = new LinearGradientBrush(new PointF(0, 26), new PointF(0, 88), Color.FromArgb(240, 120, 70), Color.FromArgb(196, 72, 36)))
                g.FillPath(br, hb);
            using (var screw = new SolidBrush(Color.FromArgb(120, 60, 30)))
                g.FillEllipse(screw, 160, 44, 14, 14);
            using (var br = new SolidBrush(Color.FromArgb(255, 170, 120)))
                g.FillRectangle(br, 82, 34, 60, 6);

            // Düsenkörper (Sechskant) und Kegel – Messing
            using (var br = new LinearGradientBrush(new PointF(90, 0), new PointF(166, 0), Color.FromArgb(250, 212, 120), Color.FromArgb(176, 128, 44)))
            {
                g.FillRectangle(br, 90, 88, 76, 30);
                g.FillPolygon(br, new[] { new PointF(98, 118), new PointF(158, 118), new PointF(136, 156), new PointF(120, 156) });
                g.FillRectangle(br, 121, 154, 14, 10);
            }
            using (var pen = new Pen(Color.FromArgb(140, 100, 30), 3))
            {
                g.DrawLine(pen, 115, 90, 115, 116);
                g.DrawLine(pen, 141, 90, 141, 116);
            }
        }
        return bmp;
    }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static byte[] Dib(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        int maskRow = ((w + 31) / 32) * 4;
        var ms = new MemoryStream(); var bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
        bw.Write(0); bw.Write(w * h * 4 + maskRow * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = h - 1; y >= 0; y--)
            for (int x = 0; x < w; x++)
            {
                var c = b.GetPixel(x, y);
                bw.Write(c.B); bw.Write(c.G); bw.Write(c.R); bw.Write(c.A);
            }
        bw.Write(new byte[maskRow * h]);
        return ms.ToArray();
    }

    static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 256 };
        var images = new List<byte[]>();
        foreach (int s in sizes)
        {
            using (var bmp = Draw(s))
            {
                if (s == 256) { var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png); images.Add(ms.ToArray()); }
                else images.Add(Dib(bmp));
            }
        }
        using (var fs = File.Create(args[0]))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)0); bw.Write((byte)0); bw.Write((short)1); bw.Write((short)32);
                bw.Write(images[i].Length); bw.Write(offset);
                offset += images[i].Length;
            }
            foreach (var im in images) bw.Write(im);
        }
        if (args.Length > 1)
        {
            // Vorschau: alle Größen nebeneinander
            using (var sheet = new Bitmap(256 + 64 + 48 + 32 + 24 + 16 + 70, 256))
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(240, 240, 240)); int x = 0;
                foreach (int s in new[] { 256, 64, 48, 32, 24, 16 }) { using (var b = Draw(s)) g.DrawImage(b, x, 256 - s); x += s + 10; }
                sheet.Save(args[1], ImageFormat.Png);
            }
        }
    }
}
