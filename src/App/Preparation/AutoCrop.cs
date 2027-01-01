using Cadra.Core;
using SkiaSharp;

namespace Cadra.Preparation;

public static class AutoCrop
{
    private readonly record struct Edge(int Depth, bool Neutral, double Agreement);

    public static Box Detect(SKBitmap image, bool screenshot = false)
    {
        if (image.Width < 24 || image.Height < 24) return PhotoCutout.Unit;
        var pixels = image.Pixels;
        var w = image.Width;
        var h = image.Height;
        var left = Find(w, h, (line, p) => pixels[p * w + line]);
        var right = Find(w, h, (line, p) => pixels[p * w + w - 1 - line]);
        var top = Find(h, w, (line, p) => pixels[line * w + p]);
        var bottom = Find(h, w, (line, p) => pixels[(h - 1 - line) * w + p]);

        var horizontalEdges = (left.Depth > 0 ? 1 : 0) + (right.Depth > 0 ? 1 : 0);
        var verticalEdges = (top.Depth > 0 ? 1 : 0) + (bottom.Depth > 0 ? 1 : 0);
        var l = Accepted(left, w, horizontalEdges, verticalEdges);
        var r = Accepted(right, w, horizontalEdges, verticalEdges);
        var t = Accepted(top, h, verticalEdges, horizontalEdges);
        var b = Accepted(bottom, h, verticalEdges, horizontalEdges);
        if (w - l - r < w * .45 || h - t - b < h * .45) return PhotoCutout.Unit;
        return new((double)l / w, (double)t / h, (double)(w - l - r) / w, (double)(h - t - b) / h);

        int Accepted(Edge edge, int size, int onAxis, int crossAxis)
        {
            if (edge.Depth <= 2) return edge.Depth;
            if (edge.Neutral && (crossAxis > 0 || onAxis > 1 || edge.Agreement > (screenshot ? .53 : .75)))
                return edge.Depth;
            if (onAxis > 1 && crossAxis > 0) return edge.Depth;
            return edge.Depth <= size * .035 && edge.Agreement > .78 ? edge.Depth : 0;
        }

        Edge Find(int length, int across, Func<int, int, SKColor> pixel)
        {
            var sample = Math.Min(across, 112);
            var start = across * .12;
            var span = across - 1 - 2 * start;
            int At(int i) => (int)Math.Round(start + span * i / (sample - 1));
            var colors = Enumerable.Range(0, sample).Select(i => pixel(0, At(i))).ToArray();
            static int Key(SKColor color) => color.Alpha < 30 ? -1 :
                (color.Red >> 5) << 6 | (color.Green >> 5) << 3 | (color.Blue >> 5);
            var background = colors.GroupBy(Key).OrderByDescending(g => g.Count()).First().First();
            var neutral = IsNeutral(background);
            var last = Math.Min(length - 5, (int)(length * (screenshot ? .35 : .29)));
            var match = new double[last + 5];
            var plain = new double[last + 5];
            for (var i = 0; i < match.Length; i++)
            {
                for (var j = 0; j < sample; j++) colors[j] = pixel(i, At(j));
                match[i] = (double)colors.Count(c => Similar(c, background)) / sample;
                if (screenshot)
                {
                    var band = colors.GroupBy(Key).OrderByDescending(g => g.Count()).First();
                    plain[i] = IsNeutral(band.First()) ? (double)band.Count() / sample : 0;
                }
            }

            Edge best = default;
            var bestScore = .0;
            var outer = 0d;
            for (var i = 1; i <= last; i++)
            {
                outer += screenshot ? Math.Max(match[i - 1], plain[i - 1]) : match[i - 1];
                var purity = outer / i;
                if (purity < (screenshot ? .63 : .75)) break;
                var before = screenshot ? Math.Max(match[i - 1], plain[i - 1]) : match[i - 1];
                var after = (match[i + 1] + match[i + 2] + match[i + 3]) / 3;
                if (after > .52 || before - after < .29 || before < .60) continue;
                var seam = 0;
                for (var j = 0; j < sample; j++)
                    if (!Similar(pixel(i - 1, At(j)), pixel(i + 1, At(j)))) seam++;
                var change = (double)seam / sample;
                var interior = screenshot ? (plain[i + 1] + plain[i + 2] + plain[i + 3]) / 3 : 0;
                if (change < (screenshot ? .49 : .56) || screenshot && i > 3 && interior > .86) continue;
                var score = change * .55 + (before - after) * .35 + purity * .10;
                if (score > bestScore + .015)
                {
                    var depth = match[i] > .66 && i + 1 <= last ? i + 1 : i;
                    best = new(depth, neutral, change);
                    bestScore = score;
                }
            }
            return best;
        }
    }

    private static bool IsNeutral(SKColor c)
    {
        var lo = Math.Min(c.Red, Math.Min(c.Green, c.Blue));
        var hi = Math.Max(c.Red, Math.Max(c.Green, c.Blue));
        return c.Alpha < 30 || hi - lo < 22 && (lo > 174 || hi < 85 || hi - lo <= 8);
    }

    private static bool Similar(SKColor a, SKColor b) =>
        a.Alpha < 30 && b.Alpha < 30 || Math.Abs(a.Alpha - b.Alpha) < 30 &&
        Math.Abs(a.Red - b.Red) <= 27 && Math.Abs(a.Green - b.Green) <= 27 && Math.Abs(a.Blue - b.Blue) <= 27;
}
