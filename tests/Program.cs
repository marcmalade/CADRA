using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Printing;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra;
using Cadra.Core;
using SkiaSharp;
using Geometry = Cadra.Core.Geometry;

internal static partial class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--printers")) return Printers();
        if (args.Contains("--hp-media")) return HpMedia();
        if (args.Contains("--bench-unplaced")) return UnplacedBenchmark();
        if (args.FirstOrDefault() == "--references") return References(args);
        var root = Path.GetFullPath(args.FirstOrDefault() ?? Path.Combine("artifacts", "qa"));
        Directory.CreateDirectory(root);
        var inputs = Path.Combine(root, "photos");
        Directory.CreateDirectory(inputs);
        var store = new ProjectStore(Path.Combine(root, "cache"));
        var source = Project.New();
        var page = source.Pages[0];
        var spec = new GridSpec(GridMode.AutoGrid, 4, 4, 0, 0, 0, 0, Distribution.Center);
        var grid = page with { Template = Grid.Build(page, spec).Template };
        var photos = ImmutableArray<Photo>.Empty;
        Project? project = null;

        Test("Import réel de 100 images JPEG, PNG, TIFF 8/16 bits, BMP et WebP", () =>
        {
            for (var i = 0; i < 100; i++) CreatePhoto(inputs, i);
            photos = [.. Directory.GetFiles(inputs).Order(StringComparer.Ordinal).Select(Imaging.Inspect)];
            Assert(photos.Length == 100 && photos.All(p => p.Width >= 240 && p.Height >= 240));
            using var file = File.OpenRead(Path.Combine(inputs, "photo-05.tiff"));
            var decoder = new TiffBitmapDecoder(file, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            Assert(decoder.Frames[0].Format == PixelFormats.Gray16);
            var rotated = photos[0];
            using var raw = Imaging.Load(rotated, 400);
            using var display = Imaging.Load(rotated with { Orientation = 6, Width = rotated.Height, Height = rotated.Width }, 400);
            Assert(display.Width == raw.Height && display.Height == raw.Width);
            Assert(display.GetPixel(display.Width - 20, 20) == raw.GetPixel(20, 19));
        });

        Test("Grille 4 × 4, dimensions A4 et gouttières mesurées", () =>
        {
            var cells = Geometry.Cells(grid);
            Assert(cells.Length == 16);
            Near(cells[0].Bounds.W, 45.25);
            Near(cells[0].Bounds.H, 67);
            Near(cells[1].Bounds.X - cells[0].Bounds.Right, 3);
            Near(cells[^1].Bounds.Right, 200);
            Near(cells[^1].Bounds.Bottom, 287);
            Assert(cells.All(c => grid.Content.Contains(c.Bounds)));
        });

        Test("37 et 100 photos paginées en 16+16+5 puis 6×16+4", () =>
        {
            var seed = source with { Pages = [grid], Photos = photos };
            var shortRun = Pagination.Distribute(seed with { Photos = [.. photos.Take(37)] }, grid);
            Assert(shortRun.Pages.Select(p => p.Placements.Count).SequenceEqual([16, 16, 5]));
            project = Pagination.Distribute(seed, grid);
            Assert(project.Pages.Select(p => p.Placements.Count).SequenceEqual([16, 16, 16, 16, 16, 16, 4]));
            Assert(project.Pages.SelectMany(p => Geometry.Cells(p).Select(c => p.Placements.GetValueOrDefault(c.Id)?.PhotoId))
                .OfType<Guid>().SequenceEqual(photos.Select(p => p.Id)));
        });

        Test("Filtre inutilisées : pages multiples, répétitions, ordre et placements sans photo", () =>
        {
            var cells = Geometry.Cells(grid);
            var first = grid with { Placements = grid.Placements.Add(cells[0].Id, new Placement(photos[0].Id, Locked: true)) };
            var second = grid with { Id = Guid.NewGuid(), Placements = grid.Placements
                .Add(cells[0].Id, new Placement(photos[0].Id))
                .Add(cells[1].Id, new Placement(photos[2].Id))
                .Add(cells[2].Id, new Placement(null, Locked: true)) };
            var sample = source with { Photos = [.. photos.Take(5)], Pages = [first, second] };
            Assert(Pagination.Unplaced(sample, [photos[4], photos[0], photos[1], photos[2]])
                .Select(p => p.Id).SequenceEqual([photos[4].Id, photos[1].Id]));
            Assert(Pagination.Unplaced(sample with { Pages = [first] }, sample.Photos)
                .Select(p => p.Id).SequenceEqual(photos.Skip(1).Take(4).Select(p => p.Id)));
        });

        Test("Remplacement, dépôt multiple, cadrage conservé et verrouillage", () =>
        {
            var c = Geometry.Cells(grid)[0];
            var initial = new Placement(photos[0].Id, FitMode.Crop, Zoom: 1.42, OffsetX: -2.5, Degrees: 9, Crop: new(.1, .1, .8, .8));
            var edit = grid with { Placements = grid.Placements.Add(c.Id, initial) };
            var after = Pagination.Put(edit, c.Id, [photos[1].Id, photos[2].Id, photos[3].Id]);
            Assert(after.Placements.Count == 3 && after.Placements[c.Id] == initial with { PhotoId = photos[1].Id, Manual = true });
            var locked = after with { Placements = after.Placements.SetItem(c.Id, after.Placements[c.Id] with { Locked = true }) };
            Throws<InvalidOperationException>(() => Pagination.Put(locked, c.Id, [photos[0].Id]));
        });

        Test("Mode hybride, emplacements occupés et réservés inchangés", () =>
        {
            var model = project!.Pages[0];
            var c = Geometry.Cells(model)[0];
            var guarded = model with { Placements = model.Placements.SetItem(c.Id,
                model.Placements[c.Id] with { Zoom = 1.13, Locked = true, Manual = true }) };
            var input = project with { Pages = project.Pages.SetItem(0, guarded), Flow = Flow.Hybrid };
            var result = Pagination.Distribute(input, guarded);
            Assert(result.Pages.Length == 7 && result.Pages[0].Placements[c.Id] == guarded.Placements[c.Id]);
            Assert(result.Pages.Zip(input.Pages).All(x => x.First.Id == x.Second.Id &&
                x.First.Placements.SequenceEqual(x.Second.Placements)));
            var extra = Pagination.Distribute(project with { Pages = [guarded], Photos = [.. photos.Take(18)] }, guarded);
            Assert(extra.Pages.Length == 2 && extra.Pages[0].Placements[c.Id].Locked);
            Throws<InvalidOperationException>(() => Pagination.Distribute(input with { Flow = Flow.Manual }, guarded));
        });

        Test("Dimensions exactes, impossible sans réduction, grille intelligente et modes uniformes", () =>
        {
            var exact = spec with { Mode = GridMode.ExactSize, Rows = 0, Columns = 0, Width = 50, Height = 50 };
            var exactPage = page with { Template = Grid.Build(page, exact).Template };
            Assert(Geometry.Cells(exactPage).Length == 15);
            foreach (var c in Geometry.Cells(exactPage)) { Near(c.Bounds.W, 50); Near(c.Bounds.H, 50); }
            Throws<InvalidDataException>(() => Grid.Build(page, exact with { Width = 250 }));
            Throws<InvalidDataException>(() => Grid.Build(page, exact with { Columns = 4 }));
            var rotated = Grid.Build(page, exact with { Width = 70, Height = 55, Optimize = true });
            Assert(rotated.Capacity == 9);
            Assert(Geometry.Cells(page with { Template = rotated.Template }).All(c => c.Bounds.W == 55 && c.Bounds.H == 70));
            var smaller = Grid.Reflow(exactPage, exactPage with { Paper = Paper.Presets[2] }, photos);
            Assert(Geometry.Cells(smaller).Length == 6 && Geometry.Cells(smaller).All(c => c.Bounds.W == 50));
            var smart = Grid.Build(page, spec with { Mode = GridMode.SmartDistribute, Count = 37 }, photos);
            Assert(smart.Capacity == 37);
            foreach (var mode in new[] { GridMode.UniformWidth, GridMode.UniformHeight, GridMode.UniformLongEdge, GridMode.UniformShortEdge })
            {
                var uniform = Grid.Build(page, exact with { Mode = mode, Width = 32, Count = 6 }, photos);
                var cells = Geometry.Cells(page with { Template = uniform.Template });
                Assert(cells.Length == 6);
                foreach (var c in cells) Near(mode switch
                {
                    GridMode.UniformWidth => c.Bounds.W, GridMode.UniformHeight => c.Bounds.H,
                    GridMode.UniformLongEdge => Math.Max(c.Bounds.W, c.Bounds.H),
                    _ => Math.Min(c.Bounds.W, c.Bounds.H)
                }, 32);
            }
        });

        Test("Subdivision récursive, reflow A5, détachement précis, rejet de chevauchement", () =>
        {
            var leaf = Region.Leaf();
            var child = Geometry.Split(leaf, 2, 1, .62);
            var first = child.Children[0];
            var nested = Geometry.Rewrite(new("Asymétrique", child, []), first.Id, n => Geometry.Split(n, 2, 3));
            var custom = page with { Template = nested };
            var cells = Geometry.Cells(custom);
            Assert(cells.Length == 7 && cells[0].Id == leaf.Id);
            var small = custom with { Paper = Paper.Presets[2] };
            Assert(Geometry.Cells(small).All(c => small.Content.Contains(c.Bounds)));
            var prior = cells[0];
            var newBox = prior.Bounds with { W = prior.Bounds.W - 2, H = prior.Bounds.H - 3 };
            var resized = Geometry.SetBounds(custom, new Dictionary<Guid, Box> { [prior.Id] = newBox });
            var edited = Geometry.Cells(resized);
            Assert(resized.Template.Root is not null && edited.Length == cells.Length && edited.Single(c => c.Id == prior.Id).Floating);
            Near(edited.Single(c => c.Id == prior.Id).Bounds.W, newBox.W);
            Assert(cells.Skip(1).All(c => edited.Single(e => e.Id == c.Id).Bounds == c.Bounds));
            var overlapping = Geometry.SetBounds(custom, new Dictionary<Guid, Box> { [prior.Id] = cells[1].Bounds });
            Throws<InvalidDataException>(() => Geometry.Cells(overlapping));
            var cardFile = Path.Combine(root, "custom-template.json");
            ProjectStore.WriteJson(cardFile, new TemplateCard("Asymétrique", "QA", custom));
            var reopened = ProjectStore.ReadJson<TemplateCard>(cardFile);
            Assert(Geometry.Cells(reopened.Page).Select(c => c.Bounds).SequenceEqual(cells.Select(c => c.Bounds)));
        });

        Test("Bibliothèque et formats, dimensions identité/diapositive", () =>
        {
            Assert(TemplateLibrary.BuiltIn.Length == 43);
            foreach (var card in TemplateLibrary.BuiltIn) ProjectStore.CheckPage(card.Page);
            var slide = Geometry.Cells(TemplateLibrary.BuiltIn.Single(x => x.Category == "Diapositives").Page)[0];
            Near(slide.Outer.W, 50); Near(slide.Outer.H, 50); Near(slide.Inner.W, 36); Near(slide.Inner.H, 24);
            var id = Geometry.Cells(TemplateLibrary.BuiltIn.Single(x => x.Category == "Identité").Page)[0];
            Near(id.Outer.W, 35); Near(id.Outer.H, 45);
        });

        Test("Projet lié portable et relocalisation, octets originaux conservés", () =>
        {
            var model = project!;
            var linked = Path.Combine(root, "100-photos.cadra");
            var bundle = Path.Combine(root, "100-photos-portable.cadra");
            var original = Hash(photos[0].Path);
            store.Save(model, linked, false);
            store.Save(model, bundle, true);
            var loaded = store.Load(linked);
            Assert(loaded.Photos.SequenceEqual(model.Photos));
            Assert(loaded.Pages.Zip(model.Pages).All(pair => pair.First.Id == pair.Second.Id &&
                pair.First.Placements.OrderBy(x => x.Key).SequenceEqual(pair.Second.Placements.OrderBy(x => x.Key))));
            var moved = photos[0].Path + ".moved";
            File.Move(photos[0].Path, moved, true);
            try
            {
                Assert(!File.Exists(store.Load(linked).Photos[0].Path));
                var portable = store.Load(bundle);
                Assert(portable.Photos.All(p => p.Embedded && File.Exists(p.Path)));
                Assert(Hash(portable.Photos[0].Path) == original);
                Assert(portable.Pages[6].Placements.Count == 4);
            }
            finally { File.Move(moved, photos[0].Path, true); }
            Assert(Hash(photos[0].Path) == original);
        });

        Test("Sauvegarde atomique et refus d’une ressource modifiée", () =>
        {
            var good = Path.Combine(root, "100-photos.cadra");
            var before = Hash(good);
            Throws<IOException>(() => ProjectStore.Atomic(good, stream => { stream.WriteByte(65); throw new IOException("interruption"); }));
            Assert(Hash(good) == before);
            var bundle = Path.Combine(root, "100-photos-portable.cadra");
            var corrupt = Path.Combine(root, "invalid-integrity.cadra");
            File.Copy(bundle, corrupt, true);
            using (var zip = ZipFile.Open(corrupt, ZipArchiveMode.Update))
            using (var stream = zip.Entries.First(e => e.FullName.StartsWith("assets/")).Open())
            {
                var first = stream.ReadByte();
                stream.Position = 0;
                stream.WriteByte((byte)(first ^ 0xff));
            }
            Throws<InvalidDataException>(() => store.Load(corrupt));
            Assert(store.Load(bundle).Photos.Length == 100);
        });

        Test("Undo, redo, profondeur et projet modifié", () =>
        {
            var history = new History(source, 2);
            history.Change(source with { Photos = [photos[0]] });
            history.Change(project!);
            history.Undo(); Assert(history.Current.Photos.Length == 1);
            history.Redo(); Assert(history.Current.Photos.Length == 100);
            history.Limit = 1;
            history.Undo(); Assert(!history.CanUndo);
            history.Change(source); Assert(!history.CanRedo);
        });

        Test("Rendu physique A4 à 300 DPI, photo et aperçu raster", () =>
        {
            var active = project!.Pages[0] with { Cuts = Cuts.Corners };
            using var raster = PageRenderer.Raster(active, photos.ToDictionary(p => p.Id), 300);
            Assert(raster.Width == 2480 && raster.Height == 3508);
            var c = Geometry.Cells(active)[0];
            var x = (int)Math.Round(c.Inner.CenterX * 300 / 25.4);
            var y = (int)Math.Round(c.Inner.CenterY * 300 / 25.4);
            Assert(raster.GetPixel(x, y) != SKColors.White);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Imaging.Wpf(raster, 300)));
            var path = Path.Combine(root, "apercu-300dpi.png");
            ProjectStore.Atomic(path, encoder.Save);
            using var file = File.OpenRead(path);
            var image = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Assert(Math.Abs(image.DpiX - 300) < .1 && Math.Abs(image.DpiY - 300) < .1);
        });

        Test("Import masque SVG simple et rejet du SVG complexe", () =>
        {
            var mask = Path.Combine(root, "mask.svg");
            File.WriteAllText(mask, """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><path d="M50 0 L100 50 L50 100 L0 50 Z"/></svg>""");
            var style = Imaging.ReadMask(mask, new Frame());
            Assert(style.Shape == Shape.Svg && style.SvgViewBox == new Box(0, 0, 100, 100));
            File.WriteAllText(mask, """<svg viewBox="0 0 100 100"><circle cx="50" cy="50" r="50"/></svg>""");
            Throws<InvalidDataException>(() => Imaging.ReadMask(mask, new Frame()));
        });
        if (project is not null && photos.Length == 100)
        {
            Phase2(root, photos, project);
            Phase3(root, photos);
            Cutouts(root, photos[0]);
            Composition(root);
        }
        Console.WriteLine($"{_passed} réussi(s), {_failed} en échec.");
        return _failed == 0 ? 0 : 1;
    }

    private static void CreatePhoto(string root, int i)
    {
        var ext = new[] { ".jpg", ".png", ".tif", ".bmp", ".webp", ".tiff" }[i % 6];
        var path = Path.Combine(root, $"photo-{i:00}{ext}");
        var (w, h) = i % 2 == 0 ? (370, 250) : (240, 390);
        if (i % 6 == 5)
        {
            var bytes = new ushort[w * h];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++) bytes[y * w + x] = (ushort)(1200 + x * 152);
            var bitmap = BitmapSource.Create(w, h, 300, 300, PixelFormats.Gray16, null, bytes, w * 2);
            var encoder = new TiffBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            ProjectStore.Atomic(path, encoder.Save);
            return;
        }
        using var sk = new SKBitmap(w, h);
        using var canvas = new SKCanvas(sk);
        var colors = new[] { SKColor.Parse("#35698B"), SKColor.Parse("#B16B53"), SKColor.Parse("#2E6D61"),
            SKColor.Parse("#DD9D42"), SKColor.Parse("#7A5B8C") };
        canvas.Clear(colors[i % colors.Length]);
        using var paint = new SKPaint { IsAntialias = true };
        using var shader = SKShader.CreateLinearGradient(new(0, 0), new(w, h), [colors[i % colors.Length],
            colors[(i + 1) % colors.Length]], null, SKShaderTileMode.Clamp);
        paint.Shader = shader;
        canvas.DrawRect(0, 0, w, h, paint);
        paint.Shader = null;
        paint.Color = new SKColor(245, 233, 207, 235);
        canvas.DrawCircle(w * .62f, h * .37f, Math.Min(w, h) * .19f, paint);
        using var font = new SKFont(SKTypeface.Default, 27);
        canvas.DrawText(i.ToString("00"), w * .14f, h * .84f, SKTextAlign.Left, font, paint);
        if (i % 6 is 2 or 3)
        {
            BitmapEncoder encoder = i % 6 == 2 ? new TiffBitmapEncoder() : new BmpBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Imaging.Wpf(sk, 300)));
            ProjectStore.Atomic(path, encoder.Save);
        }
        else
        {
            using var data = sk.Encode((i % 6) switch { 0 => SKEncodedImageFormat.Jpeg, 4 => SKEncodedImageFormat.Webp,
                _ => SKEncodedImageFormat.Png }, 94);
            ProjectStore.Atomic(path, data.SaveTo);
        }
    }

    private static int Printers()
    {
        try
        {
            using var server = new LocalPrintServer();
            var queues = server.GetPrintQueues().ToArray();
            Console.WriteLine($"Files Windows : {queues.Length}");
            foreach (var queue in queues)
            {
                using (queue)
                {
                    try
                    {
                        var ticket = queue.UserPrintTicket ?? queue.DefaultPrintTicket;
                        var original = ticket.PageMediaSize?.PageMediaSizeName?.ToString() ?? "inconnu";
                        var a4 = new PrintTicket { PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4),
                            PageOrientation = PageOrientation.Portrait };
                        var merged = queue.MergeAndValidatePrintTicket(ticket, a4).ValidatedPrintTicket;
                        var caps = queue.GetPrintCapabilities(merged);
                        var media = merged.PageMediaSize?.PageMediaSizeName;
                        Console.WriteLine($"{queue.Name} | courant {original} | A4 demandé : {media} | prêt {queue.QueueStatus}");
                        if (caps.PageImageableArea is { } b && caps.OrientedPageMediaWidth is { } w && caps.OrientedPageMediaHeight is { } h)
                        {
                            const double mm = 25.4 / 96;
                            Console.WriteLine($"  Format {w * mm:0.##}×{h * mm:0.##} mm ; image {b.ExtentWidth * mm:0.##}×{b.ExtentHeight * mm:0.##} mm" +
                                $" ; gauche {b.OriginWidth * mm:0.##}, haut {b.OriginHeight * mm:0.##}, " +
                                $"droite {(w - b.OriginWidth - b.ExtentWidth) * mm:0.##}, bas {(h - b.OriginHeight - b.ExtentHeight) * mm:0.##} mm");
                        }
                    }
                    catch (PrintSystemException e) { Console.WriteLine($"{queue.Name} | {e.Message}"); }
                }
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    private static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private static void Near(double a, double b) { if (Math.Abs(a - b) > 1e-7) throw new Exception($"Attendu {b}, obtenu {a}."); }
    private static void Assert(bool result) { if (!result) throw new Exception("Assertion non satisfaite."); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Attendu : {typeof(T).Name}.");
    }
    private static void Test(string title, Action test)
    {
        try { test(); Console.WriteLine($"OK  {title}"); _passed++; }
        catch (Exception e) { Console.Error.WriteLine($"KO  {title}\n{e}"); _failed++; }
    }
}
