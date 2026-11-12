using System.Collections.Immutable;
using System.IO;
using Cadra;
using Cadra.Core;
using Cadra.Lab;
using SkiaSharp;

internal static partial class Program
{
    private sealed record ReferenceStats(string Name, double Before, double After, double BeforeWhite, double AfterWhite,
        ImmutableDictionary<Parameter, double> Auto);

    private static int References(string[] args)
    {
        if (args.Length < 4) throw new ArgumentException("Usage : --references dossier image1 image2 …");
        var output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        var stats = new List<ReferenceStats>();
        const int tileW = 460, tileH = 300, rowHeight = 332;
        using var strip = new SKBitmap(tileW * 2 + 28, rowHeight * (args.Length - 2) + 32);
        using var canvas = new SKCanvas(strip);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 15);
        canvas.Clear(SKColor.Parse("#1A1A1A"));
        canvas.DrawText("Original", 14, 22, SKTextAlign.Left, font, paint);
        canvas.DrawText("AUTO NATURAL", tileW + 14, 22, SKTextAlign.Left, font, paint);
        var index = 0;
        var images = ImmutableArray.CreateBuilder<Photo>();
        foreach (var file in args.Skip(2))
        {
            var photo = Imaging.Inspect(file);
            var input = LinearCodec.Decode(photo, 620);
            var before = AutoEnhance.Analyze(input);
            var settings = DevelopSettings.Empty.Auto(AutoEnhance.Propose(before, AutoMode.Natural, true), AutoMode.Natural);
            var changed = DevelopEngine.Apply(input, Recipe(settings));
            var after = AutoEnhance.Analyze(changed);
            var y = rowHeight * index++ + 30;
            using var initial = LinearCodec.Encode(input);
            using var corrected = LinearCodec.Encode(changed);
            void Draw(SKBitmap bitmap, int x)
            {
                var ratio = Math.Min((double)tileW / bitmap.Width, (double)tileH / bitmap.Height);
                var w = (float)(bitmap.Width * ratio);
                var h = (float)(bitmap.Height * ratio);
                using var image = SKImage.FromBitmap(bitmap);
                canvas.DrawImage(image, SKRect.Create(x + (tileW - w) / 2, y + (tileH - h) / 2, w, h),
                    new SKSamplingOptions(SKCubicResampler.Mitchell));
            }
            Draw(initial, 14);
            Draw(corrected, tileW + 14);
            canvas.DrawText($"{photo.Name}    EV {settings.Values![Parameter.Exposure]:+0.00;-0.00;0.00}    " +
                $"Médiane {before.Median:F2} → {after.Median:F2}    Blancs {before.ClippedWhite:P1} → {after.ClippedWhite:P1}",
                14, y + tileH + 20, SKTextAlign.Left, font, paint);
            images.Add(photo with { Development = new(settings) });
            stats.Add(new(photo.Name, before.Median, after.Median, before.ClippedWhite, after.ClippedWhite, settings.Values!));
        }
        using var data = strip.Encode(SKEncodedImageFormat.Png, 100);
        ProjectStore.Atomic(Path.Combine(output, "auto-references.png"), data.SaveTo);
        ProjectStore.WriteJson(Path.Combine(output, "auto-references.json"), stats);
        var project = Project.New() with { Photos = images.ToImmutable() };
        var basePage = project.Pages[0];
        var grid = basePage with { Template = Grid.Build(basePage, new(GridMode.AutoGrid, 2, 2, 0, 0, 0, 0, Distribution.Center)).Template };
        project = Pagination.Distribute(project with { Pages = [grid] }, grid);
        new ProjectStore(Path.Combine(output, "media")).Save(project, Path.Combine(output, "references-liees.cadra"), false);
        return 0;
    }
}
