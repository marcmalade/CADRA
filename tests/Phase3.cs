using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Printing;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using Cadra;
using Cadra.Core;
using Cadra.Lab;
using Cadra.Output;
using SkiaSharp;

internal static partial class Program
{
    private static void Phase3(string root, ImmutableArray<Photo> photos)
    {
        var output = Path.Combine(root, "sorties");
        Directory.CreateDirectory(output);
        var store = new ProjectStore(Path.Combine(output, "cache"));
        var page = Page.Create() with { Cuts = Cuts.Corners };
        var project = Project.New() with { Photos = [.. photos.Take(6)] };

        Test("Phase 3 · plage multi-page dédoublonnée et bornée", () =>
        {
            Assert(PageExport.Range("5, 1,3-5", 7).SequenceEqual([0, 2, 3, 4]));
            Throws<FormatException>(() => PageExport.Range("0,8", 7));
            Throws<FormatException>(() => PageExport.Range("7-2", 7));
        });

        Test("Phase 3 · deux A5 exacts hors zone HP et réduction explicite", () =>
        {
            var a4 = new Paper("A4 paysage", 297, 210);
            var full = page with { Paper = a4, Margins = Insets.All(0), GutterX = 0, GutterY = 0, Cuts = Cuts.None };
            var spec = new GridSpec(GridMode.ExactSize, 1, 2, 2, 148, 210, 0, Distribution.Center);
            full = full with { Template = Grid.Build(full, spec).Template };
            var laid = Pagination.Distribute(project with { Photos = [.. photos.Take(2)], Pages = [full] }, full);
            var media = new PrintMedia(a4, new Insets(3, 3, 12.7, 3), true);
            var exact = PrintPlan.Create(laid, laid.Pages[0], media, PrintSize.Exact, false, null, 300, true);
            var fit = PrintPlan.Create(laid, laid.Pages[0], media, PrintSize.Reduce, false, null, 300, true);
            Assert(exact.Outside == 2 && exact.LowResolution == 2 && exact.Scale == 1);
            Assert(fit.Outside == 0 && fit.Scale < .96);
            var correction = PrintCalibration.Measured(99.5, 100.5, .5, -.25, 7, 7);
            Near((correction.OffsetX + 7 * correction.ScaleX) * .995 + .5 + 7 * (1 - .995), 7);
            Near(correction.ScaleX * 99.5, 100);
            var outputPlan = PrintPlan.Create(laid, laid.Pages[0], media, PrintSize.Fit, true, null, 100, false);
            using var preview = outputPlan.Render(laid, 100, true, false);
            using var sent = outputPlan.Render(laid, 100, false, false);
            Assert(preview.Width == sent.Width && preview.Height == sent.Height);
            Assert(preview.GetPixel(preview.Width / 3, preview.Height / 3) == sent.GetPixel(sent.Width / 3, sent.Height / 3));
        });

        Test("Impression · page paysage pivotée en A4 portrait, échelle et repérage de l’aperçu", () =>
        {
            var a4 = Paper.Presets[1];
            var landscape = a4 with { Width = a4.Height, Height = a4.Width };
            var sheet = Page.Create(Template.Blank) with { Paper = landscape, Margins = Insets.All(0), Cuts = Cuts.Corners };
            var redBox = new Box(26, 23, 53, 33);
            var blueBox = new Box(225, 128, 47, 40);
            sheet = AddLayer(sheet, Region.Leaf(new(Background: "#D11826")), redBox, new());
            sheet = AddLayer(sheet, Region.Leaf(new(Background: "#1B47CB")), blueBox, new());
            sheet = AddLayer(sheet, Region.Leaf(), new(110, 40, 80, 95), new(photos[0].Id, FitMode.Fit));
            var document = project with { Pages = [sheet] };
            var media = new PrintMedia(a4, new Insets(4, 9, 13, 5), true);
            var straight = PrintPlan.Create(document, sheet, media, PrintSize.Exact, false, null, 100, true);
            var turned = PrintPlan.Create(document, sheet, media, PrintSize.Exact, false, null, 100, true, rotateLandscape: true);
            Assert(straight.Crops && turned.Rotated && !turned.Crops && turned.Scale == 1 && turned.Page == sheet);
            Assert(turned.Map(redBox) == new Box(154, 26, 33, 53));
            Assert(turned.Map(blueBox) == new Box(42, 225, 40, 47));
            var fitted = PrintPlan.Create(document, sheet, media, PrintSize.Fit, true, new(.2, -.4, 1.01, .99), 100, true,
                rotateLandscape: true);
            var mapped = fitted.Map(redBox);
            var point = fitted.PaperToPage(mapped.CenterX, mapped.CenterY);
            Near(point.X, redBox.CenterX);
            Near(point.Y, redBox.CenterY);
            Near(fitted.Map(sheet.Paper.Bounds).CenterX, media.Printable.CenterX + .2);
            Near(fitted.Map(sheet.Paper.Bounds).CenterY, media.Printable.CenterY - .4);
            Assert(!PrintPlan.Create(document, sheet with { Paper = a4 }, media, PrintSize.Exact, false, null,
                100, false, rotateLandscape: true).Rotated);

            using var preview = turned.Render(document, 127, true, false);
            using var outputRaster = turned.Render(document, 127, false, false);
            Assert(outputRaster.Width == 1050 && outputRaster.Height == 1485);
            foreach (var (box, color) in new[] { (redBox, SKColor.Parse("#D11826")), (blueBox, SKColor.Parse("#1B47CB")) })
            {
                var pixel = turned.Map(box);
                var x = (int)(pixel.CenterX * 5);
                var y = (int)(pixel.CenterY * 5);
                Assert(outputRaster.GetPixel(x, y) == color && preview.GetPixel(x, y) == color);
            }
            store.Save(document, Path.Combine(output, "CADRA-paysage-imprime-en-portrait.cadra"), true);
            using var encoded = outputRaster.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(output, "Sortie-papier-portrait.png"), encoded.ToArray());
        });

