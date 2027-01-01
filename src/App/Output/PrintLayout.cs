using System.IO;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Output;

public enum PrintSize { Exact, Fit, Reduce }

public sealed record PrintMedia(Paper Paper, Insets Margins, bool DriverMeasured)
{
    public Box Printable => Paper.Bounds.Inset(Margins);

    public static PrintMedia Reference(Paper paper, bool hp = false) => new(paper,
        hp && paper.Height >= paper.Width ? new Insets(3, 3, 3, 12.7) : Insets.All(12.7), false);
}

public sealed record PrintCalibration(double OffsetX = 0, double OffsetY = 0, double ScaleX = 1, double ScaleY = 1)
{
    public static PrintCalibration Measured(double actualX, double actualY, double deltaX, double deltaY,
        double originX = 0, double originY = 0)
    {
        if (actualX is < 90 or > 110 || actualY is < 90 or > 110 || Math.Abs(deltaX) > 15 || Math.Abs(deltaY) > 15 ||
            !double.IsFinite(actualX + actualY + deltaX + deltaY + originX + originY))
            throw new ArgumentException("Mesurez la règle de 100 mm et saisissez des décalages entre −15 et 15 mm.");
        var sx = 100 / actualX;
        var sy = 100 / actualY;
        return new(originX - (originX + deltaX) * sx, originY - (originY + deltaY) * sy, sx, sy);
    }
}

