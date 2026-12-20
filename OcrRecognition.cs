using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using AsyncStatus = Windows.Foundation.AsyncStatus;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal static class TextRecognition
{
    private static readonly Lazy<OcrEngine> Engine = new Lazy<OcrEngine>(CreateEngine);

    internal static string Normalize(string text)
    {
        var result = new StringBuilder();
        foreach (char character in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            char lower = char.ToLowerInvariant(character);
            result.Append(lower == 'đ' ? 'd' : lower);
        }
        return Regex.Replace(result.ToString(), @"[^\p{L}\p{Nd}]+", " ").Trim();
    }

    private static OcrEngine CreateEngine()
    {
        var languages = OcrEngine.AvailableRecognizerLanguages;
        var language = languages.FirstOrDefault(item => item.LanguageTag.StartsWith("vi", StringComparison.OrdinalIgnoreCase)) ??
            languages.FirstOrDefault(item => item.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ??
            languages.FirstOrDefault();
        var engine = language == null ? null : OcrEngine.TryCreateFromLanguage(language);
        if (engine == null) throw new InvalidOperationException("Windows chưa có ngôn ngữ OCR phù hợp.");
        return engine;
    }

    internal static Point? Find(Bitmap screen, string phrase, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var engine = Engine.Value;
        double scale = Math.Min(1.0, (double)OcrEngine.MaxImageDimension / Math.Max(screen.Width, screen.Height));
        int width = Math.Max(1, (int)(screen.Width * scale));
        int height = Math.Max(1, (int)(screen.Height * scale));
        string[] words = phrase.Split(' ');
        if (width == screen.Width && height == screen.Height) return FindInBitmap(engine, screen, words, token);
        using (var image = new Bitmap(width, height, PixelFormat.Format32bppArgb))
        {
            using (Graphics graphics = Graphics.FromImage(image))
                graphics.DrawImage(screen, new Rectangle(0, 0, width, height), 0, 0, screen.Width, screen.Height, GraphicsUnit.Pixel);
            Point? center = FindInBitmap(engine, image, words, token);
            if (!center.HasValue) return null;
            return new Point(Math.Min(screen.Width - 1, center.Value.X * screen.Width / width),
                Math.Min(screen.Height - 1, center.Value.Y * screen.Height / height));
        }
    }

    private static Point? FindInBitmap(OcrEngine engine, Bitmap image, string[] words, CancellationToken token)
    {
        int width = image.Width, height = image.Height;
        byte[] bytes = ReadPixels(image);

        Point? center;
        int matches = CountMatches(engine, bytes, width, height, words, token, out center);
        if (matches > 1) return null;
        if (matches == 1) return center;

        // Highlight bright lettering against variable game backgrounds.
        for (int i = 0; i < bytes.Length; i += 4)
        {
            if ((i & 0xFFFF) == 0) token.ThrowIfCancellationRequested();
            int lightness = (bytes[i + 2] * 3 + bytes[i + 1] * 6 + bytes[i]) / 10;
            bytes[i] = bytes[i + 1] = bytes[i + 2] = lightness >= 200 ? (byte)0 : (byte)255;
        }
        return CountMatches(engine, bytes, width, height, words, token, out center) == 1 ? center : null;
    }

    internal static string ReadText(Bitmap image, CancellationToken token)
    {
        var result = Recognize(Engine.Value, ReadPixels(image), image.Width, image.Height, token);
        return string.Join(" ", result.Lines.Select(line => line.Text));
    }

    private static byte[] ReadPixels(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        var bytes = new byte[width * height * 4];
        var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (bits.Stride == width * 4) Marshal.Copy(bits.Scan0, bytes, 0, bytes.Length);
            else
                for (int y = 0; y < height; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), bytes, y * width * 4, width * 4);
        }
        finally { image.UnlockBits(bits); }
        return bytes;
    }

    private static int CountMatches(OcrEngine engine, byte[] bytes, int width, int height, string[] target,
        CancellationToken token, out Point? center)
    {
        center = null;
        int count = 0;
        foreach (var line in Recognize(engine, bytes, width, height, token).Lines)
        {
            var words = new List<KeyValuePair<string, Windows.Foundation.Rect>>();
            foreach (var word in line.Words)
                foreach (string part in Normalize(word.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    words.Add(new KeyValuePair<string, Windows.Foundation.Rect>(part, word.BoundingRect));
            for (int i = 0; i <= words.Count - target.Length; i++)
            {
                int matched = 0;
                while (matched < target.Length && target[matched] == words[i + matched].Key) matched++;
                if (matched != target.Length) continue;
                var first = words[i].Value;
                double left = first.Left, top = first.Top, right = first.Right, bottom = first.Bottom;
                for (int word = i + 1; word < i + target.Length; word++)
                {
                    var bounds = words[word].Value;
                    left = Math.Min(left, bounds.Left);
                    top = Math.Min(top, bounds.Top);
                    right = Math.Max(right, bounds.Right);
                    bottom = Math.Max(bottom, bounds.Bottom);
                }
                center = new Point((int)((left + right) / 2), (int)((top + bottom) / 2));
                if (++count > 1) return count;
            }
        }
        return count;
    }

    private static OcrResult Recognize(OcrEngine engine, byte[] bytes, int width, int height, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using (var writer = new DataWriter())
        {
            writer.WriteBytes(bytes);
            using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8,
                width, height, BitmapAlphaMode.Ignore))
            {
                var operation = engine.RecognizeAsync(bitmap);
                try
                {
                    while (operation.Status == AsyncStatus.Started)
                    {
                        if (!token.WaitHandle.WaitOne(10)) continue;
                        operation.Cancel();
                        token.ThrowIfCancellationRequested();
                    }
                    token.ThrowIfCancellationRequested();
                    return operation.GetResults();
                }
                finally { operation.Close(); }
            }
        }
    }
}

internal sealed class ScreenMatcher
{
    private readonly ScreenTemplate image;
    private readonly string phrase;
    private bool ocrUnavailable;

    internal ScreenMatcher(MissionStep step)
    {
        image = new ScreenTemplate(step);
        phrase = step.RecognizeText ? TextRecognition.Normalize(step.TextToFind) : "";
    }

    internal Point? Find(Bitmap screen, CancellationToken token, Action<string> log, out double percent, bool firstMatch = false)
    {
        Point? match = image.Find(screen, token, out percent, firstMatch);
        if (match.HasValue || phrase.Length == 0 || ocrUnavailable) return match;

        match = FindText(screen, token, log);
        token.ThrowIfCancellationRequested();
        if (match.HasValue) percent = double.NaN;
        return match;
    }

    private Point? FindText(Bitmap screen, CancellationToken token, Action<string> log)
    {
        try { return TextRecognition.Find(screen, phrase, token); }
        catch (Exception error)
        {
            if (!(error is COMException || error is InvalidOperationException || error is NotSupportedException ||
                error is TypeLoadException || error is System.IO.FileNotFoundException)) throw;
            token.ThrowIfCancellationRequested();
            ocrUnavailable = true;
            log("Không dùng được nhận dạng văn bản. Tiếp tục dò ảnh. " + error.Message);
            return null;
        }
    }
}
