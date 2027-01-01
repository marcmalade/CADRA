using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using Cadra;
using Cadra.Core;
using Cadra.Lab;
using Cadra.Output;
using Cadra.Preparation;
using SkiaSharp;

internal static partial class Program
{
    private static void Cutouts(string root, Photo original)
    {
        var output = Path.Combine(root, "decoupes");
        Directory.CreateDirectory(output);
        var input = Path.Combine(output, "capture-test.png");
        var photo = original;
        var seed = new CutoutMask(CutoutShape.Star, new(.12, .12, .76, .76), Detail: 7, Roundness: .55);
        Test("Découpes · marges, contours, barres de capture et image sans cadre", () =>
        {
            using var margins = SampleCapture(22, 31, 25, 20, false);
            AssertCrop(AutoCrop.Detect(margins), new(22d / 360, 31d / 260, 313d / 360, 209d / 260), .012);
            using var screen = SampleCapture(24, 51, 20, 27, true);
            AssertCrop(AutoCrop.Detect(screen, true), new(24d / 360, 51d / 260, 316d / 360, 182d / 260), .016);
            using var full = SampleCapture(0, 0, 0, 0, false);
            Assert(AutoCrop.Detect(full) == PhotoCutout.Unit);
            using var png = screen.Encode(SKEncodedImageFormat.Png, 100);
            ProjectStore.Atomic(input, png.SaveTo);
            photo = Imaging.Inspect(input);
        });

        Test("Découpes · masques vectoriels, soustraction et transparence", () =>
        {
            var masks = ImmutableArray.Create(
                new CutoutMask(CutoutShape.Ellipse, PhotoCutout.Unit),
                new CutoutMask(CutoutShape.Ellipse, new(.35, .35, .3, .3), CutoutOperation.Subtract));
            using var source = new SKBitmap(220, 180);
            source.Erase(SKColors.Red);
            using var image = CutoutRenderer.Apply(source, new(new(.1, .1, .8, .8), masks));
            Assert(image.Width == 176 && image.Height == 144);
            Assert(image.GetPixel(0, 0).Alpha == 0 && image.GetPixel(88, 72).Alpha == 0 && image.GetPixel(88, 32).Red == 255);
            foreach (var shape in Enum.GetValues<CutoutShape>().Where(s => s != CutoutShape.FreePath))
            {
                using var outline = CutoutRenderer.Combine([seed with { Shape = shape, Angle = 20 }], PhotoCutout.Unit);
                Assert(outline is { IsEmpty: false });
            }
            var free = new CutoutMask(CutoutShape.FreePath, PhotoCutout.Unit, Vertices: [new(0, 0), new(1, 0), new(.5, 1)]);
            using var triangle = CutoutRenderer.Apply(source, new(PhotoCutout.Unit, [free]));
            Assert(triangle.GetPixel(110, 30).Alpha == 255 && triangle.GetPixel(2, 175).Alpha == 0);
        });

        Test("Découpes · grammaire, priorité, modulo et formules non valides", () =>
        {
            Near(PatternFormula.Parse("fib(i)+mod(i,3)")(7, 10), 14);
            Near(PatternFormula.Parse("2^3^2 - 6 × 2 ÷ 3")(1, 1), 508);
            Near(PatternFormula.Parse("-2^2+sqrt(9)+cos(τ)")(1, 1), 0);
            Near(PatternFormula.Parse("lucas(i)+log2(n)+fract(φ)")(5, 16), 15 + ((1 + Math.Sqrt(5)) / 2 - 1));
            Near(PatternFormula.Parse("mod(-5,3) + 5%3 + 1 + cbrt(27)")(1, 1), 7);
            Near(PatternFormula.Parse("mix(2,4,t)+clamp(9,1,4)+sind(90)")(2, 3), 8);
            Throws<FormatException>(() => PatternFormula.Parse("1/(i-1)")(1, 3));
            Throws<FormatException>(() => PatternFormula.Parse("unknown(i)"));
            Throws<FormatException>(() => PatternFormula.Parse("fib(2.4)")(1, 1));
        });

        Test("Découpes · Fibonacci en millimètres, mosaïque permutée et rosace", () =>
        {
            var bands = new PatternRecipe(PatternGeometry.Horizontal, 6, 3, "fib(i)", ReferenceWidth: 100, Gap: 1, Step: 3);
            var spans = bands.Generate(seed, 1);
            Assert(spans.Length == 6);
            Near(spans.Last().Destination.H * 100, 24);
            Near((spans[1].Destination.Y - spans[0].Destination.Bottom) * 100, 1);
            Near(spans[0].Destination.Y + spans[^1].Destination.Bottom, 1);
            var mosaic = new PatternRecipe(PatternGeometry.Mosaic, 4, 5, "sqrt(i)", "fract(i*phi)", Gap: .2, ColumnFormula: "1+mod(i,3)");
            var grid = mosaic.Generate(seed, 1.2);
            Assert(grid.Length == 20 && grid.Select(p => p.Source).Distinct().Count() == 20);
            Assert(grid.Any(p => p.Source != p.Destination));
            var rosette = new PatternRecipe(PatternGeometry.Rosette, 12, 3, "1+.2*sin(t*tau)", "i*360/phi^2");
            var ring = rosette.Generate(seed, 1.5);
            Assert(ring.Length == 12 && ring.Select(p => p.Destination.CenterX).Distinct().Count() == 12);
            var nested = new PatternRecipe(PatternGeometry.Nest, 3, 2, "1+.3*t");
            var nesting = nested.Generate(seed with { Bounds = new(.25, .25, .5, .5) }, 1);
            Near(nesting[0].Destination.W, .5);
            Near(nesting[2].Destination.W, .65);
            Throws<FormatException>(() => (mosaic with { Columns = 8, Count = 12 }).Generate(seed, 1));
            Throws<FormatException>(() => (bands with { Step = 500 }).Generate(seed, 1));
        });

        Test("Découpes · mosaïque déplacée et export sans déformation", () =>
        {
            using var src = new SKBitmap(200, 100);
            using (var canvas = new SKCanvas(src))
            {
                canvas.Clear(SKColors.Red);
                using var paint = new SKPaint { Color = SKColors.Blue };
                canvas.DrawRect(100, 0, 100, 100, paint);
            }
            var rule = new PatternRecipe(PatternGeometry.Vertical, 2, 2, "1", "-i");
            var boxSeed = new CutoutMask(CutoutShape.Rectangle, PhotoCutout.Unit);
            var mask = rule.Combine(PhotoCutout.Full, rule.Generate(boxSeed, 2));
            using var result = CutoutRenderer.Apply(src, mask);
            Assert(result.Width == src.Width && result.Height == src.Height);
            Assert(result.GetPixel(45, 50) == SKColors.Blue && result.GetPixel(155, 50) == SKColors.Red);
        });

        Test("Découpes · modèles et recettes dynamiques relus, placement et sortie de planche", () =>
        {
            var a = photo with { Id = Guid.NewGuid(), Name = "Étoile", Cutout = new(new(.1, .17, .8, .74), [seed]) };
            var orb = new PatternRecipe(PatternGeometry.Rosette, 9, 3, "1+.4*sin(t*tau)", "(i-1)*360/n");
            var preset = new CutoutPatternPreset("Rosace · essai", orb, seed, true);
            var presetFile = Path.Combine(output, "Rosace.cadrapattern");
            ProjectStore.WriteJson(presetFile, preset);
            var saved = ProjectStore.ReadJson<CutoutPatternPreset>(presetFile);
            Assert(saved == preset);
            var b = photo with { Id = Guid.NewGuid(), Name = "Rosace",
                Cutout = orb.Combine(PhotoCutout.Full, orb.Generate(seed, photo.Aspect)) with { Pattern = new(orb, seed) } };
            var page = Page.Create();
            page = page with { Template = Grid.Build(page, new(GridMode.AutoGrid, 2, 2, 0, 0, 0, 0, Distribution.Center)).Template };
            var cells = Cadra.Core.Geometry.Cells(page);
            page = page with { Placements = page.Placements.Add(cells[0].Id, new Placement(photo.Id, Locked: true)) };
            var project = Project.New() with { Photos = [photo, a, b], Pages = [page] };
            var placed = Pagination.AppendSelection(project, 0, new HashSet<Guid> { a.Id, b.Id });
            Assert(placed.Pages[0].Placements[cells[0].Id].Locked);
            Assert(placed.Pages[0].Placements.Values.Count(p => p.Fit == FitMode.Fit) == 2);
            Assert(project.Pages[0].Placements.Count == 1);
            var path = Path.Combine(output, "CADRA-decoupes.cadra");
            var store = new ProjectStore(Path.Combine(output, "cache"));
            store.Save(placed, path, true);
            var loaded = store.Load(path);
            Assert(loaded.Photos[1].Cutout?.Masks.Single().Shape == CutoutShape.Star &&
                loaded.Photos[2].Cutout?.Pattern?.Recipe.SizeFormula == orb.SizeFormula &&
                loaded.Photos[2].Cutout?.Masks.Length == 9);
            using (var zip = ZipFile.OpenRead(path)) Assert(zip.Entries.Count(e => e.FullName.StartsWith("assets/")) == 1);
            var png = Path.Combine(output, "Planche-decoupes-A4.png");
            PageExport.Save(loaded, [0], new(SheetFormat.Png, 150), png);
            using var rendered = SKBitmap.Decode(png);
            Assert(rendered.Width == 1240 && rendered.Height == 1754);
            using var development = DevelopEngine.Render(loaded.Photos[1], 180);
            Assert(development.GetPixel(0, 0).Alpha == 0 && development.GetPixel(development.Width / 2, development.Height / 2).Alpha == 255);
        });
    }

