using Cadra.Core;
using Cadra.Lab;
using Cadra.Preparation;
using SkiaSharp;

namespace Cadra;

public static partial class PageRenderer
{
    public static Cell[] LayerOrder(Page page) => Geometry.Cells(page)
        .OrderBy(c => page.Placements.GetValueOrDefault(c.Id)?.Stack ?? 0).ToArray();

    public static LayerStyle? EffectiveLayer(Placement? placement, Photo? photo) => placement?.Layer ??
        (photo?.Cutout is not null ? LayerStyle.Cutout : null);

    public static Box ContentBounds(Cell cell, Placement? placement, Photo? photo, ResolvedDevelopment? recipe)
    {
        if (EffectiveLayer(placement, photo) is null) return cell.Outer;
        using var path = VisiblePath(cell, placement, photo, recipe);
        var b = path.TightBounds;
        return new(b.Left, b.Top, b.Width, b.Height);
    }

    public static SKPath VisiblePath(Cell cell, Placement? placement, Photo? photo, ResolvedDevelopment? recipe,
        bool includeRotation = true)
    {
        var layer = EffectiveLayer(placement, photo);
        var path = layer is null or { Backdrop: true } || photo is null || placement is null
            ? PathFor(cell.Outer, cell.Style) : PhotoOutline(cell, placement, photo, recipe);
        if (!includeRotation || layer is not { Rotation: not 0 }) return path;
        using (path)
            return TransformPath(path, SKMatrix.CreateRotationDegrees((float)layer.Rotation,
                (float)cell.Bounds.CenterX, (float)cell.Bounds.CenterY));
    }

    internal static bool PhotoContains(Project project, Page page, Cell cell, Placement placement, Photo photo,
        double x, double y)
    {
        var layer = EffectiveLayer(placement, photo);
        if (layer is { Opacity: 0 }) return false;
        if (layer is { Rotation: not 0 })
        {
            var cx = cell.Bounds.CenterX;
            var cy = cell.Bounds.CenterY;
            var (sin, cos) = Math.SinCos(-layer.Rotation * Math.PI / 180);
            (x, y) = (cx + (x - cx) * cos - (y - cy) * sin, cy + (x - cx) * sin + (y - cy) * cos);
        }
        if (!cell.Inner.Contains(x, y)) return false;
        using var outline = PhotoOutline(cell, placement, photo, Development.Resolve(project, photo, page, cell));
        return outline.Contains((float)x, (float)y);
    }

    private static SKPath PhotoOutline(Cell cell, Placement placement, Photo photo, ResolvedDevelopment? recipe)
    {
        var layout = FitPhoto(photo, placement, cell.Inner, recipe);
        var (width, height) = DevelopEngine.PhotoDimensions(photo.CutoutWidth, photo.CutoutHeight, recipe);
        var bounds = new Box(0, 0, width, height);
        using var source = photo.Cutout is { } cutout ? CutoutRenderer.Silhouette(cutout, bounds) : RectanglePath(bounds);
        var crop = layout.Crop.In(bounds);
        using var window = RectanglePath(crop);
        using var clipped = source.Op(window, SKPathOp.Intersect);
        var scaleX = (float)(layout.Width / crop.W);
        var scaleY = (float)(layout.Height / crop.H);
        var scale = new SKMatrix(scaleX, 0, (float)(-crop.CenterX * scaleX),
            0, scaleY, (float)(-crop.CenterY * scaleY), 0, 0, 1);
        using var photoPath = TransformPath(clipped ?? source, PhotoTransform(cell.Inner, placement, layout).PreConcat(scale));
        using var frame = PathFor(cell.Inner, cell.Style);
        return photoPath.Op(frame, SKPathOp.Intersect) ?? new SKPath();
    }

    private static SKPath RectanglePath(Box box)
    {
        using var builder = new SKPathBuilder();
        builder.AddRect(Rect(box));
        return builder.Detach();
    }

