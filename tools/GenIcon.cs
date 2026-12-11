using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class GenIcon
{
    private static Bitmap RenderIconBitmap(int sz)
    {
        var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = Math.Max(1f, sz * 0.06f);
            var rect = new RectangleF(pad, pad, sz - 2f * pad, sz - 2f * pad);
            float rad = sz * 0.22f;

            using (var path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, rad * 2f, rad * 2f, 180f, 90f);
                path.AddArc(rect.Right - rad * 2f, rect.Y, rad * 2f, rad * 2f, 270f, 90f);
                path.AddArc(rect.Right - rad * 2f, rect.Bottom - rad * 2f, rad * 2f, rad * 2f, 0f, 90f);
                path.AddArc(rect.X, rect.Bottom - rad * 2f, rad * 2f, rad * 2f, 90f, 90f);
                path.CloseFigure();

                using (var bgBrush = new LinearGradientBrush(rect, Color.FromArgb(255, 18, 26, 48), Color.FromArgb(255, 10, 13, 20), 45f))
                    g.FillPath(bgBrush, path);

                using (var borderPen = new Pen(Color.FromArgb(130, 91, 140, 255), Math.Max(1f, sz * 0.04f)))
                    g.DrawPath(borderPen, path);
            }

            float arcPad = sz * 0.22f;
            var arcRect = new RectangleF(arcPad, arcPad, sz - 2f * arcPad, sz - 2f * arcPad);
            using (var trackPen = new Pen(Color.FromArgb(55, 255, 255, 255), Math.Max(1.5f, sz * 0.08f)))
            {
                trackPen.StartCap = LineCap.Round;
                trackPen.EndCap = LineCap.Round;
                g.DrawArc(trackPen, arcRect, 135f, 270f);
            }

            var gradRect = RectangleF.Inflate(arcRect, sz * 0.08f, sz * 0.08f);
            using (var arcBrush = new LinearGradientBrush(gradRect, Color.FromArgb(255, 91, 140, 255), Color.FromArgb(255, 46, 230, 166), 0f))
            {
                arcBrush.WrapMode = WrapMode.TileFlipXY;
                using (var arcPen = new Pen(arcBrush, Math.Max(1.5f, sz * 0.085f)))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawArc(arcPen, arcRect, 135f, 210f);
                }
            }

            using (var pPen = new Pen(Color.FromArgb(255, 46, 230, 166), Math.Max(1.3f, sz * 0.065f)))
            {
                pPen.LineJoin = LineJoin.Round;
                pPen.StartCap = LineCap.Round;
                pPen.EndCap = LineCap.Round;
                var pts = new[]
                {
                    new PointF(sz * 0.28f, sz * 0.54f),
                    new PointF(sz * 0.40f, sz * 0.54f),
                    new PointF(sz * 0.47f, sz * 0.36f),
                    new PointF(sz * 0.55f, sz * 0.66f),
                    new PointF(sz * 0.62f, sz * 0.48f),
                    new PointF(sz * 0.72f, sz * 0.48f)
                };
                g.DrawLines(pPen, pts);
            }
        }
        return bmp;
    }

    private static byte[] EncodeDib32(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bgraTopDown = new byte[w * h * 4];
        try
        {
            for (int y = 0; y < h; y++)
            {
                IntPtr srcRow = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(srcRow, bgraTopDown, y * w * 4, w * 4);
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        int andRowBytes = ((w + 31) / 32) * 4;
        int andMaskSize = andRowBytes * h;

        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            // BITMAPINFOHEADER (40 bytes)
            bw.Write((uint)40);
            bw.Write((int)w);
            bw.Write((int)(h * 2)); // XOR + AND mask height
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0); // BI_RGB
            bw.Write((uint)(w * h * 4 + andMaskSize));
            bw.Write((int)0);
            bw.Write((int)0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            // Bottom-up BGRA pixels
            for (int y = h - 1; y >= 0; y--)
                bw.Write(bgraTopDown, y * w * 4, w * 4);

            // 1-bpp AND mask (0 = use alpha channel)
            byte[] andRow = new byte[andRowBytes];
            for (int y = h - 1; y >= 0; y--)
            {
                Array.Clear(andRow, 0, andRow.Length);
                for (int x = 0; x < w; x++)
                {
                    byte alpha = bgraTopDown[(y * w + x) * 4 + 3];
                    if (alpha == 0)
                        andRow[x >> 3] |= (byte)(0x80 >> (x & 7));
                }
                bw.Write(andRow, 0, andRow.Length);
            }

            return ms.ToArray();
        }
    }

    public static void Main(string[] args)
    {
        string outIco = args[0];
        string outPng = args.Length >= 2 ? args[1] : null;
        int[] sizes = new[] { 16, 32, 48, 64, 256 };
        var frames = new List<byte[]>();

        foreach (int sz in sizes)
        {
            using (Bitmap bmp = RenderIconBitmap(sz))
            {
                if (sz == 256)
                {
                    if (!string.IsNullOrEmpty(outPng))
                    {
                        string dir = Path.GetDirectoryName(outPng);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        bmp.Save(outPng, ImageFormat.Png);
                    }
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        frames.Add(ms.ToArray());
                    }
                }
                else
                {
                    frames.Add(EncodeDib32(bmp));
                }
            }
        }

        using (var fs = new FileStream(outIco, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                byte[] data = frames[i];
                bw.Write((byte)(sz == 256 ? 0 : sz));
                bw.Write((byte)(sz == 256 ? 0 : sz));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)data.Length);
                bw.Write((uint)offset);
                offset += data.Length;
            }
            foreach (byte[] data in frames)
                bw.Write(data);
        }
    }
}
