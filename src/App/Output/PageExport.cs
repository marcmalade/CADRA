using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Lab;
using SkiaSharp;

namespace Cadra.Output;

public enum SheetFormat { Pdf, Png, Jpeg, Tiff }

public sealed record SheetExport(SheetFormat Format, int Dpi = 300, int Quality = 94,
    bool Marks = true, string? Background = null, string? Icc = null);

public static class PageExport
{
    public static int[] Range(string input, int count)
    {
        var pages = new SortedSet<int>();
        foreach (var field in input.Split(',', StringSplitOptions.TrimEntries))
        {
            var ends = field.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length > 2) throw new FormatException("Indiquez les pages sous la forme 1,3-5.");
            var first = Number(ends[0]);
            var last = ends.Length == 1 ? first : Number(ends[1]);
            if (last < first) throw new FormatException("Une plage de pages doit être croissante.");
            for (var i = first; i <= last; i++) pages.Add(i - 1);
        }
        return [.. pages];

        int Number(string value) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= count
                ? n : throw new FormatException($"Indiquez des pages entre 1 et {count}, par exemple 1,3-5.");
    }

    public static string Extension(SheetFormat format) => format switch
    {
        SheetFormat.Pdf => "pdf",
        SheetFormat.Png => "png",
        SheetFormat.Jpeg => "jpg",
        SheetFormat.Tiff => "tif",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static void Save(Project project, int[] pages, SheetExport options, string target,
        CancellationToken cancel = default, IProgress<int>? progress = null)
    {
        if (pages.Length == 0 || pages.Any(i => i < 0 || i >= project.Pages.Length))
            throw new ArgumentException("Aucune page valide à exporter.", nameof(pages));
        if (options.Dpi is < 72 or > 1200 || options.Quality is < 1 or > 100)
            throw new ArgumentException("Résolution ou qualité hors limites.", nameof(options));
        if (options.Icc is { } icc && (options.Format == SheetFormat.Pdf || Profiles.ColorModel(icc) != "RGB "))
            throw new NotSupportedException("Choisissez un profil ICC RVB pour un export image.");
        var photos = project.Photos.ToDictionary(p => p.Id);
        Page Prepare(int i)
        {
            var page = project.Pages[i];
            return page with { Background = options.Background ?? page.Background, Cuts = options.Marks ? page.Cuts : Cuts.None };
        }

        if (options.Format == SheetFormat.Pdf)
        {
            ProjectStore.Atomic(target, stream =>
            {
                var metadata = new SKDocumentPdfMetadata(options.Dpi, options.Quality) { Creator = "CADRA", Title = Path.GetFileNameWithoutExtension(target) };
                using var pdf = SKDocument.CreatePdf(stream, metadata) ?? throw new IOException("Création du PDF impossible.");
                const float pointsPerMm = 72 / 25.4f;
                try
                {
                    for (var n = 0; n < pages.Length; n++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var page = Prepare(pages[n]);
                        var canvas = pdf.BeginPage((float)page.Paper.Width * pointsPerMm, (float)page.Paper.Height * pointsPerMm);
                        canvas.Scale(pointsPerMm);
                        PageRenderer.DrawOutput(canvas, page, photos, options.Dpi / 25.4, project, cancel, pdf: true);
                        pdf.EndPage();
                        progress?.Report(n + 1);
                    }
                    cancel.ThrowIfCancellationRequested();
                    pdf.Close();
                }
                catch { pdf.Abort(); throw; }
            });
            return;
        }

        void ImageFile(int index, string path)
        {
            cancel.ThrowIfCancellationRequested();
            using var bitmap = PageRenderer.Raster(Prepare(index), photos, options.Dpi, project, cancel);
            ProjectStore.Atomic(path, stream =>
            {
                Encode(bitmap, options, stream);
                cancel.ThrowIfCancellationRequested();
            });
        }

        if (pages.Length == 1)
        {
            ImageFile(pages[0], target);
            progress?.Report(1);
            return;
        }

        target = Path.GetFullPath(target);
        if (File.Exists(target) || Directory.Exists(target))
            throw new IOException("Un dossier ou fichier porte déjà ce nom.");
        var staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            var digits = Math.Max(2, project.Pages.Length.ToString(CultureInfo.InvariantCulture).Length);
            for (var n = 0; n < pages.Length; n++)
            {
                var number = (pages[n] + 1).ToString("D" + digits, CultureInfo.InvariantCulture);
                ImageFile(pages[n], Path.Combine(staging, $"{Path.GetFileName(target)}-{number}.{Extension(options.Format)}"));
                progress?.Report(n + 1);
            }
            cancel.ThrowIfCancellationRequested();
            Directory.Move(staging, target);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                foreach (var file in Directory.EnumerateFiles(staging)) File.Delete(file);
                Directory.Delete(staging);
            }
        }
    }

    private static void Encode(SKBitmap bitmap, SheetExport options, Stream stream)
    {
        BitmapSource pixels = Imaging.Wpf(bitmap, options.Dpi);
        var context = new ColorContext(PixelFormats.Bgra32);
        if (options.Icc is { } profile)
        {
            var device = new ColorContext(new Uri(Path.GetFullPath(profile)));
            pixels = new ColorConvertedBitmap(pixels, context, device, PixelFormats.Bgra32);
            context = device;
        }
        if (options.Format == SheetFormat.Jpeg && pixels.Format != PixelFormats.Bgr24)
            pixels = new FormatConvertedBitmap(pixels, PixelFormats.Bgr24, null, 0);

        BitmapEncoder encoder = options.Format switch
        {
            SheetFormat.Png => new PngBitmapEncoder(),
            SheetFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = options.Quality },
            SheetFormat.Tiff => new TiffBitmapEncoder { Compression = TiffCompressOption.Zip },
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };
        encoder.Frames.Add(BitmapFrame.Create(pixels, null, null, new ReadOnlyCollection<ColorContext>([context])));
        encoder.Save(stream);
    }
}
