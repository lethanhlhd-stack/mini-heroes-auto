using System;
using System.Drawing;
public class ScreenComparison {
 public static void Main(string[] args) {
  using (var a = new Bitmap(args[0])) using (var b = new Bitmap(args[1])) {
   int count = 0, minX = a.Width, minY = a.Height, maxX = -1, maxY = -1;
   for (int y = 0; y < a.Height; y++)
    for (int x = 0; x < a.Width; x++) {
     if (a.GetPixel(x, y).ToArgb() == b.GetPixel(x, y).ToArgb()) continue;
     count++; minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
    }
   Console.WriteLine("{0} changed pixels; bounds ({1},{2}) to ({3},{4})", count, minX, minY, maxX, maxY);
  }
 }
}
