using System.Numerics;
using Cadra.Core;
using Cadra.Preparation;
using SkiaSharp;
using P = Cadra.Core.Parameter;

namespace Cadra.Lab;

public static partial class DevelopEngine
{
    public static SKBitmap Render(Photo photo, int edge, ResolvedDevelopment? recipe = null, CancellationToken cancel = default)
    {
        recipe ??= Development.Identity;
        var (width, height) = PhotoDimensions(photo.Width, photo.Height, recipe);
        var fraction = Math.Max(width * (photo.Cutout?.Crop.W ?? 1), height * (photo.Cutout?.Crop.H ?? 1)) /
            Math.Max(photo.CutoutWidth, photo.CutoutHeight);
        var image = LinearCodec.Decode(photo, CutoutRenderer.DecodeEdge(photo, edge, fraction), cancel);
        return EncodePhoto(Apply(image, recipe, cancel), recipe, photo.Cutout, cancel);
    }

    public static SKBitmap EncodePhoto(LinearImage image, ResolvedDevelopment recipe, PhotoCutout? cutout, CancellationToken cancel = default)
    {
        var bitmap = Encode(image, recipe, cancel);
        if (cutout is null) return bitmap;
        using (bitmap)
            return CutoutRenderer.Apply(bitmap, cutout);
    }