    private static void AssertCrop(Box got, Box expected, double tolerance)
    {
        if (Math.Abs(got.X - expected.X) > tolerance || Math.Abs(got.Y - expected.Y) > tolerance ||
            Math.Abs(got.Right - expected.Right) > tolerance || Math.Abs(got.Bottom - expected.Bottom) > tolerance)
            throw new Exception($"Attendu {expected}, obtenu {got}.");
    }

    private static SKBitmap SampleCapture(int left, int top, int right, int bottom, bool browser)
    {
        var bitmap = new SKBitmap(360, 260);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(browser ? new SKColor(34, 34, 34) : SKColors.White);
        using var paint = new SKPaint { Color = new SKColor(53, 53, 53) };
        if (browser)
        {
            canvas.DrawRect(0, 17, 360, 22, paint);
            paint.Color = new SKColor(160, 160, 160);
            for (var i = 0; i < 5; i++) canvas.DrawRect(25 + i * 60, 24, 13, 3, paint);
            canvas.DrawRect(0, top - 1, 360, 1, paint);
        }
        var colors = new[] { SKColors.Crimson, SKColors.DarkCyan, SKColors.Navy, SKColors.Orange, SKColors.SeaGreen };
        for (var y = top; y < bitmap.Height - bottom; y += 30)
            for (var x = left; x < bitmap.Width - right; x += 27)
            {
                paint.Color = colors[((x - left) / 27 + (y - top) / 30 * 2) % colors.Length];
                canvas.DrawRect(x, y, Math.Min(27, bitmap.Width - right - x), Math.Min(30, bitmap.Height - bottom - y), paint);
            }
        return bitmap;
    }
}
