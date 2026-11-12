using System.IO;
using Cadra.Core;
using Cadra.Lab;
using SkiaSharp;

namespace Cadra;

public sealed record ViewOptions(bool Guides = true, bool Grid = false, bool Rulers = true, bool Printable = true,
    bool Snap = true, bool Clean = false, double GridStep = 5, bool MultiPage = false);

public static class PageRenderer
{
    private static SKRect Rect(Box b) => new((float)b.X, (float)b.Y, (float)b.Right, (float)b.Bottom);

    public static void Draw(SKCanvas canvas, Page page, IReadOnlyDictionary<Guid, Photo> photos,
        Func<Photo, int, ResolvedDevelopment?, SKBitmap?> load, double pixelsPerMm, ViewOptions? view = null,
        IReadOnlySet<Guid>? selection = null, Func<Cell, Photo, ResolvedDevelopment?>? develop = null)
    {
        var paper = page.Paper.Bounds;
        using var paint = new SKPaint { IsAntialias = true };
        paint.Color = SKColor.Parse(page.Background);
        canvas.DrawRect(Rect(paper), paint);
        canvas.Save();
        canvas.ClipRect(Rect(paper));

        if (view is { Grid: true, Clean: false, GridStep: > 0 })
        {
            paint.Color = new SKColor(120, 120, 120, 70);
            paint.StrokeWidth = (float)(.7 / pixelsPerMm);
            for (var x = view.GridStep; x < paper.W; x += view.GridStep)
                canvas.DrawLine((float)x, 0, (float)x, (float)paper.H, paint);
            for (var y = view.GridStep; y < paper.H; y += view.GridStep)
                canvas.DrawLine(0, (float)y, (float)paper.W, (float)y, paint);
        }
        var cells = Geometry.Cells(page);
        foreach (var cell in cells)
        {
            var s = cell.Style;
            using var outer = PathFor(cell.Outer, s);
            using var inner = PathFor(cell.Inner, s);
            var placement = page.Placements.GetValueOrDefault(cell.Id);
            var id = placement?.PhotoId;
            if (id.HasValue || s.Shape is not (Shape.Rectangle or Shape.Free) || s.Border > 0 || s.Background != "#FFFFFF")
            {
                paint.Color = SKColor.Parse(s.Background);
                canvas.DrawPath(outer, paint);
            }

            if (id is { } key && photos.TryGetValue(key, out var photo))
            {
                var maxEdge = Math.Max(cell.Inner.W, cell.Inner.H) * Math.Max(1, placement!.Zoom) * pixelsPerMm;
                var desired = (int)Math.Clamp(Math.Ceiling(maxEdge), 128, 12000);
                var recipe = develop?.Invoke(cell, photo);
                var bitmap = load(photo, desired, recipe);
                if (bitmap is not null) DrawPhoto(canvas, photo, bitmap, placement, cell.Inner, inner, recipe);
                else if (view is { Clean: false }) Guide(canvas, cell.Inner, paint, SKColors.DarkGray, pixelsPerMm);
            }

            if (s.Border > 0)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = (float)(2 * s.Border);
                paint.Color = SKColor.Parse(s.Stroke);
                canvas.Save();
                canvas.ClipPath(outer, antialias: true);
                canvas.DrawPath(outer, paint);
                canvas.Restore();
                paint.Style = SKPaintStyle.Fill;
            }

            if (s.Caption.Length > 0)
            {
                canvas.Save();
                canvas.ClipPath(outer, antialias: true);
                using var font = new SKFont(SKTypeface.Default, (float)Math.Clamp(cell.Outer.W / 25, 1.8, 3));
                var color = SKColor.Parse(s.Background);
                paint.Color = color.Red + color.Green + color.Blue > 360 ? SKColors.Black : SKColors.White;
                canvas.DrawText(s.Caption, (float)cell.Outer.CenterX,
                    (float)(cell.Outer.Bottom - Math.Max(1.5, s.Padding / 2)), SKTextAlign.Center, font, paint);
                canvas.Restore();
            }

            if (view is { Clean: false })
            {
                if (view.Guides && id is null) Guide(canvas, cell.Outer, paint, new SKColor(165, 165, 165), pixelsPerMm);
                if (selection?.Contains(cell.Id) == true)
                {
                    Guide(canvas, cell.Bounds, paint, new SKColor(12, 12, 12), pixelsPerMm, 3.2f);
                    Guide(canvas, cell.Bounds, paint, SKColors.White, pixelsPerMm, 1.25f);
                    paint.Color = SKColors.Black;
                    var handle = 3 / pixelsPerMm;
                    canvas.DrawRect(Rect(new(cell.Bounds.Right - handle, cell.Bounds.Bottom - handle, 2 * handle, 2 * handle)), paint);
                }
            }
        }