        Test("Impression · la sélection suit le calque visible, sa rotation et son opacité", () =>
        {
            var a4 = Paper.Presets[1];
            var landscape = a4 with { Width = a4.Height, Height = a4.Width };
            var sheet = Page.Create(Template.Blank) with
                { Paper = landscape, Margins = Insets.All(0), Cuts = Cuts.None, AllowOverlap = true };
            var top = Region.Leaf();
            var lower = Region.Leaf();
            sheet = AddLayer(sheet, top, new(52, 34, 20, 50),
                new(photos[0].Id, Layer: new(Rotation: 90), Stack: 10));
            sheet = AddLayer(sheet, lower, new(25, 30, 75, 58), new(photos[1].Id, Stack: 1));
            var media = new PrintMedia(a4, new Insets(3, 5, 6, 8), true);
            Guid? Hit(Page version, double pageX, double pageY)
            {
                var document = project with { Pages = [version] };
                var plan = PrintPlan.Create(document, version, media, PrintSize.Fit, true, null, 100, true, rotateLandscape: true);
                var mapped = plan.Map(new(pageX, pageY, 0, 0));
                return plan.PhotoAt(document, mapped.X, mapped.Y)?.Id;
            }
            Assert(Hit(sheet, 62, 59) == top.Id); // Layer stack, not template insertion order.
            Assert(Hit(sheet, 83, 59) == top.Id); // Visible photo extends past its unrotated box.
            Assert(Hit(sheet, 62, 39) == lower.Id);
            var hidden = sheet with { Placements = sheet.Placements.SetItem(top.Id,
                sheet.Placements[top.Id] with { Layer = new(Rotation: 90, Opacity: 0) }) };
            Assert(Hit(hidden, 62, 59) == lower.Id);
        });

