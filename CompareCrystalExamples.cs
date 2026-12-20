using System;
using System.Drawing;
using System.Threading;

internal static class CompareCrystalExamples
{
    private static void Main(string[] args)
    {
        using (var dark = new Bitmap(args[0]))
        using (var bright = new Bitmap(args[1]))
        {
            Verify(dark, bright, "dark");
            Verify(bright, dark, "bright");
        }
    }

    private static void Verify(Bitmap source, Bitmap other, string label)
    {
        var frame = new Rectangle(8, 14, 123, 124);
        var step = new MissionStep {
            Action = "find", Width = source.Width, Height = source.Height,
            TemplateWidth = frame.Width, TemplateHeight = frame.Height,
            Template = ScreenTemplate.Capture(source, frame), MatchPercent = 90
        };
        double inner, cross;
        bool same = new ScreenTemplate(step).Find(source, CancellationToken.None, out inner).HasValue;
        bool switched = new ScreenTemplate(step).Find(other, CancellationToken.None, out cross).HasValue;
        Console.WriteLine("{0} sample ({1}x{2}): same-state match={3} at {4:0.#}%, other-state match={5}",
            label, source.Width, source.Height, same, inner, switched);
        if (!same || inner != 100 || switched) throw new InvalidOperationException("The example states did not separate at 90%.");
    }
}