    private static SKPath TransformPath(SKPath path, SKMatrix transform)
    {
        using var builder = new SKPathBuilder { FillType = path.FillType };
        builder.AddPath(path, transform);
        return builder.Detach();
    }

    private static SKPaint CompositePaint(LayerStyle layer) => new()
    {
        Color = SKColors.White.WithAlpha((byte)Math.Round(255 * layer.Opacity)),
        BlendMode = layer.Blend switch
        {
            LayerBlend.Multiply => SKBlendMode.Multiply,
            LayerBlend.Screen => SKBlendMode.Screen,
            LayerBlend.Overlay => SKBlendMode.Overlay,
            LayerBlend.Darken => SKBlendMode.Darken,
            LayerBlend.Lighten => SKBlendMode.Lighten,
            LayerBlend.Difference => SKBlendMode.Difference,
            _ => SKBlendMode.SrcOver
        }
    };

    private static void DrawPdfLayer(SKCanvas target, Cell cell, SKPath contour, LayerStyle layer, double pixelsPerMm,
        Action<SKCanvas> content)
    {
        // The PDF backend approximates destination-out and blur differently. Bake the affected layer's alpha only.
        var b = cell.Bounds;
        var density = Math.Min(pixelsPerMm, Math.Sqrt(24_000_000 / (b.W * b.H)));
        var left = Math.Floor(b.X * density);
        var top = Math.Floor(b.Y * density);
        var width = Math.Max(1, (int)(Math.Ceiling(b.Right * density) - left));
        var height = Math.Max(1, (int)(Math.Ceiling(b.Bottom * density) - top));
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Translate((float)-left, (float)-top);
            canvas.Scale((float)density);
            content(canvas);
            Dissolve(canvas, contour, layer, cell.Id);
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var blend = CompositePaint(layer);
        target.DrawImage(image, Rect(new(left / density, top / density, width / density, height / density)),
            new SKSamplingOptions(SKFilterMode.Linear), blend);
    }

    private static void Dissolve(SKCanvas canvas, SKPath path, LayerStyle layer, Guid id)
    {
        if (path.IsEmpty) return;
        var width = (float)layer.EdgeWidth;
        using var erase = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.DstOut, StrokeJoin = SKStrokeJoin.Round };
        // Isolate the layer before eroding its alpha so the receiving layer stays intact.
        if (layer.Edge == LayerEdge.Feather)
        {
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, width * .23f);
            erase.MaskFilter = blur;
            erase.Style = SKPaintStyle.Stroke;
            erase.StrokeWidth = width * 1.1f;
            canvas.DrawPath(path, erase);
            return;
        }

        erase.Style = SKPaintStyle.Stroke;
        erase.StrokeWidth = width * .16f;
        erase.Color = SKColors.Black.WithAlpha(135);
        canvas.DrawPath(path, erase);
        erase.Style = SKPaintStyle.Fill;
        erase.Color = SKColors.Black.WithAlpha(230);
        using var measure = new SKPathMeasure(path, forceClosed: true);
        using var spray = new SKPathBuilder();
        var random = new Random(id.GetHashCode());
        var radius = Math.Clamp(.1f + width * .047f, .11f, .72f);
        do
        {
            var dots = Math.Clamp((int)Math.Ceiling(measure.Length / radius * 2.7), 1, 12000);
            for (var i = 0; i < dots; i++)
            {
                var position = (i + random.NextSingle()) * measure.Length / dots;
                if (!measure.GetPositionAndTangent(position, out var p, out var tangent)) continue;
                var u = random.NextSingle();
                var offset = Math.CopySign(width * u * u, random.NextSingle() - .5f);
                var size = radius * (.35f + random.NextSingle() * 1.25f) * (1 - .8f * u);
                spray.AddCircle((float)(p.X - tangent.Y * offset), (float)(p.Y + tangent.X * offset), size);
            }
        } while (measure.NextContour());
        using var dotsPath = spray.Detach();
        canvas.DrawPath(dotsPath, erase);
    }
}