        Test("Phase 3 · six instantanés développés, export PDF A4 et projet portable", () =>
        {
            var layout = Grid.Build(page, new(GridMode.AutoGrid, 3, 2, 6, 0, 0, 0, Distribution.Center),
                project.Photos, Frame.Preset(Shape.Polaroid));
            var placed = page with { Template = layout.Template };
            var p = Pagination.Distribute(project with { Pages = [placed] }, placed);
            Assert(p.Pages.Length == 1 && p.Pages[0].Placements.Count == 6);
            p = p with
            {
                Photos = [.. p.Photos.Select((photo, i) =>
                {
                    var input = LinearCodec.Decode(photo, 360);
                    var statistics = AutoEnhance.Analyze(input);
                    var development = DevelopSettings.Empty.Auto(AutoEnhance.Propose(statistics, AutoMode.Natural, true), AutoMode.Natural);
                    if (i == 0) development = FilmLibrary.Profiles.First(f => f.Category == "Instantané").Apply(development.Set(Parameter.Exposure, .17));
                    if (i == 1) development = development.Set(Parameter.Shadows, 11) with
                        { Creative = new(CreativeEffect.Iridescent, .4), Artwork = [Label("CADRA", .17, .63)] };
                    return photo with { Development = DevelopState.New.Change(development, "Essai instantané") };
                })]
            };
            var fixture = Path.Combine(output, "CADRA-instantanes.cadra");
            store.Save(p, fixture, true);
            var reopened = store.Load(fixture);
            Assert(reopened.Photos[1].Development!.Settings.Artwork!.Value.Length == 1);
            PageExport.Save(reopened, [0], new(SheetFormat.Pdf), Path.Combine(output, "CADRA-instantanes.pdf"));
        });

        Test("Phase 3 · 48 mini-instantanés, PDF multipage et lot d’images", () =>
        {
            var spec = new GridSpec(GridMode.AutoGrid, 4, 4, 16, 0, 0, 0, Distribution.Center);
            var miniPage = page with { GutterX = 4, GutterY = 5 };
            var mini = miniPage with { Template = Grid.Build(miniPage, spec, style: Frame.Preset(Shape.MiniPolaroid)).Template };
            var p = Pagination.Distribute(project with { Photos = [.. photos.Take(48)], Pages = [mini] }, mini);
            Assert(p.Pages.Length == 3 && p.Pages.All(n => n.Placements.Count == 16 && n.GutterX == 4));
            PageExport.Save(p, [0, 1, 2], new(SheetFormat.Pdf, 300), Path.Combine(output, "CADRA-miniatures.pdf"));
            var lot = Path.Combine(output, "lot-" + Guid.NewGuid().ToString("N")[..8]);
            PageExport.Save(p, [0, 2], new(SheetFormat.Png, 110), lot);
            Assert(Directory.GetFiles(lot, "*.png").Select(Path.GetFileName).Order().SequenceEqual(
                [$"{Path.GetFileName(lot)}-01.png", $"{Path.GetFileName(lot)}-03.png"]));
            foreach (var file in Directory.GetFiles(lot, "*.png")) File.Delete(file);
            Directory.Delete(lot);
        });