public sealed record PrintPlan(Page Page, PrintMedia Media, double X, double Y, double ScaleX, double ScaleY,
    int Outside, int Missing, int LowResolution, int CutsOutside, bool Rotated = false)
{
    public Box Map(Box b)
    {
        if (Rotated) b = new(Page.Paper.Height - b.Bottom, b.X, b.H, b.W);
        return new(X + b.X * ScaleX, Y + b.Y * ScaleY, b.W * ScaleX, b.H * ScaleY);
    }

    public (double X, double Y) PaperToPage(double x, double y)
    {
        var localX = (x - X) / ScaleX;
        var localY = (y - Y) / ScaleY;
        return Rotated ? (localY, Page.Paper.Height - localX) : (localX, localY);
    }

    public Cell? PhotoAt(Project project, double paperX, double paperY)
    {
        var (x, y) = PaperToPage(paperX, paperY);
        var photos = project.Photos.ToDictionary(photo => photo.Id);
        foreach (var cell in PageRenderer.LayerOrder(Page).Reverse())
        {
            if (Page.Placements.GetValueOrDefault(cell.Id) is not { PhotoId: { } id } placement ||
                !photos.TryGetValue(id, out var photo) || !File.Exists(photo.Path)) continue;
            if (PageRenderer.PhotoContains(project, Page, cell, placement, photo, x, y)) return cell;
        }
        return null;
    }

    public double Scale => Math.Max(ScaleX, ScaleY);
    public bool Crops => Outside > 0 || CutsOutside > 0;

    public static PrintPlan Create(Project project, Page page, PrintMedia media, PrintSize size, bool center,
        PrintCalibration? calibration, int dpi, bool marks, bool rotateLandscape = false)
    {
        if (!media.Printable.Valid) throw new InvalidOperationException("Les marges laissent une surface imprimable vide.");
        if (!marks) page = page with { Cuts = Cuts.None };
        calibration ??= new();
        if (!double.IsFinite(calibration.ScaleX + calibration.ScaleY + calibration.OffsetX + calibration.OffsetY) ||
            calibration.ScaleX is < .9 or > 1.12 || calibration.ScaleY is < .9 or > 1.12 ||
            Math.Abs(calibration.OffsetX) > 30 || Math.Abs(calibration.OffsetY) > 30)
            throw new InvalidDataException("Profil de calibration géométrique invalide.");
        var area = media.Printable;
        var quarterTurn = rotateLandscape && page.Paper.Width > page.Paper.Height && media.Paper.Width <= media.Paper.Height;
        var width = quarterTurn ? page.Paper.Height : page.Paper.Width;
        var height = quarterTurn ? page.Paper.Width : page.Paper.Height;
        var cells = Geometry.Cells(page);
        var photos = project.Photos.ToDictionary(p => p.Id);
        var bounds = new List<Box>();
        var rotated = new List<Box>();
        foreach (var cell in cells)
        {
            var placement = page.Placements.GetValueOrDefault(cell.Id);
            if (placement?.Layer?.Opacity == 0) continue;
            if (placement?.PhotoId is null && placement?.Layer?.Backdrop != true &&
                cell.Style.Border <= 0 && cell.Style.Background == "#FFFFFF" && cell.Style.Caption.Length == 0) continue;
            var photo = placement?.PhotoId is { } id ? photos.GetValueOrDefault(id) : null;
            var b = PageRenderer.ContentBounds(cell, placement, photo,
                photo is null ? null : Development.Resolve(project, photo, page, cell));
            if (!b.Valid) continue;
            bounds.Add(b);
            if (placement?.Layer?.Rotation is not (null or 0)) rotated.Add(b);
        }
        var cuts = PageRenderer.CutSegments(page, cells, rotated);
        var fit = Math.Min(area.W / (width * calibration.ScaleX), area.H / (height * calibration.ScaleY));
        var exact = Make(1, center);
        return size switch
        {
            PrintSize.Fit => Make(fit, true),
            PrintSize.Reduce when exact.Crops => Make(Math.Min(1, fit), true),
            _ => exact
        };

        PrintPlan Make(double scale, bool centered)
        {
            var sx = scale * calibration.ScaleX;
            var sy = scale * calibration.ScaleY;
            var x = (centered ? area.CenterX - width * sx / 2 : 0) + calibration.OffsetX;
            var y = (centered ? area.CenterY - height * sy / 2 : 0) + calibration.OffsetY;
            var result = new PrintPlan(page, media, x, y, sx, sy, 0, 0, 0, 0, quarterTurn);
            var missing = 0;
            var low = 0;
            foreach (var cell in cells)
            {
                var placement = page.Placements.GetValueOrDefault(cell.Id);
                if (placement?.PhotoId is not { } id || placement.Layer?.Opacity == 0) continue;
                if (!photos.TryGetValue(id, out var photo) || !File.Exists(photo.Path)) { missing++; continue; }
                var development = Development.Resolve(project, photo, page, cell);
                var photoDpi = PageRenderer.FitPhoto(photo, placement, cell.Inner, development).Dpi / result.Scale;
                if (photoDpi < Math.Min(240, dpi)) low++;
            }
            return result with
            {
                Outside = bounds.Count(b => !area.Contains(result.Map(b))),
                Missing = missing,
                LowResolution = low,
                CutsOutside = cuts.Count(line => !area.Contains(result.Map(line.Bounds)))
            };
        }
    }

    public SKBitmap Render(Project project, int dpi, bool preview, bool guides, CancellationToken cancel = default)
    {
        var ppm = dpi / 25.4;
        var paper = Media.Paper;
        var width = (int)Math.Round(paper.Width * ppm);
        var height = (int)Math.Round(paper.Height * ppm);
        if (width <= 0 || height <= 0 || (long)width * height > 65_000_000)
            throw new InvalidOperationException("Format ou résolution trop élevés.");
        var output = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            using var canvas = new SKCanvas(output);
            canvas.Clear(SKColors.White);
            canvas.Scale((float)ppm);
            canvas.Save();
            if (!preview || !guides) canvas.ClipRect(Rect(Media.Printable));
            canvas.Translate((float)X, (float)Y);
            canvas.Scale((float)ScaleX, (float)ScaleY);
            if (Rotated)
            {
                canvas.Translate((float)Page.Paper.Height, 0);
                canvas.RotateDegrees(90);
            }
            var photos = project.Photos.ToDictionary(p => p.Id);
            PageRenderer.DrawOutput(canvas, Page, photos, ppm * Scale, project, cancel, preview ? 1400 : 12000, preview);
            canvas.Restore();
            if (preview && guides) DrawGuides(canvas);
            return output;
        }
        catch { output.Dispose(); throw; }

    }

    private void DrawGuides(SKCanvas canvas)
    {
        var printable = Media.Printable;
        using var paint = new SKPaint { Color = new SKColor(125, 28, 22, 58), IsAntialias = true };
        canvas.Save();
        canvas.ClipRect(Rect(printable), SKClipOperation.Difference);
        canvas.DrawRect(Rect(Media.Paper.Bounds), paint);
        canvas.Restore();
        paint.Color = new SKColor(168, 70, 47);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = .25f;
        canvas.DrawRect(Rect(printable), paint);
    }

    private static SKRect Rect(Box box) => new((float)box.X, (float)box.Y, (float)box.Right, (float)box.Bottom);
}