    public static SKBitmap Encode(LinearImage image, ResolvedDevelopment recipe, CancellationToken cancel = default)
    {
        var bitmap = LinearCodec.Encode(image, cancel);
        if (recipe.Artwork.IsEmpty) return bitmap;
        try
        {
            using var source = recipe.Artwork.Any(m => m.Tool == ArtTool.Clone) ? SKImage.FromBitmap(bitmap) : null;
            using var canvas = new SKCanvas(bitmap);
            CreativeInk.Draw(canvas, bitmap.Width, bitmap.Height, recipe.Artwork, source, cancel);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    public static LinearImage Apply(LinearImage input, ResolvedDevelopment d, CancellationToken cancel = default)
    {
        if (!d.AdjustsPixels) return input;
        var original = Warp(input, d, cancel);
        var w = original.Width;
        var h = original.Height;
        var developed = new Vector4[original.Pixels.Length];
        var film = d[P.FilmAmount] / 100;
        var effects = d[P.EffectsAmount] / 100;
        var exposure = MathF.Pow(2, d[P.Exposure]);
        var postExposure = MathF.Pow(2, d[P.PostExposure]);
        var globalWhite = WhiteBalance(d[P.Temperature] + d[P.Warmth] * effects * .35f + d[P.FilmWarmth] * film * .45f,
            d[P.Tint] + d[P.FilmTint] * film * .45f);
        var shadow = WhiteBalance(d[P.ShadowWarmth] * .5f, d[P.ShadowTint] * .5f);
        var mid = WhiteBalance(d[P.MidWarmth] * .5f, d[P.MidTint] * .5f);
        var lights = WhiteBalance(d[P.LightWarmth] * .5f, d[P.LightTint] * .5f);
        var grading = shadow != Vector3.One || mid != Vector3.One || lights != Vector3.One;
        var mixR = new Vector3(d[P.RR], d[P.RG], d[P.RB]) / 100;
        var mixG = new Vector3(d[P.GR], d[P.GG], d[P.GB]) / 100;
        var mixB = new Vector3(d[P.BR], d[P.BG], d[P.BB]) / 100;
        var mixer = mixR != Vector3.UnitX || mixG != Vector3.UnitY || mixB != Vector3.UnitZ;
        var monochrome = Math.Clamp((d[P.Mono] + d[P.FilmMono] * film) / 100, 0, 1);
        var weights = new Vector3(d[P.MonoR], d[P.MonoG], d[P.MonoB]);
        var norm = weights.X + weights.Y + weights.Z;
        weights = norm > .01f ? weights / norm : new(.2126f, .7152f, .0722f);
        var contrast = d[P.Contrast] + .65f * d[P.FilmContrast] * film + .37f * d[P.Cinema] * effects + .24f * d[P.Dehaze] * effects;
        var shoulder = (d[P.Recovery] + d[P.RollOff] * effects + d[P.FilmShoulder] * film) / 100;
        var saturation = (d[P.Saturation] + d[P.FilmChroma] * film) / 100;
        var warmthFalloff = d[P.Cinema] * effects / 100;
        var tone = BuildCurve(d, CurveChannel.Luminance);
        var red = BuildCurve(d, CurveChannel.Red);
        var green = BuildCurve(d, CurveChannel.Green);
        var blue = BuildCurve(d, CurveChannel.Blue);
        var rgbCurves = red is not null || green is not null || blue is not null;
        var hsl = d[P.Hue] != 0 || d[P.HslSaturation] != 0 || d[P.HslLightness] != 0 ||
            Parameters.All.Any(p => p.Section == DevelopmentSection.Hsl && d[p.Id] != (float)p.Neutral);
        var lut = d.Lut is { Enabled: true, Strength: > 0 } && d.LutAsset is not null ? LutCache.Get(d.LutAsset) : null;
        var before = d.Lut?.Order == LutOrder.BeforeCorrection;
        var lutAmount = (float)(d.Lut?.Strength ?? 0);
        var applyPost = d[P.PostExposure] != 0 || d[P.PostContrast] != 0 || d[P.PostSaturation] != 0;

        Vector3 GradeLut(Vector3 linear)
        {
            if (lut is null) return linear;
            var encoded = Transfer.Encode(linear);
            return Transfer.Decode(Vector3.Lerp(encoded, lut.Apply(encoded), lutAmount));
        }

        LinearCodec.Rows(h, cancel, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                var source = original.Pixels[i];
                if (source.W <= 0) continue;
                var rgb = Transfer.Rgb(source);
                if (before) rgb = GradeLut(rgb);
                rgb *= globalWhite * exposure;
                var luma = Transfer.Luma(rgb);
                var encoded = Transfer.Encode(luma);
                if (grading)
                {
                    var s = 1 - Smooth(.12f, .55f, encoded);
                    var t = Smooth(.45f, .91f, encoded);
                    rgb *= shadow * s + lights * t + mid * Math.Max(0, 1 - s - t);
                }

                var l = Transfer.Encode(Transfer.Luma(rgb));
                var a = Math.Clamp(l, 0, 1);
                var shadows = (1 - Smooth(.09f, .58f, a)) * Smooth(0, .22f, a);
                var highlights = Smooth(.38f, .89f, a) * (1 - .5f * Smooth(.93f, 1, a));
                var middle = Math.Max(0, 1 - MathF.Abs(a * 2 - 1));
                l += d[P.Shadows] * shadows * .0032f + d[P.Highlights] * highlights * .0028f;
                l += (d[P.Blacks] + d[P.FilmBlack] * film) * (1 - Smooth(.02f, .31f, a)) * .00165f;
                l += d[P.Whites] * Smooth(.54f, 1, a) * .0019f + d[P.Brightness] * middle * .0031f;
                if (d[P.BlackPoint] != 0 || d[P.WhitePoint] != 100)
                    l = (l - d[P.BlackPoint] / 100) / ((d[P.WhitePoint] - d[P.BlackPoint]) / 100);
                if (contrast != 0) l = SContrast(l, contrast);
                if (d[P.Gamma] != 1 && l > 0) l = MathF.Pow(l, 1 / d[P.Gamma]);
                if (d[P.Compression] > 0) l = Mix(l, .5f + (l - .5f) * .76f, d[P.Compression] / 100);
                if (d[P.ToneMap] > 0 && l > 0)
                {
                    var m = d[P.ToneMap] / 100 * .44f;
                    l = l * (1 + m * .32f) / (1 + m * l);
                }
                if (shoulder > 0 && l > .68f)
                {
                    var top = l - .68f;
                    l = .68f + top / (1 + shoulder * top * 1.28f);
                }
                l = Curve(tone, l);
                rgb = ReplaceLuminance(rgb, Transfer.Decode(l));
                if (warmthFalloff > 0)
                    rgb *= WhiteBalance((a - .51f) * warmthFalloff * 18f, 0);
                var neutral = new Vector3(Transfer.Luma(rgb));
                var max = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z));
                var chroma = Math.Clamp((max - Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z))) / Math.Max(max, .02f), 0, 1);
                var sat = saturation + d[P.Vibrance] / 100 * (1 - chroma) * .62f +
                    d[P.HighlightSaturation] / 100 * Smooth(.47f, .9f, a) + d[P.MidSaturation] / 100 * middle;
                if (sat != 0) rgb = neutral + (rgb - neutral) * Math.Max(0, 1 + sat);
                if (hsl || d[P.Defringe] > 0) rgb = HueShift(rgb, d);
                if (mixer) rgb = new(Vector3.Dot(rgb, mixR), Vector3.Dot(rgb, mixG), Vector3.Dot(rgb, mixB));
                if (monochrome > 0) rgb = Vector3.Lerp(rgb, new(Vector3.Dot(rgb, weights)), monochrome);
                if (rgbCurves)
                {
                    var srgb = Transfer.Encode(rgb);
                    rgb = Transfer.Decode(new Vector3(Curve(red, srgb.X), Curve(green, srgb.Y), Curve(blue, srgb.Z)));
                }
                developed[i] = new(rgb, source.W);
            }
        });

        developed = Detail(developed, w, h, d, film, effects, cancel);
        var grain = (d[P.Grain] + d[P.FilmGrain] * film * (.35f + .65f * d[P.FilmDensity] / 100)) / 100;
        var grainSize = d[P.FilmGrain] > 0 && film > 0 ? d[P.FilmSize] : d[P.GrainSize];
        var vignette = (d[P.Vignette] * effects + d[P.FilmVignette] * film) / 100;
        var reference = 1500f / Math.Max(w, h) / grainSize;
        var creative = d.Creative is { } look ? new CreativeGrade(look) : null;

        LinearCodec.Rows(h, cancel, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                var current = developed[i];
                var rgb = Transfer.Rgb(current);
                if (!before) rgb = GradeLut(rgb);
                if (applyPost)
                {
                    rgb *= postExposure;
                    if (d[P.PostContrast] != 0)
                        rgb = ReplaceLuminance(rgb, Transfer.Decode(SContrast(Transfer.Encode(Transfer.Luma(rgb)), d[P.PostContrast])));
                    var neutral = new Vector3(Transfer.Luma(rgb));
                    rgb = neutral + (rgb - neutral) * (1 + d[P.PostSaturation] / 100);
                }
                var u = (x + .5f) / w;
                var v = (y + .5f) / h;
                if (vignette != 0)
                {
                    var dx = u * 2 - 1; var dy = v * 2 - 1;
                    rgb *= MathF.Pow(2, -vignette * Smooth(.20f, 1.43f, dx * dx + dy * dy) * 1.35f);
                }
                if (grain > 0)
                {
                    var l = Math.Clamp(Transfer.Encode(Transfer.Luma(rgb)), 0, 1);
                    var value = Grain(x * reference, y * reference) * grain * .11f *
                        (.25f + .75f * MathF.Sin(MathF.PI * l));
                    rgb = ReplaceLuminance(rgb, Transfer.Decode(l + value));
                }
                if (creative is not null) rgb = creative.Apply(rgb, u, v);
                if (d.Mask != MaskKind.None)
                {
                    var a = Mask(d, u, v, Transfer.Encode(Transfer.Luma(Transfer.Rgb(original.Pixels[i]))));
                    rgb = Vector3.Lerp(Transfer.Rgb(original.Pixels[i]), rgb, a);
                }
                developed[i] = new(FitGamut(rgb), current.W);
            }
        });
        return new(w, h, developed);
    }

    private static float Mask(ResolvedDevelopment d, float u, float v, float y)
    {
        var feather = Math.Max(.004f, d[P.MaskFeather] / 100);
        var x = u - d[P.MaskX] / 100;
        var z = v - d[P.MaskY] / 100;
        var size = d[P.MaskSize] / 100;
        return d.Mask switch
        {
            MaskKind.Radial => 1 - Smooth(size * (1 - feather), size, MathF.Sqrt(x * x + z * z) * 1.6f),
            MaskKind.Linear => Smooth(-size * feather / 2, size * feather / 2, z),
            MaskKind.Luminance => Smooth(d[P.MaskLow] / 100 - feather * .24f, d[P.MaskLow] / 100 + .003f, y) *
                (1 - Smooth(d[P.MaskHigh] / 100, d[P.MaskHigh] / 100 + feather * .24f, y)),
            _ => 1
        };
    }

    private static Vector3 FitGamut(Vector3 c)
    {
        if (c.X is >= 0 and <= 1 && c.Y is >= 0 and <= 1 && c.Z is >= 0 and <= 1) return c;
        var luma = Math.Clamp(Transfer.Luma(c), 0, 1);
        var neutral = new Vector3(luma);
        var delta = c - neutral;
        static float Scale(float x, float l) => x > 0 ? (1 - l) / x : x < 0 ? -l / x : 1;
        var s = Math.Min(1, Math.Min(Scale(delta.X, luma), Math.Min(Scale(delta.Y, luma), Scale(delta.Z, luma))));
        return Vector3.Clamp(neutral + delta * s, Vector3.Zero, Vector3.One);
    }

    private static Vector3 WhiteBalance(float temp, float tint)
    {
        if (temp == 0 && tint == 0) return Vector3.One;
        var t = temp * .0065f;
        var m = tint * .006f;
        var gains = new Vector3(MathF.Pow(2, t + .5f * m), MathF.Pow(2, -m), MathF.Pow(2, -t + .5f * m));
        return gains / Transfer.Luma(gains);
    }

    private static Vector3 ReplaceLuminance(Vector3 c, float value)
    {
        var old = Transfer.Luma(c);
        if (value == old) return c;
        return old > .00002f && value >= 0 ? c * Math.Min(15, value / old) + new Vector3(Math.Max(0, value - old * 15))
            : c + new Vector3(value - old);
    }

    private static float SContrast(float x, float contrast)
    {
        var t = Math.Clamp(x, 0, 1);
        return x + contrast / 100 * (t - .5f) * 4 * t * (1 - t) * .70f;
    }

    private static float[]? BuildCurve(ResolvedDevelopment d, CurveChannel channel)
    {
        if (!d.Curves.TryGetValue(channel, out var points) || points.Length < 2) return null;
        var table = new float[4097];
        var part = 0;
        for (var i = 0; i < table.Length; i++)
        {
            var x = i / 4096d;
            while (part + 1 < points.Length - 1 && x > points[part + 1].X) part++;
            var a = points[part];
            var b = points[part + 1];
            table[i] = (float)(a.Y + (b.Y - a.Y) * Math.Clamp((x - a.X) / (b.X - a.X), 0, 1));
        }
        return table;
    }

    private static float Curve(float[]? curve, float x)
    {
        if (curve is null) return x;
        var z = Math.Clamp(x, 0, 1) * 4096;
        var i = (int)z;
        return i == 4096 ? curve[i] + x - 1 : Mix(curve[i], curve[i + 1], z - i) + Math.Min(0, x);
    }

    private static readonly float[] HueCenters = [0, .082f, .167f, .333f, .5f, .65f, .756f, .89f];

    private static Vector3 HueShift(Vector3 color, ResolvedDevelopment d)
    {
        var encoded = Transfer.Encode(color);
        var c = Vector3.Clamp(encoded, Vector3.Zero, Vector3.One);
        var max = Math.Max(c.X, Math.Max(c.Y, c.Z));
        var min = Math.Min(c.X, Math.Min(c.Y, c.Z));
        var range = max - min;
        if (range < .0001f && d[P.HslLightness] == 0) return color;
        var l = (max + min) / 2;
        var h = range < .0001f ? 0 : max == c.X ? (c.Y - c.Z) / range :
            max == c.Y ? 2 + (c.Z - c.X) / range : 4 + (c.X - c.Y) / range;
        h = (h / 6 + 1) % 1;
        var s = range / Math.Max(.0001f, 1 - MathF.Abs(l * 2 - 1));
        var upper = 1;
        while (upper < HueCenters.Length && HueCenters[upper] <= h) upper++;
        if (upper == HueCenters.Length) upper = 0;
        var lower = (upper + HueCenters.Length - 1) % HueCenters.Length;
        var t = (h - HueCenters[lower]) / ((upper == 0 ? 1 : HueCenters[upper]) - HueCenters[lower]);
        var lo = (int)P.RedHue + lower * 3;
        var hi = (int)P.RedHue + upper * 3;
        h += (d[P.Hue] + Mix(d[(P)lo], d[(P)hi], t)) / 360;
        h -= MathF.Floor(h);
        s *= 1 + (d[P.HslSaturation] + Mix(d[(P)(lo + 1)], d[(P)(hi + 1)], t)) / 100;
        var purple = Math.Max(0, 1 - Math.Abs(h - .805f) * 8);
        s *= 1 - .7f * purple * Smooth(.20f, .80f, s) * d[P.Defringe] / 100;
        l += (d[P.HslLightness] + Mix(d[(P)(lo + 2)], d[(P)(hi + 2)], t)) / 100 * Math.Min(l, 1 - l);
        l = Math.Clamp(l, 0, 1); s = Math.Clamp(s, 0, 1);
        var chroma = (1 - Math.Abs(2 * l - 1)) * s;
        var tick = h * 6;
        var secondary = chroma * (1 - MathF.Abs(tick % 2 - 1));
        var rgb = (int)tick switch
        {
            0 => new Vector3(chroma, secondary, 0), 1 => new(secondary, chroma, 0), 2 => new(0, chroma, secondary),
            3 => new(0, secondary, chroma), 4 => new(secondary, 0, chroma), _ => new(chroma, 0, secondary)
        };
        return Transfer.Decode(rgb + new Vector3(l - chroma / 2) + encoded - c);
    }

    private static float Smooth(float a, float b, float x)
    {
        var t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Mix(float a, float b, float t) => a + (b - a) * t;
}
