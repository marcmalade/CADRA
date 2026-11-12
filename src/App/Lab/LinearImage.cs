using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Lab;

public sealed class LinearImage(int width, int height, Vector4[] pixels)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public Vector4[] Pixels { get; } = pixels;
}

public static class Transfer
{
    private const int Steps = 16384;
    private static readonly float[] DecodeTable = Table(x => x <= .04045f ? x / 12.92f : MathF.Pow((x + .055f) / 1.055f, 2.4f));
    private static readonly float[] EncodeTable = Table(x => x <= .0031308f ? x * 12.92f : 1.055f * MathF.Pow(x, 1 / 2.4f) - .055f);

    private static float[] Table(Func<float, float> f) => Enumerable.Range(0, Steps + 1).Select(i => f((float)i / Steps)).ToArray();

    public static float Decode(float x) => x is >= 0 and <= 1 ? Lookup(DecodeTable, x) :
        MathF.CopySign(MathF.Abs(x) <= .04045f ? MathF.Abs(x) / 12.92f : MathF.Pow((MathF.Abs(x) + .055f) / 1.055f, 2.4f), x);
    public static float Encode(float x) => x is >= 0 and <= 1 ? Lookup(EncodeTable, x) :
        MathF.CopySign(MathF.Abs(x) <= .0031308f ? MathF.Abs(x) * 12.92f : 1.055f * MathF.Pow(MathF.Abs(x), 1 / 2.4f) - .055f, x);
    public static Vector3 Decode(Vector3 c) => new(Decode(c.X), Decode(c.Y), Decode(c.Z));
    public static Vector3 Encode(Vector3 c) => new(Encode(c.X), Encode(c.Y), Encode(c.Z));
    public static float Luma(Vector3 c) => Vector3.Dot(c, new(.2126f, .7152f, .0722f));
    public static Vector3 Rgb(Vector4 c) => new(c.X, c.Y, c.Z);

    private static float Lookup(float[] table, float x)
    {
        var p = x * Steps;
        var i = (int)p;
        return i == Steps ? table[Steps] : table[i] + (table[i + 1] - table[i]) * (p - i);
    }
}