        Test("Phase 3 · JPEG, TIFF et PNG avec DPI, fond et profil ICC", () =>
        {
            var a6 = Page.Create(Template.Blank) with { Paper = Paper.Presets[3], Margins = Insets.All(1) };
            var blank = Project.New() with { Pages = [a6] };
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color", "sRGB Color Space Profile.icm");
            foreach (var kind in new[] { SheetFormat.Png, SheetFormat.Jpeg, SheetFormat.Tiff })
            {
                var path = Path.Combine(output, $"format.{PageExport.Extension(kind)}");
                PageExport.Save(blank, [0], new(kind, 300, Background: "#F0D0A0", Icc: profile), path);
                using var file = File.OpenRead(path);
                var decoder = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var bitmap = decoder.Frames[0];
                Assert(bitmap.PixelWidth == 1240 && bitmap.PixelHeight == 1748);
                Assert(Math.Abs(bitmap.DpiX - 300) <= .2);
                Assert(bitmap.ColorContexts?.Count > 0);
                var pixel = new byte[4];
                new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(17, 17, 1, 1), pixel, 4, 0);
                Assert(Math.Abs(pixel[2] - 240) <= 4 && Math.Abs(pixel[1] - 208) <= 4 && Math.Abs(pixel[0] - 160) <= 4);
            }
        });

        Test("Phase 3 · export sans réglage d’une source Display P3", () =>
        {
            var source = Imaging.Inspect(Path.Combine(root, "lab", "p3.png"));
            var p = Page.Create() with { Paper = Paper.Presets[3] };
            p = p with { Placements = p.Placements.Add(Cadra.Core.Geometry.Cells(p)[0].Id, new(source.Id)) };
            var path = Path.Combine(output, "Display-P3-vers-sRGB.png");
            PageExport.Save(project with { Photos = [source], Pages = [p] }, [0], new(SheetFormat.Png, 100), path);
            using var rendered = SKBitmap.Decode(path);
            var center = rendered.GetPixel(rendered.Width / 2, rendered.Height / 2);
            Assert(Math.Abs(center.Red - 204) <= 3 && Math.Abs(center.Green - 99) <= 3 && Math.Abs(center.Blue - 66) <= 3);
        });

        Test("Phase 3 · annulation d’export préserve le fichier précédent", () =>
        {
            var prior = Path.Combine(output, "annulation.pdf");
            File.WriteAllText(prior, "précédent");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Throws<OperationCanceledException>(() => PageExport.Save(project, [0], new(SheetFormat.Pdf), prior, cancellation.Token));
            Assert(File.ReadAllText(prior) == "précédent");
        });

        Test("Phase 3 · deux pages transmises au sérialiseur XPS sans file physique", () =>
        {
            var picture = Path.Combine(output, "format.png");
            var path = Path.Combine(output, "validation-" + Guid.NewGuid().ToString("N")[..8] + ".xps");
            var paper = new Size(105 * 96 / 25.4, 148 * 96 / 25.4);
            try
            {
                using (var xps = new XpsDocument(path, FileAccess.ReadWrite))
                    XpsDocument.CreateXpsDocumentWriter(xps).Write(new MainWindow.PrintPages([picture, picture], paper));
                using var archive = ZipFile.OpenRead(path);
                Assert(archive.Entries.Count(e => e.FullName.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase)) == 2);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        });

        Test("Phase 3 · négatif, teinte globale et signatures des effets", () =>
        {
            var input = LinearCodec.Decode(photos[0], 200);
            var negative = Recipe(new(Creative: new(CreativeEffect.Negative)));
            var result = DevelopEngine.Apply(input, negative);
            var prior = Transfer.Encode(Transfer.Rgb(input.Pixels[120]));
            var next = Transfer.Encode(Transfer.Rgb(result.Pixels[120]));
            Assert(Vector3.Distance(prior + next, Vector3.One) < .0004);
            var hue = DevelopEngine.Apply(input, Recipe(DevelopSettings.Empty.Set(Parameter.Hue, 120)));
            Assert(Vector4.Distance(hue.Pixels[120], input.Pixels[120]) > .02);
            var signatures = new HashSet<string>();
            foreach (var effect in Enum.GetValues<CreativeEffect>())
            {
                var recipe = Recipe(new(Creative: new(effect)));
                using var bitmap = DevelopEngine.Encode(DevelopEngine.Apply(input, recipe), recipe);
                using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100);
                signatures.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray())));
            }
            Assert(signatures.Count == Enum.GetValues<CreativeEffect>().Length);
        });

        Test("Phase 3 · remplissage borné, gomme d’annotation et tampon déterministe", () =>
        {
            var input = new LinearImage(128, 128, Enumerable.Repeat(new Vector4(.03f, .03f, .03f, 1), 128 * 128).ToArray());
            var fill = new ArtMark(ArtTool.Fill, BrushTip.Round, 0xFFFF0000, 0, .05, 1, [new(.3, .3)], new(.2, .2, .6, .6));
            var erase = new ArtMark(ArtTool.Eraser, BrushTip.Round, 0, 0, .2, 1, [new(.5, .5)]);
            var stamp = new ArtMark(ArtTool.Stamp, BrushTip.Diamond, 0xFFFFFF00, 0, .12, 1, [new(.1, .9)]);
            var recipe = Recipe(new(Artwork: [fill, erase, stamp]));
            Assert(ReferenceEquals(input, DevelopEngine.Apply(input, recipe)));
            using var b = DevelopEngine.Encode(input, recipe);
            Assert(b.GetPixel(38, 38).Red == 255 && b.GetPixel(38, 38).Green == 0);
            Assert(b.GetPixel(64, 64) == b.GetPixel(4, 4));
            Assert(b.GetPixel(12, 115).Green == 255);
            var cloneInput = new LinearImage(128, 128, [.. Enumerable.Range(0, 128 * 128)
                .Select(i => i % 128 < 64 ? new Vector4(1, 0, 0, 1) : new Vector4(0, 0, 1, 1))]);
            var clone = new ArtMark(ArtTool.Clone, BrushTip.Round, 0, 0, .12, 1, [new(.75, .5)], Sample: new(.25, .5));
            using var cloned = DevelopEngine.Encode(cloneInput, Recipe(new(Artwork: [clone])));
            Assert(cloned.GetPixel(96, 64).Red == 255 && cloned.GetPixel(110, 64).Blue == 255);
        });

        Test("Phase 3 · 250 photos, navigation des planches et mémoire du rendu", () =>
        {
            var directory = Path.Combine(root, "photos-supplementaires");
            Directory.CreateDirectory(directory);
            for (var i = 100; i < 250; i++) CreatePhoto(directory, i);
            var sw = Stopwatch.StartNew();
            var many = photos.AddRange(Directory.GetFiles(directory, "photo-???.*").Order(StringComparer.Ordinal).Select(Imaging.Inspect));
            Assert(many.Length == 250);
            var grid = page with { Template = Grid.Build(page, new(GridMode.AutoGrid, 4, 4, 0, 0, 0, 0, Distribution.Center)).Template };
            var p = Pagination.Distribute(project with { Pages = [grid], Photos = many }, grid);
            Assert(p.Pages.Length == 16 && p.Pages[^1].Placements.Count == 10);
            var last = p.Pages[^1];
            var media = PrintMedia.Reference(last.Paper, true);
            using var raster = PrintPlan.Create(p, last, media, PrintSize.Exact, false, null, 300, true).Render(p, 105, true, true);
            Console.WriteLine($"    250 références, 16 pages, aperçu final en {sw.ElapsedMilliseconds} ms · " +
                $"{Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024} Mio de mémoire résidente.");
        });
    }

    private static ArtMark Label(string text, double x, double y) =>
        new(ArtTool.Text, BrushTip.Round, 0xFFFAF1CA, 0, .1, 1, [new(x, y)], Text: text);

    private static int HpMedia()
    {
        using var server = new LocalPrintServer();
        using var queues = server.GetPrintQueues();
        foreach (var queue in queues)
        {
            using (queue)
            {
                if (!queue.FullName.Contains("DeskJet 37", StringComparison.OrdinalIgnoreCase)) continue;
                var paper = Paper.Presets.First(p => p.Name == "10 × 15 cm");
                foreach (var requested in new[] { Paper.Presets[1], Paper.Presets[3], paper })
                {
                    var ticket = PrinterGeometry.ForPaper(queue, requested);
                    var caps = queue.GetPrintCapabilities(ticket);
                    if (requested == paper && caps.PageMediaTypeCapability.Contains(PageMediaType.PhotographicGlossy))
                        ticket = queue.MergeAndValidatePrintTicket(ticket, new PrintTicket { PageMediaType = PageMediaType.PhotographicGlossy }).ValidatedPrintTicket;
                    var media = PrinterGeometry.Media(queue, ticket, requested);
                    Console.WriteLine($"{queue.FullName} | {requested.Name} → {ticket.PageMediaSize?.PageMediaSizeName} / {ticket.PageMediaType} | " +
                        $"{media.Paper.Width:0.##} × {media.Paper.Height:0.##} mm | utile {media.Printable.W:0.##} × {media.Printable.H:0.##} mm | " +
                        $"source {(media.DriverMeasured ? "pilote" : "référence")}");
                    Console.WriteLine($"  Supports Windows: {string.Join(", ", caps.PageMediaTypeCapability)}");
                    if (requested == paper)
                        Console.WriteLine($"  Formats photo proches: {string.Join(", ", caps.PageMediaSizeCapability.Where(x =>
                            x.Width * 25.4 / 96 is >= 94 and <= 106 && x.Height * 25.4 / 96 is >= 145 and <= 156).Select(x => x.PageMediaSizeName))}");
                }
            }
        }
        return 0;
    }
}
