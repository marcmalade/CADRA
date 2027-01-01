using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using Cadra.Core;
using MetadataExtractor;
using SkiaSharp;

namespace Cadra;

public static class Imaging
{
    public static readonly string[] Extensions =
        [".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp", ".webp", ".heic", ".heif", ".dng", ".cr2", ".cr3", ".nef", ".arw", ".raf", ".rw2"];

    public static Photo Inspect(string file)
    {
        file = Path.GetFullPath(file);
        IReadOnlyList<MetadataExtractor.Directory> meta = [];
        try { meta = ImageMetadataReader.ReadMetadata(file); }
        catch (Exception e) when (e is ImageProcessingException or IOException or NotSupportedException) { }

        var directories = meta.Where(d => d.Name.StartsWith("Exif", StringComparison.Ordinal)).ToArray();
        string? Tag(params string[] names) => directories.SelectMany(d => d.Tags)
            .FirstOrDefault(t => names.Contains(t.Name))?.Description?.Trim();
        var orientation = directories.SelectMany(d => d.Tags.Select(t => (d, t)))
            .Where(p => p.t.Name == "Orientation")
            .Select(p => p.d.TryGetInt32(p.t.Type, out var value) ? value : 0)
            .FirstOrDefault();
        int width, height;
        double dx = 0, dy = 0;
        string? profile = meta.FirstOrDefault(d => d.Name.Contains("ICC", StringComparison.OrdinalIgnoreCase))?.Tags
            .FirstOrDefault(t => t.Name.Contains("Description", StringComparison.OrdinalIgnoreCase))?.Description;
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext is ".webp")
        {
            using var codec = SKCodec.Create(file) ?? throw new InvalidDataException("WebP illisible.");
            width = codec.Info.Width;
            height = codec.Info.Height;
            if (orientation == 0) orientation = (int)codec.EncodedOrigin;
        }
        else
        {
            using var stream = File.OpenRead(file);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand).Frames[0];
            width = frame.PixelWidth;
            height = frame.PixelHeight;
            dx = frame.DpiX;
            dy = frame.DpiY;
            if (frame.ColorContexts?.Count > 0) profile ??= "ICC incorporé";
            if (orientation == 0 && frame.Metadata is BitmapMetadata metadata)
            {
                foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                    if (metadata.GetQuery(query) is ushort value) { orientation = value; break; }
            }
        }
        orientation = Math.Clamp(orientation, 1, 8);
        if (orientation >= 5) { (width, height) = (height, width); (dx, dy) = (dy, dx); }
        var photo = new Photo(Guid.NewGuid(), Path.GetFileNameWithoutExtension(file), file, width, height, dx, dy, orientation,
            Tag("Date/Time Original", "Date/Time"), Tag("Model", "Make"), Tag("Lens Model", "Lens"), profile);
        using var preview = Load(photo, 128);
        return photo;
    }

    public static SKBitmap Load(Photo photo, int edge)
    {
        SKBitmap raw;
        if (Path.GetExtension(photo.Path).Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            using var codec = SKCodec.Create(photo.Path) ?? throw new InvalidDataException("WebP illisible.");
            using var color = SKColorSpace.CreateSrgb();
            var factor = Math.Min(1f, (float)edge / Math.Max(codec.Info.Width, codec.Info.Height));
            var size = codec.GetScaledDimensions(factor);
            if (size.Width * (long)size.Height > 85_000_000)
                throw new InvalidDataException("Image trop grande pour le décodeur.");
            raw = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul, color));
            var result = codec.GetPixels(raw.Info, raw.GetPixels());
            if (result != SKCodecResult.Success)
            {
                raw.Dispose();
                throw new InvalidDataException("Décodage WebP impossible.");
            }
        }
        else
        {
            using var stream = File.OpenRead(photo.Path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            var landscape = photo.Width >= photo.Height;
            var turn = photo.Orientation >= 5;
            if (Math.Max(photo.Width, photo.Height) > edge)
            {
                if (landscape != turn) image.DecodePixelWidth = edge;
                else image.DecodePixelHeight = edge;
            }
            image.EndInit();
            var bitmap = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
            raw = new SKBitmap(bitmap.PixelWidth, bitmap.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            bitmap.CopyPixels(Int32Rect.Empty, raw.GetPixels(), checked(raw.RowBytes * raw.Height), raw.RowBytes);
        }
        if (photo.Orientation == 1) return raw;
        using (raw)
        {
            var swapped = photo.Orientation >= 5;
            var corrected = new SKBitmap(swapped ? raw.Height : raw.Width, swapped ? raw.Width : raw.Height,
                SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(corrected);
            float w = raw.Width, h = raw.Height;
            canvas.SetMatrix(photo.Orientation switch
            {
                2 => new(-1, 0, w, 0, 1, 0, 0, 0, 1),
                3 => new(-1, 0, w, 0, -1, h, 0, 0, 1),
                4 => new(1, 0, 0, 0, -1, h, 0, 0, 1),
                5 => new(0, 1, 0, 1, 0, 0, 0, 0, 1),
                6 => new(0, -1, h, 1, 0, 0, 0, 0, 1),
                7 => new(0, -1, h, -1, 0, w, 0, 0, 1),
                8 => new(0, 1, 0, -1, 0, w, 0, 0, 1),
                _ => SKMatrix.Identity
            });
            canvas.DrawBitmap(raw, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
            return corrected;
        }
    }

    public static BitmapSource Wpf(SKBitmap bitmap, double dpi = 96)
    {
        var source = BitmapSource.Create(bitmap.Width, bitmap.Height, dpi, dpi, PixelFormats.Pbgra32, null,
            bitmap.GetPixels(), checked(bitmap.RowBytes * bitmap.Height), bitmap.RowBytes);
        source.Freeze();
        return source;
    }

    public static BitmapSource Thumbnail(Photo photo, ResolvedDevelopment? recipe = null)
    {
        using var bitmap = photo.Cutout is not null || recipe is { Neutral: false }
            ? Lab.DevelopEngine.Render(photo, 180, recipe) : Load(photo, 160);
        if (photo.Turns == 0) return Wpf(bitmap);
        var result = new TransformedBitmap(Wpf(bitmap), new RotateTransform(photo.Turns * 90));
        result.Freeze();
        return result;
    }

    public static Frame ReadMask(string file, Frame prior)
    {
        using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 150_000 });
        var root = XDocument.Load(reader).Root;
        var paths = root?.Elements().ToArray();
        if (root?.Name.LocalName != "svg" || paths is not { Length: 1 } || paths[0].Name.LocalName != "path" ||
            paths[0].Attribute("transform") is not null || root.Attribute("transform") is not null)
            throw new InvalidDataException("Le SVG doit contenir un seul tracé sans transformation.");
        var text = (string?)paths[0].Attribute("d") ?? "";
        var view = ((string?)root.Attribute("viewBox") ?? "").Split([' ', ',', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        using var parsed = SKPath.ParseSvgPathData(text);
        if (parsed is null || parsed.IsEmpty || text.Length > 100000)
            throw new InvalidDataException("Tracé SVG vide ou invalide.");
        var b = parsed.Bounds;
        var box = view.Length == 4 ? new Box(view[0], view[1], view[2], view[3]) : new Box(b.Left, b.Top, b.Width, b.Height);
        if (!box.Valid) throw new InvalidDataException("ViewBox SVG invalide.");
        return prior with { Shape = Shape.Svg, SvgPath = text, SvgViewBox = box };
    }
}
