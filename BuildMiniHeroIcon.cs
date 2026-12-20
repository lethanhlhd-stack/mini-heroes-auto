using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class BuildMiniHeroIcon
{
    private static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

    private static void Main(string[] args)
    {
        var frames = new List<byte[]>();
        using (var source = new Bitmap(args[0]))
        {
            if (source.Width != source.Height || source.GetPixel(0, 0).A != 0 || source.GetPixel(source.Width / 2, source.Height / 2).A < 240)
                throw new InvalidDataException("Expected a square image with a transparent background.");
            foreach (int size in Sizes)
            using (var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(frame))
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.DrawImage(source, new Rectangle(0, 0, size, size));
                }
                frames.Add(size == 256 ? EncodePng(frame) : EncodeDib(frame));
            }
        }

        using (var output = new BinaryWriter(File.Create(args[1])))
        {
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)Sizes.Length);
            int offset = 6 + 16 * Sizes.Length;
            for (int index = 0; index < Sizes.Length; index++)
            {
                byte dimension = Sizes[index] == 256 ? (byte)0 : (byte)Sizes[index];
                output.Write(dimension);
                output.Write(dimension);
                output.Write((ushort)0);
                output.Write((ushort)1);
                output.Write((ushort)32);
                output.Write(frames[index].Length);
                output.Write(offset);
                offset += frames[index].Length;
            }
            foreach (byte[] frame in frames) output.Write(frame);
        }
    }

    private static byte[] EncodeDib(Bitmap bitmap)
    {
        int size = bitmap.Width;
        int maskStride = ((size + 31) / 32) * 4;
        using (var stream = new MemoryStream())
        using (var frame = new BinaryWriter(stream))
        {
            frame.Write(40);
            frame.Write(size);
            frame.Write(size * 2);
            frame.Write((ushort)1);
            frame.Write((ushort)32);
            frame.Write(0);
            frame.Write(size * size * 4 + size * maskStride);
            for (int i = 0; i < 4; i++) frame.Write(0);
            var mask = new byte[size * maskStride];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Color color = bitmap.GetPixel(x, size - 1 - y);
                frame.Write(color.B);
                frame.Write(color.G);
                frame.Write(color.R);
                frame.Write(color.A);
                if (color.A == 0) mask[y * maskStride + x / 8] |= (byte)(128 >> (x % 8));
            }
            frame.Write(mask);
            return stream.ToArray();
        }
    }

    private static byte[] EncodePng(Bitmap bitmap)
    {
        using (var stream = new MemoryStream())
        {
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }
}
