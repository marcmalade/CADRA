using System.Collections.Immutable;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Lab;

internal static class CreativeInk
{
    public static void Draw(SKCanvas canvas, int width, int height, ImmutableArray<ArtMark> marks, SKImage? source = null,
        CancellationToken cancel = default)
    {
        if (marks.IsEmpty) return;
        canvas.SaveLayer();
        try
        {
            foreach (var mark in marks)
            {
                cancel.ThrowIfCancellationRequested();
                DrawMark(canvas, width, height, mark, source);
            }
        }
        finally { canvas.Restore(); }
    }

    private static void DrawMark(SKCanvas canvas, int width, int height, ArtMark mark, SKImage? source)
    {
        var color = WithOpacity(mark.Color, mark.Opacity);
        var radius = (float)(mark.Size * Math.Min(width, height) / 2);
        var points = mark.Points.Select(p => new SKPoint((float)(p.X * width), (float)(p.Y * height))).ToArray();
        var area = mark.Selection is { } selection
            ? new SKRect((float)(selection.X * width), (float)(selection.Y * height), (float)(selection.Right * width), (float)(selection.Bottom * height))
            : new SKRect(0, 0, width, height);
        canvas.Save();
        canvas.ClipRect(area);
        try
        {
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            if (mark.Tool == ArtTool.Fill)
                canvas.DrawRect(area, paint);
            else if (mark.Tool == ArtTool.Gradient)
            {
                var end = points.Length > 1 && points[^1] != points[0] ? points[^1] : new SKPoint(area.Right, area.Bottom);
                if (end == points[0]) end.X += 1;
                using var shader = SKShader.CreateLinearGradient(points[0], end,
                    [color, WithOpacity(mark.EndColor, mark.Opacity)], SKShaderTileMode.Clamp);
                paint.Shader = shader;
                canvas.DrawRect(area, paint);
            }
            else if (mark.Tool == ArtTool.Text)
            {
                using var typeface = SKTypeface.FromFamilyName("Segoe UI");
                using var font = new SKFont(typeface ?? SKTypeface.Default, Math.Max(1, radius * 2));
                var y = points[0].Y;
                foreach (var line in (mark.Text ?? "").Replace("\r", "").Split('\n'))
                {
                    canvas.DrawText(line, points[0].X, y, SKTextAlign.Left, font, paint);
                    y += font.Size * 1.2f;
                }
            }
            else if (mark.Tool == ArtTool.Eraser || mark.Tool == ArtTool.Brush && mark.Tip is BrushTip.Round or BrushTip.Pencil)
            {
                if (mark.Tool == ArtTool.Eraser)
                {
                    paint.BlendMode = SKBlendMode.DstOut;
                    paint.Color = SKColors.Black.WithAlpha((byte)Math.Round(255 * mark.Opacity));
                }
                Stroke(canvas, points, paint, mark.Tip == BrushTip.Pencil ? radius * .35f : radius);
            }
            else if (mark.Tool == ArtTool.Stamp)
                Dab(canvas, points[0], radius, mark.Tip, paint);
            else if (mark.Tool == ArtTool.Clone)
            {
                if (source is not null && mark.Sample is { } sample)
                    Clone(canvas, source, new((float)(sample.X * width), (float)(sample.Y * height)), points, radius, mark.Opacity);
            }
            else
                Scatter(canvas, points, radius, mark, paint);
        }
        finally { canvas.Restore(); }
    }

    private static SKColor WithOpacity(uint argb, double opacity)
    {
        var color = new SKColor(argb);
        return color.WithAlpha((byte)Math.Round(color.Alpha * opacity));
    }

    private static void Stroke(SKCanvas canvas, SKPoint[] points, SKPaint paint, float radius)
    {
        if (points.Length == 1)
        {
            canvas.DrawCircle(points[0], radius, paint);
            return;
        }
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeCap = SKStrokeCap.Round;
        paint.StrokeJoin = SKStrokeJoin.Round;
        paint.StrokeWidth = radius * 2;
        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        foreach (var p in points.AsSpan(1)) builder.LineTo(p);
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
    }