public static class LinearCodec
{
    private const long PixelLimit = 44_000_000;
    private static readonly ParallelOptions Workers = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 8) };

    public static LinearImage Decode(Photo photo, int edge, CancellationToken cancel = default)
    {
        edge = Math.Max(1, edge);
        var extension = Path.GetExtension(photo.Path).ToLowerInvariant();
        if (extension is ".jpg" or ".jpeg" or ".png" or ".webp")
        {
            using var decoder = SKCodec.Create(photo.Path);
            if (decoder is not null)
            {
                using var linear = SKColorSpace.CreateSrgbLinear();
                var width = decoder.Info.Width;
                var height = decoder.Info.Height;
                var largest = Math.Max(width, height);
                var target = Math.Min(1, (float)edge / largest);
                var decodedSize = decoder.GetScaledDimensions(target);
                for (var f = target + .125f; Math.Max(decodedSize.Width, decodedSize.Height) < edge && f <= 1.125f; f += .125f)
                    decodedSize = decoder.GetScaledDimensions(Math.Min(1, f));
                if ((long)decodedSize.Width * decodedSize.Height > PixelLimit) return ReadWic(photo, edge, cancel);
                using var direct = new SKBitmap(new SKImageInfo(decodedSize.Width, decodedSize.Height,
                    SKColorType.RgbaF16, SKAlphaType.Premul, linear));
                if (decoder.GetPixels(direct.Info, direct.GetPixels()) == SKCodecResult.Success)
                    return ReadHalf(direct, photo.Orientation, edge, linear, cancel);

                if (extension == ".webp")
                {
                    using var srgb = SKColorSpace.CreateSrgb();
                    using var encoded = new SKBitmap(new SKImageInfo(decodedSize.Width, decodedSize.Height,
                        SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
                    if (decoder.GetPixels(encoded.Info, encoded.GetPixels()) != SKCodecResult.Success)
                        throw new InvalidDataException("Décodage WebP impossible.");
                    using (var canvas = new SKCanvas(direct)) canvas.DrawBitmap(encoded, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
                    return ReadHalf(direct, photo.Orientation, edge, linear, cancel);
                }
            }
        }
        return ReadWic(photo, edge, cancel);
    }

    private static unsafe LinearImage ReadHalf(SKBitmap raw, int orientation, int edge, SKColorSpace linear, CancellationToken cancel)
    {
        var factor = Math.Min(1, (double)edge / Math.Max(raw.Width, raw.Height));
        SKBitmap? scaled = null;
        try
        {
            if (factor < .999)
            {
                var w = Math.Max(1, (int)Math.Round(raw.Width * factor));
                var h = Math.Max(1, (int)Math.Round(raw.Height * factor));
                scaled = new SKBitmap(new SKImageInfo(w, h, SKColorType.RgbaF16, SKAlphaType.Premul, linear));
                using var canvas = new SKCanvas(scaled);
                using var src = SKImage.FromBitmap(raw);
                canvas.DrawImage(src, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
            }
            var bitmap = scaled ?? raw;
            var ptr = bitmap.GetPixels();
            var stride = bitmap.RowBytes / 2;
            return Orient(bitmap.Width, bitmap.Height, orientation, (x, y) =>
            {
                var pixels = (Half*)ptr + y * stride + x * 4;
                var a = (float)pixels[3];
                return a <= 0 ? Vector4.Zero : Safe((float)pixels[0] / a, (float)pixels[1] / a, (float)pixels[2] / a, a);
            }, cancel);
        }
        finally { scaled?.Dispose(); }
    }

    private static LinearImage ReadWic(Photo photo, int edge, CancellationToken cancel)
    {
        using var stream = File.OpenRead(photo.Path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnDemand);
        var frame = decoder.Frames[0];
        BitmapSource pixels = frame;
        var w = pixels.PixelWidth;
        var h = pixels.PixelHeight;
        var factor = Math.Min(1, (double)edge / Math.Max(w, h));
        if (factor < .999)
        {
            pixels = new TransformedBitmap(pixels, new ScaleTransform(factor, factor));
            w = pixels.PixelWidth;
            h = pixels.PixelHeight;
        }
        if ((long)w * h > PixelLimit) throw new InvalidDataException("Image trop grande pour le développement local.");

        var profile = frame.ColorContexts?.FirstOrDefault();
        var floatSource = frame.Format == PixelFormats.Rgba128Float || frame.Format == PixelFormats.Prgba128Float ||
            frame.Format == PixelFormats.Rgb128Float || frame.Format == PixelFormats.Gray32Float;
        if (floatSource && profile is null)
        {
            var buffer = new float[checked(w * h * 4)];
            new FormatConvertedBitmap(pixels, PixelFormats.Rgba128Float, null, 0).CopyPixels(buffer, checked(w * 16), 0);
            return Orient(w, h, photo.Orientation, (x, y) =>
            {
                var i = (y * w + x) * 4;
                return Safe(buffer[i], buffer[i + 1], buffer[i + 2], buffer[i + 3]);
            }, cancel);
        }

        if (profile is not null)
            pixels = new ColorConvertedBitmap(pixels, profile, new ColorContext(PixelFormats.Bgra32), PixelFormats.Rgba64);
        else if (pixels.Format != PixelFormats.Rgba64)
            pixels = new FormatConvertedBitmap(pixels, PixelFormats.Rgba64, null, 0);
        var raw = new ushort[checked(w * h * 4)];
        pixels.CopyPixels(raw, checked(w * 8), 0);
        const float range = ushort.MaxValue;
        return Orient(w, h, photo.Orientation, (x, y) =>
        {
            var i = (y * w + x) * 4;
            return new(Transfer.Decode(raw[i] / range), Transfer.Decode(raw[i + 1] / range),
                Transfer.Decode(raw[i + 2] / range), raw[i + 3] / range);
        }, cancel);
    }

    private static Vector4 Safe(float r, float g, float b, float a)
    {
        static float Channel(float x) => float.IsFinite(x) ? Math.Clamp(x, -64, 64) : 0;
        return new(Channel(r), Channel(g), Channel(b), Math.Clamp(Channel(a), 0, 1));
    }

    private static LinearImage Orient(int w, int h, int orientation, Func<int, int, Vector4> read, CancellationToken cancel)
    {
        var swap = orientation >= 5;
        var width = swap ? h : w;
        var height = swap ? w : h;
        var result = new Vector4[checked(width * height)];
        Rows(height, cancel, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var (sx, sy) = orientation switch
                {
                    2 => (w - 1 - x, y), 3 => (w - 1 - x, h - 1 - y), 4 => (x, h - 1 - y),
                    5 => (y, x), 6 => (y, h - 1 - x), 7 => (w - 1 - y, h - 1 - x), 8 => (w - 1 - y, x),
                    _ => (x, y)
                };
                result[y * width + x] = read(sx, sy);
            }
        });
        return new(width, height, result);
    }

    internal static void Rows(int height, CancellationToken cancel, Action<int> work)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = Workers.MaxDegreeOfParallelism, CancellationToken = cancel };
        Parallel.For(0, height, options, work);
    }

    public static unsafe SKBitmap Encode(LinearImage image, CancellationToken cancel = default)
    {
        using var profile = SKColorSpace.CreateSrgb();
        var result = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Premul, profile));
        try
        {
            var ptr = result.GetPixels();
            var stride = result.RowBytes;
            Rows(image.Height, cancel, y =>
            {
                var row = (byte*)ptr + stride * y;
                for (var x = 0; x < image.Width; x++)
                {
                    var value = image.Pixels[y * image.Width + x];
                    var a = Math.Clamp(value.W, 0, 1);
                    row[x * 4] = Byte(Transfer.Encode(value.Z) * a);
                    row[x * 4 + 1] = Byte(Transfer.Encode(value.Y) * a);
                    row[x * 4 + 2] = Byte(Transfer.Encode(value.X) * a);
                    row[x * 4 + 3] = Byte(a);
                }
            });
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private static byte Byte(float x) => (byte)MathF.Round(Math.Clamp(float.IsFinite(x) ? x : 0, 0, 1) * 255);
}
