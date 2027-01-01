using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra;
using Cadra.Core;
using Cadra.Lab;
using SkiaSharp;
using Geometry = Cadra.Core.Geometry;
using P = Cadra.Core.Parameter;

internal static partial class Program
{
    private static void Phase2(string root, ImmutableArray<Photo> photos, Project original)
    {
        var lab = Path.Combine(root, "lab");
        Directory.CreateDirectory(lab);
        var store = new ProjectStore(Path.Combine(lab, "cache"));
        var photo = photos[0];
        var page = original.Pages[0];
        var cell = Geometry.Cells(page)[0];
        var target = new DevelopTarget(DevelopScope.Occurrence, photo.Id, page.Id, cell.Id);
        var sourceTarget = new DevelopTarget(DevelopScope.Source, photo.Id);
        var neutral = Ramp();
        var lutPath = Path.Combine(lab, "channel-swap.cube");
        File.WriteAllText(lutPath, CubeSwap);
        var lutLibrary = new LutLibrary(Path.Combine(lab, "catalog"));
        LutEntry? savedLut = null;
        Project? styled = null;

        Test("Phase 2 · portées distinctes, variants, historique et Undo/Redo", () =>
        {
            var changed = Development.Set(original, sourceTarget, DevelopState.New.Change(DevelopSettings.Empty.Set(P.Shadows, 18), "Source"));
            var placement = DevelopState.New.Change(DevelopSettings.Empty.Set(P.Exposure, .42).Set(P.Temperature, 9), "Occurrence");
            placement = placement with { Variants = [new(Guid.NewGuid(), "Essai", placement.Settings)] };
            changed = Development.Set(changed, target, placement);
            var recipe = Development.Resolve(changed, changed.Photos[0], changed.Pages[0], cell);
            Near(recipe[P.Exposure], .42f);
            Near(recipe[P.Shadows], 18);
            Near(Development.Resolve(changed, changed.Photos[0])[P.Exposure], 0);
            Assert(Development.Get(changed, target)!.Variants!.Value.Length == 1);
            var history = new History(original);
            history.Change(changed);
            history.Undo(); Assert(Development.Get(history.Current, target) is null);
            history.Redo(); Assert(Development.Get(history.Current, target)!.History!.Value.Length == 1);
            var replace = Pagination.Distribute(changed, changed.Pages[0]);
            Assert(Development.Get(replace, target)!.Settings.Values![P.Exposure] == .42);
        });

        Test("Phase 2 · gris neutres, dégradé monotone et exposition linéaire", () =>
        {
            var d = Recipe(DevelopSettings.Empty.Set(P.Exposure, .25).Set(P.Shadows, 8).Set(P.Contrast, 11).Set(P.Sharpness, 5));
            Assert(ReferenceEquals(DevelopEngine.Apply(neutral, Development.Identity), neutral));
            var result = DevelopEngine.Apply(neutral, d);
            for (var x = 0; x < neutral.Width; x++)
            {
                var v = result.Pixels[x];
                Assert(Math.Abs(v.X - v.Y) < 1e-6 && Math.Abs(v.Y - v.Z) < 1e-6);
                Assert(v.X >= 0 && v.X <= 1 && (x == 0 || v.X >= result.Pixels[x - 1].X - .00001f));
            }
            var value = DevelopEngine.Apply(neutral, Recipe(DevelopSettings.Empty.Set(P.Exposure, 1))).Pixels[64];
            Near(value.X, neutral.Pixels[64].X * 2);
            Assert(Transfer.Encode(Transfer.Decode(.18f)) is > .17999f and < .18001f);
        });

        Test("Phase 2 · TIFF 16 bits, balance et douceur des hautes lumières", () =>
        {
            var tiff = photos.First(p => p.Path.EndsWith("photo-05.tiff", StringComparison.OrdinalIgnoreCase));
            var t = LinearCodec.Decode(tiff, 400);
            Assert(t.Pixels.Take(t.Width).Select(p => p.X).Distinct().Count() >= 230);
            var input = new LinearImage(1, 1, [new(.58f, .58f, .58f, 1)]);
            var hot = DevelopEngine.Apply(input, Recipe(DevelopSettings.Empty.Set(P.Exposure, 1))).Pixels[0];
            var safe = DevelopEngine.Apply(input, Recipe(DevelopSettings.Empty.Set(P.Exposure, 1).Set(P.Recovery, 75))).Pixels[0];
            Assert(hot.X == 1 && safe.X < .99f && safe.X > .58f && safe.X == safe.Z);
            var balanced = DevelopEngine.Apply(input, Recipe(DevelopSettings.Empty.Set(P.Temperature, 25))).Pixels[0];
            Assert(balanced.X > balanced.Y && balanced.Y > balanced.Z);
        });

        Test("Phase 2 · AUTO Natural, cinq modes, intensité, ombres et protections", () =>
        {
            var stats = AutoEnhance.Analyze(neutral);
            var proposed = AutoEnhance.Propose(stats, AutoMode.Natural, true);
            Assert(!proposed.ContainsKey(P.Temperature) && !proposed.ContainsKey(P.Tint));
            var night = new LinearImage(neutral.Width, neutral.Height, neutral.Pixels.Select(p => new Vector4(p.X * .07f, p.Y * .11f, p.Z * .13f, 1)).ToArray());
            var nightStats = AutoEnhance.Analyze(night);
            var nightNatural = AutoEnhance.Propose(nightStats, AutoMode.Natural, true);
            Assert(nightNatural[P.Exposure] <= .14 && !nightNatural.ContainsKey(P.Tint));
            Assert(Enum.GetValues<AutoMode>().Select(m => AutoEnhance.Propose(stats, m, false)[P.Contrast]).Distinct().Count() >= 4);
            var auto = DevelopSettings.Empty.Auto(nightNatural, AutoMode.Natural) with { AutoAmount = .5 };
            Near(Recipe(auto)[P.Exposure], (float)nightNatural[P.Exposure] * .5f);
            Near(Recipe(auto.Set(P.Exposure, -.25))[P.Exposure], -.25);
            var corrected = DevelopEngine.Apply(night, Recipe(auto));
            Assert(AutoEnhance.Analyze(corrected).Median < .38);
        });

        Test("Phase 2 · CUBE 1D/3D, domaines, ordre R rapide, ZIP et rejet invalide", () =>
        {
            savedLut = lutLibrary.Import(lutPath, "QA");
            var cube = LutCache.Get(savedLut.Source);
            var color = new Vector3(.16f, .53f, .79f);
            Assert(Vector3.Distance(cube.Apply(color), new(.79f, .53f, .16f)) < 2e-6);
            using var shaper = Text("LUT_1D_SIZE 2\nDOMAIN_MIN -1 -1 -1\nDOMAIN_MAX 1 1 1\n0 0 0\n1 1 1\n");
            var one = LutTable.Read(shaper, LutFormat.Cube);
            Assert(Vector3.Distance(one.Apply(new(-1, 0, 1)), new(0, .5f, 1)) < 2e-6);
            using var truncated = Text("LUT_3D_SIZE 2\n0 0 0\n");
            Throws<InvalidDataException>(() => LutTable.Read(truncated, LutFormat.Cube));
            var zip = Path.Combine(lab, "looks.zip");
            ProjectStore.Atomic(zip, output =>
            {
                using var pack = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
                using var entry = pack.CreateEntry("Artistic/channel-swap.cube").Open();
                entry.Write(Encoding.UTF8.GetBytes(CubeSwap));
            });
            Assert(lutLibrary.ImportZip(zip).Single().Source.Id == savedLut.Source.Id);
            var unsafeZip = Path.Combine(lab, "invalid-look.zip");
            ProjectStore.Atomic(unsafeZip, output =>
            {
                using var pack = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
                using var entry = pack.CreateEntry("../escaped.cube").Open();
                entry.Write(Encoding.UTF8.GetBytes(CubeSwap));
            });
            Throws<InvalidDataException>(() => lutLibrary.ImportZip(unsafeZip));
        });

        Test("Phase 2 · 3DL ordre B rapide et HaldCLUT validé", () =>
        {
            using var flame = Text("0 341 682 1023\n" + string.Join('\n', from r in new[] {0, 255}
                from g in new[] {0, 255} from b in new[] {0, 255} select $"{r} {g} {b}"));
            var table = LutTable.Read(flame, LutFormat.ThreeDl);
            var probe = new Vector3(.19f, .66f, .87f);
            Assert(Vector3.Distance(table.Apply(probe), probe) < .001f);
            var pixels = new byte[8 * 8 * 4];
            for (var i = 0; i < 64; i++)
            {
                pixels[i * 4] = (byte)((i / 16) * 85);
                pixels[i * 4 + 1] = (byte)((i / 4 % 4) * 85);
                pixels[i * 4 + 2] = (byte)((i % 4) * 85);
                pixels[i * 4 + 3] = 255;
            }
            using var hald = new MemoryStream();
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(8, 8, 96, 96, PixelFormats.Bgra32, null, pixels, 32)));
            png.Save(hald);
            hald.Position = 0;
            Assert(Vector3.Distance(LutTable.Read(hald, LutFormat.HaldPng).Apply(probe), probe) < .002f);
            using var invalid = new MemoryStream();
            var empty = new PngBitmapEncoder();
            empty.Frames.Add(BitmapFrame.Create(BitmapSource.Create(8, 8, 96, 96, PixelFormats.Bgr32, null, new byte[256], 32)));
            empty.Save(invalid);
            invalid.Position = 0;
            Throws<InvalidDataException>(() => LutTable.Read(invalid, LutFormat.HaldPng));
        });

        if (File.Exists(Path.Combine(LutLibrary.Root, "cadra-selection", "selection.json")) &&
            Directory.Exists(Path.Combine(LutLibrary.Root, "mine")))
        Test("Phase 2 · bibliothèque locale classée et corpus personnel", () =>
        {
            var imported = lutLibrary.Seed();
            Assert(imported.Errors.Length == 0);
            var counts = imported.Entries.GroupBy(x => x.Category).ToDictionary(g => g.Key, g => g.Count());
            Assert(counts["Mes LUTs"] == 18);
            Assert(counts["Camera"] == 1 && counts["Artistic"] == 12 && counts["Filter"] == 18 &&
                counts["Monochrome"] == 5 && counts["Film"] == 8 && counts["Portrait"] == 6);
            Console.WriteLine("    50 LUTs sélectionnées et 18 personnelles chargées.");
        });
        else Console.WriteLine("SKIP · corpus LUT local absent");

        Test("Phase 2 · LUT graduée, film, réglages persistants et ouverture portable", () =>
        {
            var entry = savedLut!;
            var p = original with { Luts = ImmutableDictionary<string, LutSource>.Empty.Add(entry.Source.Id, entry.Source) };
            var stats = AutoEnhance.Analyze(LinearCodec.Decode(photo, 400));
            var edit = FilmLibrary.Profiles[0].Apply(DevelopSettings.Empty.Auto(AutoEnhance.Propose(stats, AutoMode.Natural, true), AutoMode.Natural))
                .Set(P.Exposure, .61).Set(P.Temperature, -8).Set(P.Sharpness, 14) with { Lut = new(entry.Source.Id, .44) };
            var state = DevelopState.New.Change(edit, "Développement de test") with { Variants = [new(Guid.NewGuid(), "Film", edit)] };
            styled = Development.Set(p, target, state);
            var path = Path.Combine(root, "CADRA-phase2-demonstration.cadra");
            store.Save(styled, path, portable: true);
            var loaded = store.Load(path);
            Assert(loaded.Photos.Length == 100 && loaded.Pages.Length == 7);
            var restored = Development.Get(loaded, target)!;
            Assert(restored.Settings.Lut?.Strength == .44 && restored.Settings.Film == FilmLibrary.Profiles[0].Name &&
                restored.Settings.Values![P.Exposure] == .61 && restored.Variants!.Value.Length == 1);
            var bundleLut = loaded.Luts![entry.Source.Id];
            Assert(Hash(bundleLut.Path) == entry.Source.Id);
            var point = new LinearImage(1, 1, [new(Transfer.Decode(new Vector3(.2f, .45f, .8f)), 1)]);
            var a = DevelopEngine.Apply(point, Recipe(new(Lut: new(entry.Source.Id, 0)), entry.Source)).Pixels[0];
            var b = DevelopEngine.Apply(point, Recipe(new(Lut: new(entry.Source.Id, .5)), entry.Source)).Pixels[0];
            Assert(Math.Abs(Transfer.Encode(b.X) - .5f) < 2e-6f);
            Assert(a.X < b.X);
        });

        Test("Phase 2 · profils ICC WIC et conservation des dimensions", () =>
        {
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color", "sRGB Color Space Profile.icm");
            Assert(Profiles.ColorModel(profile) == "RGB ");
            using var originalBitmap = DevelopEngine.Render(photo, 400);
            var preview = Imaging.Wpf(originalBitmap);
            var proof = Profiles.Proof(preview, profile);
            Assert(proof.PixelWidth == preview.PixelWidth && proof.PixelHeight == preview.PixelHeight);
            var px1 = new byte[4]; var px2 = new byte[4];
            var sample = new System.Windows.Int32Rect(40, 55, 1, 1);
            preview.CopyPixels(sample, px1, 4, 0);
            proof.CopyPixels(sample, px2, 4, 0);
            Assert(px1.Zip(px2).All(p => Math.Abs(p.First - p.Second) < 5));
        });

        Test("Phase 2 · profil Display P3 embarqué vers sRGB", () =>
        {
            using var p3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
            using var srgb = SKColorSpace.CreateSrgb();
            using var source = new SKBitmap(new SKImageInfo(50, 50, SKColorType.Bgra8888, SKAlphaType.Premul, p3));
            for (var y = 0; y < source.Height; y++)
                for (var x = 0; x < source.Width; x++)
                    System.Runtime.InteropServices.Marshal.WriteInt32(source.GetPixels(), y * source.RowBytes + x * 4,
                        unchecked((int)0xFFBF694A));
            source.NotifyPixelsChanged();
            var path = Path.Combine(lab, "p3.png");
            using (var png = source.Encode(SKEncodedImageFormat.Png, 100)) ProjectStore.Atomic(path, png.SaveTo);
            using var reference = new SKBitmap(new SKImageInfo(50, 50, SKColorType.Bgra8888, SKAlphaType.Premul, srgb));
            using (var sk = new SKCanvas(reference))
                sk.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
            using var output = DevelopEngine.Render(Imaging.Inspect(path), 50);
            var pixel = output.GetPixel(25, 25);
            var expected = reference.GetPixel(25, 25);
            Console.WriteLine($"    P3 191/105/74 → sRGB {pixel.Red}/{pixel.Green}/{pixel.Blue}, référence {expected.Red}/{expected.Green}/{expected.Blue}.");
            Assert(Math.Abs(pixel.Red - expected.Red) <= 3 && Math.Abs(pixel.Green - expected.Green) <= 3 &&
                Math.Abs(pixel.Blue - expected.Blue) <= 3 && pixel.Red > 196);
        });

        Test("Phase 2 · perspective, recadrage et rendu composition non déformé", () =>
        {
            var a = LinearCodec.Decode(photo, 400);
            var b = DevelopEngine.Apply(a, Recipe(DevelopSettings.Empty.Set(P.CropLeft, 10).Set(P.CropRight, 10)
                .Set(P.Rotation, 4).Set(P.Horizontal, 12)));
            Assert(b.Width == (int)Math.Round(a.Width * .8) && b.Height == a.Height);
            var p = styled!;
            using var before = PageRenderer.Raster(page, original.Photos.ToDictionary(x => x.Id), 150, original);
            using var after = PageRenderer.Raster(p.Pages[0], p.Photos.ToDictionary(x => x.Id), 150, p);
            Assert(after.Width == before.Width && after.Height == before.Height);
            var sampleX = (int)(cell.Inner.CenterX * 150 / 25.4);
            var sampleY = (int)(cell.Inner.CenterY * 150 / 25.4);
            Assert(before.GetPixel(sampleX, sampleY) != after.GetPixel(sampleX, sampleY));
        });

        Test("Phase 2 · extension .NET isolée en processus et sortie réelle", () =>
        {
            var dir = Path.Combine(lab, "plugin");
            Directory.CreateDirectory(dir);
            var assembly = typeof(TestFilter).Assembly.Location;
            var manifest = new ExtensionManifest("test-filter", "Test", "1", 1, "Test local", "Atténuation du rouge",
                Path.GetFileName(assembly), typeof(TestFilter).FullName);
            var entry = new ExtensionEntry(manifest, ExtensionKind.DotNet, assembly, ExtensionRunner.Hash(assembly), Enabled: true);
            var result = Path.Combine(dir, "result.png");
            if (File.Exists(result)) File.Delete(result);
            var configuration = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!.Name;
            var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
            var host = Path.Combine(repo, "src", "App", "bin", configuration, "net10.0-windows", "CADRA.exe");
            ExtensionRunner.Run(entry, photo.Path, result, host).GetAwaiter().GetResult();
            var edited = Imaging.Inspect(result);
            using var a = DevelopEngine.Render(photo, 400);
            using var b = DevelopEngine.Render(edited, 400);
            Assert(a.Width == b.Width && a.Height == b.Height && b.GetPixel(20, 30).Red < a.GetPixel(20, 30).Red);
        });

        Test("Phase 2 · lecture d’une archive du jalon phase 1", () =>
        {
            var earlier = Path.GetFullPath(Path.Combine("artifacts", "qa", "session-100-validee.cadra"));
            if (!File.Exists(earlier))
            {
                earlier = Path.Combine(lab, "v1.cadra");
                using var file = File.Create(earlier);
                using var archive = new ZipArchive(file, ZipArchiveMode.Create);
                using var json = archive.CreateEntry("project.json").Open();
                var opts = new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                    IgnoreReadOnlyProperties = true,
                    Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
                };
                System.Text.Json.JsonSerializer.Serialize(json, new Archive(1, original, []), opts);
            }
            Assert(store.Load(earlier).Photos.Length == 100);
        });
    }

    private static ResolvedDevelopment Recipe(DevelopSettings settings, LutSource? lut = null)
    {
        var photo = new Photo(Guid.Empty, "Sonde", "", 1, 1, 96, 96);
        var p = Project.New() with { Development = new(settings),
            Luts = lut is null ? null : ImmutableDictionary<string, LutSource>.Empty.Add(lut.Id, lut) };
        return Development.Resolve(p, photo);
    }

    private static LinearImage Ramp()
    {
        const int w = 256, h = 80;
        return new(w, h, Enumerable.Range(0, w * h).Select(i =>
            new Vector4(new Vector3(Transfer.Decode((i % w) / 255f)), 1)).ToArray());
    }

    private static MemoryStream Text(string value) => new(Encoding.UTF8.GetBytes(value));

    private const string CubeSwap = """
        TITLE "R B"
        LUT_3D_SIZE 2
        0 0 0
        0 0 1
        0 1 0
        0 1 1
        1 0 0
        1 0 1
        1 1 0
        1 1 1
        """;
}

public sealed class TestFilter : ICadraFilterV1
{
    public void Apply(Span<float> rgba, int width, int height, IReadOnlyDictionary<string, double> parameters)
    {
        for (var i = 0; i < rgba.Length; i += 4) rgba[i] *= .5f;
    }
}
