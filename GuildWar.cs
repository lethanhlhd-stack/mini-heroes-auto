using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

internal static class GuildWar
{
    internal const string Siege = "guild-siege";
    internal const string Attack = "guild-attack";
    internal const string SiegeLabel = "Băng Kết Vương Tọa · Công thành";
    internal const string AttackLabel = "Băng Kết Vương Tọa · Công";
    internal const string OpenTarget = "Mở bảng Tiến Công của mục tiêu trong Băng Kết Vương Tọa.";

    internal static bool IsAction(string action)
    {
        return action == Siege || action == Attack;
    }

    internal static string Label(string action)
    {
        return action == Siege ? SiegeLabel : AttackLabel;
    }

    internal static string Button(string action)
    {
        return action == Siege ? "Công thành" : "Công";
    }

    internal static void Check(Adb adb, string serial, string action, Action<string> log, CancellationToken token)
    {
        using (Bitmap screen = adb.Screenshot(serial, token))
        {
            Point point = RequireButton(screen, action, token);
            log("Đã nhận diện nút “" + Button(action) + "” tại (" + point.X + ", " + point.Y + ").");
        }
    }

    internal static void Run(Adb adb, string serial, string action, Action<string> log, CancellationToken token)
    {
        Point point;
        using (Bitmap screen = adb.Screenshot(serial, token))
            point = RequireButton(screen, action, token);

        adb.Send(serial, new MissionStep { Action = "tap" }, point, token);
        log("Đã gửi “" + Button(action) + "”. Đang xác nhận phản hồi trong game.");

        PlaybackControl.Wait(250, token);
        var clock = Stopwatch.StartNew();
        int timeout = action == Siege ? 12 : 45;
        while (clock.Elapsed.TotalSeconds < timeout)
        {
            using (Bitmap screen = adb.Screenshot(serial, token))
            {
                string state = ReadNormalized(screen, token);
                ThrowIfBlocked(state);
                if (Has(state, "ban da tu tran") || Has(state, "da tu tran"))
                    throw new InvalidOperationException("Robo đã tử trận. Hãy kiểm tra nút Hồi sinh trong game.");

                if (action == Attack && (Has(state, "chien thang") || Has(state, "that bai")) &&
                    (Has(state, "dau de dong") || Has(state, "dau de d6ng") || Has(state, "hoi sinh")))
                {
                    log("Đã thấy bảng kết quả giao chiến.");
                    return;
                }
                if (action == Siege && Has(state, "huy cong thanh"))
                {
                    log("Game đang hiển thị tùy chọn Hủy công thành. Lệnh Công thành đã được nhận.");
                    return;
                }
            }
            PlaybackControl.Wait(600, token);
        }
        throw new InvalidOperationException("Đã gửi “" + Button(action) +
            "” nhưng chưa xác nhận được phản hồi. Hãy kiểm tra trạng thái trên LDPlayer.");
    }

    private static Point RequireButton(Bitmap screen, string action, CancellationToken token)
    {
        string state = ReadNormalized(screen, token);
        ThrowIfBlocked(state);
        if (Has(state, "da tu tran"))
            throw new InvalidOperationException("Robo đã tử trận. Hãy kiểm tra nút Hồi sinh trong game.");
        if (!Has(state, "tien cong") || (!Has(state, "diem cu diem") && !Has(state, "hanh quan")))
            throw new InvalidOperationException(OpenTarget);

        Point? match = null;
        const int width = 240;
        int height = Math.Max(1, screen.Height * width / screen.Width);
        using (var sample = new Bitmap(screen, width, height))
        {
            for (int y = height / 9; y < height * 7 / 8; y++)
            {
                token.ThrowIfCancellationRequested();
                int left, right;
                if (!FindGreenRow(sample, y, out left, out right)) continue;

                int top = y, bottom = y;
                int edge = left + (right - left) / 8;
                while (bottom + 1 < height && IsGreen(sample.GetPixel(edge, bottom + 1))) bottom++;
                y = bottom;
                int buttonHeight = bottom - top + 1;
                if (buttonHeight < 12 || buttonHeight > 49) continue;

                Rectangle area = Rectangle.FromLTRB(
                    (left + 2) * screen.Width / width, (top + 2) * screen.Height / height,
                    (right - 2) * screen.Width / width, (bottom - 1) * screen.Height / height);
                using (Bitmap button = screen.Clone(area, screen.PixelFormat))
                {
                    if (ReadButton(button, token) != TextRecognition.Normalize(Button(action))) continue;
                }
                if (match.HasValue)
                    throw new InvalidOperationException("Có nhiều nút trùng tên. Hãy mở lại bảng của mục tiêu.");
                match = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
            }
        }
        if (!match.HasValue)
            throw new InvalidOperationException("Chưa thấy nút “" + Button(action) + "” khả dụng trong bảng mục tiêu.");
        return match.Value;
    }

    private static bool FindGreenRow(Bitmap image, int y, out int left, out int right)
    {
        left = 0;
        right = 0;
        int run = 0;
        for (int x = image.Width * 45 / 100; x < image.Width; x++)
        {
            run = IsGreen(image.GetPixel(x, y)) ? run + 1 : 0;
            if (run < image.Width * 17 / 100) continue;
            left = x - run + 1;
            while (x + 1 < image.Width && IsGreen(image.GetPixel(x + 1, y))) x++;
            right = x;
            return true;
        }
        return false;
    }

    private static bool IsGreen(Color pixel)
    {
        return pixel.G >= 137 && pixel.R >= 48 && pixel.G - pixel.R >= 45 && pixel.G - pixel.B >= 85;
    }

    private static string ReadButton(Bitmap button, CancellationToken token)
    {
        using (var text = new Bitmap(button, 300, 100))
        {
            for (int y = 0; y < text.Height; y++)
            {
                token.ThrowIfCancellationRequested();
                for (int x = 0; x < text.Width; x++)
                {
                    Color pixel = text.GetPixel(x, y);
                    bool label = x >= 30 && x < 270 && y >= 15 && y < 85 &&
                        pixel.R > 195 && pixel.G > 195 && pixel.B > 190;
                    text.SetPixel(x, y, label ? Color.Black : Color.White);
                }
            }
            return ReadNormalized(text, token);
        }
    }

    private static string ReadNormalized(Bitmap bitmap, CancellationToken token)
    {
        return TextRecognition.Normalize(TextRecognition.ReadText(bitmap, token));
    }

    private static bool Has(string text, string phrase)
    {
        return (" " + text + " ").Contains(" " + phrase + " ");
    }

    private static void ThrowIfBlocked(string text)
    {
        if (Has(text, "hay huy cong thanh truoc"))
            throw new InvalidOperationException("Game báo “Hãy hủy công thành trước”.");
        if (Has(text, "loi diem bat dau"))
            throw new InvalidOperationException("Game báo “Lỗi điểm bắt đầu”.");
    }
}