    private static void Scatter(SKCanvas canvas, SKPoint[] points, float radius, ArtMark mark, SKPaint paint)
    {
        var random = new Random(mark.Seed);
        var source = paint.Color;
        Dabs(points, radius, Add);
        void Add(SKPoint point)
        {
            if (mark.Tool != ArtTool.Spray && mark.Tip is not (BrushTip.Pastel or BrushTip.Dry))
            {
                Dab(canvas, point, radius, mark.Tip, paint);
                return;
            }
            var spray = mark.Tool == ArtTool.Spray;
            var grains = spray ? 32 : 18;
            for (var n = 0; n < grains; n++)
            {
                var a = random.NextSingle() * MathF.Tau;
                var length = MathF.Sqrt(random.NextSingle()) * radius;
                var r = radius * (spray ? .045f + random.NextSingle() * .08f : .065f + random.NextSingle() * .16f);
                paint.Color = source.WithAlpha((byte)(source.Alpha * (.28f + .45f * random.NextSingle())));
                canvas.DrawCircle(point.X + length * MathF.Cos(a), point.Y + length * MathF.Sin(a), r, paint);
            }
        }
    }

    private static void Clone(SKCanvas canvas, SKImage source, SKPoint sample, SKPoint[] points, float radius, double opacity)
    {
        var dx = points[0].X - sample.X;
        var dy = points[0].Y - sample.Y;
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(opacity * 255)) };
        canvas.SaveLayer(paint);
        try
        {
            Dabs(points, radius, point =>
            {
                using var circle = new SKPathBuilder();
                circle.AddCircle(point.X, point.Y, radius);
                using var clip = circle.Detach();
                canvas.Save();
                canvas.ClipPath(clip, antialias: true);
                canvas.DrawImage(source, dx, dy, new SKSamplingOptions(SKFilterMode.Linear));
                canvas.Restore();
            });
        }
        finally { canvas.Restore(); }
    }

    private static void Dabs(SKPoint[] points, float radius, Action<SKPoint> add)
    {
        var distance = 0f;
        var spacing = Math.Max(radius * .4f, 1);
        add(points[0]);
        var count = 1;
        for (var i = 1; i < points.Length && count < 3500; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            for (var pos = spacing - distance; pos <= length && count < 3500; pos += spacing, count++)
                add(new(a.X + dx * pos / length, a.Y + dy * pos / length));
            distance = (distance + length) % spacing;
        }
    }

    private static void Dab(SKCanvas canvas, SKPoint point, float r, BrushTip tip, SKPaint paint)
    {
        var (x, y) = (point.X, point.Y);
        switch (tip)
        {
            case BrushTip.Square:
                canvas.DrawRect(x - r, y - r, 2 * r, 2 * r, paint);
                break;
            case BrushTip.Chisel:
            case BrushTip.Leaf:
                canvas.Save();
                canvas.Translate(x, y);
                canvas.RotateDegrees(-32);
                if (tip == BrushTip.Chisel) canvas.DrawRoundRect(-r, -.28f * r, 2 * r, .56f * r, .15f * r, .15f * r, paint);
                else canvas.DrawOval(0, 0, r, .38f * r, paint);
                canvas.Restore();
                break;
            case BrushTip.Star:
            case BrushTip.Diamond:
            case BrushTip.Heart:
                using (var builder = new SKPathBuilder())
                {
                    if (tip == BrushTip.Heart)
                    {
                        builder.MoveTo(x, y + r);
                        builder.CubicTo(x - 2 * r, y - .45f * r, x - .45f * r, y - 1.55f * r, x, y - .42f * r);
                        builder.CubicTo(x + .45f * r, y - 1.55f * r, x + 2 * r, y - .45f * r, x, y + r);
                    }
                    else
                    {
                        var count = tip == BrushTip.Star ? 10 : 4;
                        for (var i = 0; i < count; i++)
                        {
                            var a = -MathF.PI / 2 + i * MathF.Tau / count;
                            var length = tip == BrushTip.Star && i % 2 != 0 ? .42f * r : r;
                            var p = new SKPoint(x + length * MathF.Cos(a), y + length * MathF.Sin(a));
                            if (i == 0) builder.MoveTo(p);
                            else builder.LineTo(p);
                        }
                    }
                    builder.Close();
                    using var path = builder.Detach();
                    canvas.DrawPath(path, paint);
                }
                break;
            default:
                canvas.DrawCircle(point, r, paint);
                break;
        }
    }
}