        DrawCuts(canvas, page, cells, paint);
        if (view is { Clean: false })
        {
            if (view.Guides)
            {
                Guide(canvas, page.Content, paint, new SKColor(95, 95, 95), pixelsPerMm);
                var safe = page.Printable.Inset(Insets.All(page.Safety));
                if (safe.Valid) Guide(canvas, safe, paint, new SKColor(180, 180, 180), pixelsPerMm);
            }
            if (view.Printable)
            {
                var a = page.Printable;
                paint.Color = new SKColor(0, 0, 0, 48);
                foreach (var b in new[] { new Box(0, 0, paper.W, a.Y), new(0, a.Bottom, paper.W, paper.H - a.Bottom),
                    new(0, a.Y, a.X, a.H), new(a.Right, a.Y, paper.W - a.Right, a.H) })
                    if (b.Valid) canvas.DrawRect(Rect(b), paint);
            }
        }
        canvas.Restore();
    }

    private static void DrawPhoto(SKCanvas canvas, Photo photo, SKBitmap bitmap, Placement placement, Box area, SKPath clip, ResolvedDevelopment? recipe)
    {
        var angle = placement.Degrees + 90d * photo.Turns;
        var (physicalW, physicalH) = DevelopEngine.PhotoDimensions(photo.Width, photo.Height, recipe);
        var aspect = photo.Turns % 2 == 0 ? physicalW / physicalH : physicalH / physicalW;
        if (placement.AutoRotate && (aspect >= 1) != (area.Aspect >= 1)) angle += 90;
        var radians = angle * Math.PI / 180;
        var sin = Math.Abs(Math.Sin(radians));
        var cos = Math.Abs(Math.Cos(radians));
        var crop = placement.Fit == FitMode.Crop ? placement.Crop ?? new(0, 0, 1, 1) : new Box(0, 0, 1, 1);
        double width = physicalW * crop.W, height = physicalH * crop.H;
        var scale = placement.Fit switch
        {
            FitMode.OriginalSize => 25.4 / (photo.DpiX > 0 ? photo.DpiX : 300),
            FitMode.Fill or FitMode.Crop => Math.Max((cos * area.W + sin * area.H) / width,
                (sin * area.W + cos * area.H) / height),
            _ => Math.Min(area.W / (cos * width + sin * height), area.H / (sin * width + cos * height))
        };
        width *= scale * placement.Zoom;
        height *= scale * placement.Zoom;
        var spaceX = (area.W - (cos * width + sin * height)) / 2;
        var spaceY = (area.H - (sin * width + cos * height)) / 2;
        var anchorX = placement.Anchor is Anchor.TopLeft or Anchor.Left or Anchor.BottomLeft ? -1 :
            placement.Anchor is Anchor.TopRight or Anchor.Right or Anchor.BottomRight ? 1 : 0;
        var anchorY = placement.Anchor is Anchor.TopLeft or Anchor.Top or Anchor.TopRight ? -1 :
            placement.Anchor is Anchor.BottomLeft or Anchor.Bottom or Anchor.BottomRight ? 1 : 0;

        canvas.Save();
        canvas.ClipPath(clip, antialias: true);
        canvas.Translate((float)(area.CenterX + placement.OffsetX + spaceX * anchorX),
            (float)(area.CenterY + placement.OffsetY + spaceY * anchorY));
        canvas.RotateDegrees((float)angle);
        if (placement.Flip) canvas.Scale(-1, 1);
        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, Rect(crop.In(new Box(0, 0, bitmap.Width, bitmap.Height))),
            Rect(new(-width / 2, -height / 2, width, height)),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        canvas.Restore();
    }

    private static SKPath PathFor(Box box, Frame style)
    {
        using var path = new SKPathBuilder();
        if (style.Shape == Shape.Svg && style.SvgViewBox is { } vb && style.SvgPath is { } data)
        {
            using var svg = SKPath.ParseSvgPathData(data);
            if (svg is not null)
            {
                var target = box.Fit(vb.Aspect);
                path.AddPath(svg, new SKMatrix((float)(target.W / vb.W), 0, (float)(target.X - vb.X * target.W / vb.W),
                    0, (float)(target.H / vb.H), (float)(target.Y - vb.Y * target.H / vb.H), 0, 0, 1));
                return path.Detach();
            }
        }
        if (style.Shape is Shape.Circle or Shape.Oval) path.AddOval(Rect(box));
        else if (style.Shape == Shape.Rounded) path.AddRoundRect(Rect(box), (float)style.Radius, (float)style.Radius);
        else path.AddRect(Rect(box));
        return path.Detach();
    }

    private static void Guide(SKCanvas c, Box box, SKPaint p, SKColor color, double ppmm, float width = .85f)
    {
        p.Style = SKPaintStyle.Stroke;
        p.StrokeWidth = (float)(width / ppmm);
        p.Color = color;
        c.DrawRect(Rect(box), p);
        p.Style = SKPaintStyle.Fill;
    }

    private static void DrawCuts(SKCanvas canvas, Page page, IEnumerable<Cell> cells, SKPaint p)
    {
        if (page.Cuts == Cuts.None) return;
        p.Color = SKColors.Black;
        p.StrokeWidth = .17f;
        var boxes = cells.Select(c => c.Outer).ToArray();
        void Line(double x1, double y1, double x2, double y2)
        {
            // A mark must not cross any photo or frame.
            var mark = new Box(Math.Min(x1, x2) - .02, Math.Min(y1, y2) - .02,
                Math.Abs(x2 - x1) + .04, Math.Abs(y2 - y1) + .04);
            if (!boxes.Any(mark.Overlaps)) canvas.DrawLine((float)x1, (float)y1, (float)x2, (float)y2, p);
        }
        if (page.Cuts == Cuts.Cutter)
        {
            var xs = boxes.SelectMany(b => new[] { b.X, b.Right }).Distinct();
            var ys = boxes.SelectMany(b => new[] { b.Y, b.Bottom }).Distinct();
            foreach (var x in xs)
            {
                Line(x, 0, x, Math.Max(0, boxes.Min(b => b.Y) - .15));
                Line(x, Math.Min(page.Paper.Height, boxes.Max(b => b.Bottom) + .15), x, page.Paper.Height);
            }
            foreach (var y in ys)
            {
                Line(0, y, Math.Max(0, boxes.Min(b => b.X) - .15), y);
                Line(Math.Min(page.Paper.Width, boxes.Max(b => b.Right) + .15), y, page.Paper.Width, y);
            }
            return;
        }
        foreach (var b in boxes)
        {
            if (page.Cuts == Cuts.Scissors)
            {
                using var dash = SKPathEffect.CreateDash([1.5f, .8f], 0);
                p.PathEffect = dash;
                var pad = Math.Max(.12, Math.Min(1, Math.Min(page.GutterX, page.GutterY) / 3));
                Line(b.X - pad, b.Y - pad, b.Right + pad, b.Y - pad);
                Line(b.X - pad, b.Bottom + pad, b.Right + pad, b.Bottom + pad);
                Line(b.X - pad, b.Y - pad, b.X - pad, b.Bottom + pad);
                Line(b.Right + pad, b.Y - pad, b.Right + pad, b.Bottom + pad);
                p.PathEffect = null;
                continue;
            }
            var dx = Math.Clamp(page.GutterX / 2 - .2, .4, 3);
            var dy = Math.Clamp(page.GutterY / 2 - .2, .4, 3);
            foreach (var y in new[] { b.Y, b.Bottom })
            {
                Line(b.X - dx, y, b.X - .15, y);
                Line(b.Right + .15, y, b.Right + dx, y);
            }
            foreach (var x in new[] { b.X, b.Right })
            {
                Line(x, b.Y - dy, x, b.Y - .15);
                Line(x, b.Bottom + .15, x, b.Bottom + dy);
            }
        }
    }

    public static SKBitmap Raster(Page page, IReadOnlyDictionary<Guid, Photo> photos, int dpi, Project? project = null)
    {
        var ppm = dpi / 25.4;
        var width = (int)Math.Round(page.Paper.Width * ppm);
        var height = (int)Math.Round(page.Paper.Height * ppm);
        if ((long)width * height > 65_000_000)
            throw new InvalidOperationException("Dimensions ou DPI trop élevés pour ce rendu.");
        var output = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var loaded = new Dictionary<(Guid, string), SKBitmap>();
        try
        {
            // Render one source at a time to keep memory independent of the number of cells.
            using var canvas = new SKCanvas(output);
            canvas.Scale((float)ppm);
            Draw(canvas, page, photos, (photo, desired, recipe) =>
            {
                var key = (photo.Id, recipe?.Key ?? "");
                if (loaded.TryGetValue(key, out var current)) return current;
                foreach (var b in loaded.Values) b.Dispose();
                loaded.Clear();
                if (!File.Exists(photo.Path)) throw new FileNotFoundException("Photo manquante", photo.Path);
                                var sourceEdge = Math.Max(photo.Width, photo.Height);
                return loaded[key] = DevelopEngine.Render(photo, Math.Min(sourceEdge, desired * 2), recipe);
            }, ppm, develop: project is null ? null : (cell, photo) => Development.Resolve(project, photo, page, cell));
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
        finally
        {
            foreach (var bitmap in loaded.Values) bitmap.Dispose();
        }
    }
}
