using System.IO;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Preparation;

public static class CutoutRenderer
{
    public static int DecodeEdge(Photo photo, int edge, double fraction = 1)
    {
        var source = Math.Max(photo.Width, photo.Height);
        var pixelBudget = (int)Math.Sqrt(16_000_000d * source / Math.Min(photo.Width, photo.Height));
        var cropped = Math.Max(photo.CutoutWidth, photo.CutoutHeight);
        return Math.Max(1, (int)Math.Min(Math.Ceiling(edge * (source / cropped) / fraction), Math.Min(source, pixelBudget)));
    }

    public static SKBitmap Apply(SKBitmap bitmap, PhotoCutout cutout)
    {
        var crop = cutout.Crop.In(new Box(0, 0, bitmap.Width, bitmap.Height));
        var width = Math.Max(1, (int)Math.Round(crop.W));
        var height = Math.Max(1, (int)Math.Round(crop.H));
        using var color = bitmap.ColorSpace;
        var output = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul, color));
        try
        {
            using var canvas = new SKCanvas(output);
            canvas.Clear(SKColors.Transparent);
            using var path = Combine(cutout.Masks, new(0, 0, width, height));
            if (path is not null) canvas.ClipPath(path, antialias: true);
            using var image = SKImage.FromBitmap(bitmap);
            var sampling = new SKSamplingOptions(SKFilterMode.Linear);
            if (cutout.Tiles is not { Length: > 0 } tiles)
            {
                canvas.DrawImage(image, Rect(crop), new SKRect(0, 0, width, height), sampling);
                return output;
            }
            foreach (var tile in tiles)
            {
                var (source, target) = TileLayout(tile, crop, new(0, 0, width, height));
                canvas.Save();
                if (tile.Mask is { } mask)
                {
                    using var outline = Path(mask, target);
                    canvas.ClipPath(outline, antialias: true);
                }
                canvas.DrawImage(image, Rect(source), Rect(target), sampling);
                canvas.Restore();
            }
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    private static (Box Source, Box Target) TileLayout(CutoutTile tile, Box crop, Box output)
    {
        var source = tile.Source.In(crop);
        return (source, tile.Destination.In(output).Fit(source.Aspect));
    }

    internal static SKPath Silhouette(PhotoCutout cutout, Box area)
    {
        using var builder = new SKPathBuilder();
        if (cutout.Tiles is not { Length: > 0 } tiles)
        {
            if (Combine(cutout.Masks, area) is { } silhouette) return silhouette;
            builder.AddRect(Rect(area));
            return builder.Detach();
        }
        using var mask = Combine(cutout.Masks, area);
        var result = new SKPath();
        try
        {
            foreach (var tile in tiles)
            {
                var (_, target) = TileLayout(tile, area, area);
                using var rect = new SKPathBuilder();
                rect.AddRect(Rect(target));
                using var bounds = rect.Detach();
                using var shape = tile.Mask is { } local ? Path(local, target) : null;
                using var clipped = shape?.Op(bounds, SKPathOp.Intersect);
                var united = result.Op(clipped ?? bounds, SKPathOp.Union) ?? throw new InvalidDataException("Contour de tuile invalide.");
                result.Dispose();
                result = united;
            }
            return mask is null ? new SKPath(result) : result.Op(mask, SKPathOp.Intersect) ??
                throw new InvalidDataException("Contour de mosaïque invalide.");
        }
        finally { result.Dispose(); }
    }

    public static SKPath? Combine(IReadOnlyList<CutoutMask> masks, Box area)
    {
        if (masks.Count == 0) return null;
        var result = Path(masks[0], area);
        try
        {
            foreach (var mask in masks.Skip(1))
            {
                using var layer = Path(mask, area);
                var next = result.Op(layer, mask.Operation switch
                {
                    CutoutOperation.Subtract => SKPathOp.Difference,
                    CutoutOperation.Intersect => SKPathOp.Intersect,
                    _ => SKPathOp.Union
                }) ?? throw new InvalidDataException("Cette combinaison de formes ne peut pas être calculée.");
                result.Dispose();
                result = next;
            }
            using var clip = new SKPathBuilder();
            clip.AddRect(Rect(area));
            using var bounds = clip.Detach();
            return result.Op(bounds, SKPathOp.Intersect) ?? throw new InvalidDataException("Masque de découpe invalide.");
        }
        finally { result.Dispose(); }
    }

    internal static SKPath Path(CutoutMask mask, Box area)
    {
        var b = mask.Bounds.In(area);
        using var path = new SKPathBuilder();
        float X(double x) => (float)(b.X + b.W * x);
        float Y(double y) => (float)(b.Y + b.H * y);
        void Move(double x, double y) => path.MoveTo(X(x), Y(y));
        void Curve(double x1, double y1, double x2, double y2, double x, double y) =>
            path.CubicTo(X(x1), Y(y1), X(x2), Y(y2), X(x), Y(y));
        void Polygon(IEnumerable<CutoutVertex> points)
        {
            var vertices = points.ToArray();
            Move(vertices[0].X, vertices[0].Y);
            foreach (var p in vertices.Skip(1)) path.LineTo(X(p.X), Y(p.Y));
            path.Close();
        }

        switch (mask.Shape)
        {
            case CutoutShape.Rectangle: path.AddRect(Rect(b)); break;
            case CutoutShape.Rounded:
                var radius = (float)(Math.Min(b.W, b.H) * mask.Roundness / 2);
                path.AddRoundRect(Rect(b), radius, radius);
                break;
            case CutoutShape.Ellipse: path.AddOval(Rect(b)); break;
            case CutoutShape.Star:
            case CutoutShape.Diamond:
            case CutoutShape.Hexagon:
                var count = mask.Shape == CutoutShape.Star ? mask.Detail * 2 : mask.Shape == CutoutShape.Diamond ? 4 : 6;
                Polygon(Enumerable.Range(0, count).Select(i =>
                {
                    var angle = -Math.PI / 2 + Math.Tau * i / count;
                    var r = mask.Shape == CutoutShape.Star && i % 2 == 1 ? mask.Roundness / 2 : .5;
                    return new CutoutVertex(.5 + r * Math.Cos(angle), .5 + r * Math.Sin(angle));
                })); break;
            case CutoutShape.Heart:
                Move(.5, .95);
                Curve(.32, .80, 0, .55, .015, .30);
                Curve(.025, .03, .32, -.02, .5, .19);
                Curve(.68, -.02, .975, .03, .985, .30);
                Curve(1, .55, .68, .80, .5, .95);
                path.Close(); break;
            case CutoutShape.Cloud:
                Move(.235, .84);
                Curve(.02, .84, -.03, .53, .17, .43);
                Curve(.10, .21, .35, .08, .49, .24);
                Curve(.57, .04, .85, .09, .88, .40);
                Curve(1.06, .42, 1.04, .83, .83, .84);
                path.LineTo(X(.235), Y(.84));
                path.Close(); break;
            case CutoutShape.Grains:
                var columns = (int)Math.Ceiling(Math.Sqrt(mask.Detail * 1.5));
                var rows = (int)Math.Ceiling((double)mask.Detail / columns);
                for (var i = 0; i < mask.Detail; i++)
                {
                    var cx = (i % columns + .5) / columns + .09 / columns * Math.Sin((i + 1) * 5);
                    var cy = (i / columns + .5) / rows + .125 / rows * Math.Cos((i + 1) * 5);
                    var rx = (.27 + mask.Roundness * .19) / columns;
                    var ry = (.29 + mask.Roundness * .20) / rows;
                    path.AddOval(new SKRect(X(cx - rx), Y(cy - ry), X(cx + rx), Y(cy + ry)));
                }
                break;
            case CutoutShape.FreePath: Polygon(mask.Vertices!.Value); break;
        }
        var shape = path.Detach();
        if (mask.Angle == 0) return shape;
        using (shape)
        using (var rotated = new SKPathBuilder())
        {
            rotated.AddPath(shape, SKMatrix.CreateRotationDegrees((float)mask.Angle, (float)b.CenterX, (float)b.CenterY));
            return rotated.Detach();
        }
    }

    private static SKRect Rect(Box b) => new((float)b.X, (float)b.Y, (float)b.Right, (float)b.Bottom);
}
