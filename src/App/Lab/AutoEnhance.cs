using System.Collections.Immutable;
using System.Numerics;
using Cadra.Core;

namespace Cadra.Lab;

public sealed record ImageAnalysis(int[] Luminance, int[] Red, int[] Green, int[] Blue, int Count, double P05, double P25,
    double Median, double P75, double P95, double P99, double ClippedBlack, double ClippedWhite, double Noise,
    double Saturation, double SkinFraction, double Temperature, double Tint, double WhiteConfidence);

public static class AutoEnhance
{
    public static ImageAnalysis Analyze(LinearImage image)
    {
        var luma = new int[256];
        var red = new int[256];
        var green = new int[256];
        var blue = new int[256];
        var count = 0;
        var blacks = 0;
        var whites = 0;
        var warm = 0;
        var neutral = new[] { new List<(float R, float B)>(), new List<(float R, float B)>() };
        double saturation = 0;
        var noise = new List<float>();
        var step = Math.Max(1, (int)Math.Sqrt((long)image.Width * image.Height / 180000.0));
        for (var y = 0; y < image.Height; y += step)
            for (var x = 0; x < image.Width; x += step)
            {
                var i = y * image.Width + x;
                var c = image.Pixels[i];
                if (c.W < .2f) continue;
                var rgb = Transfer.Rgb(c);
                var encoded = Vector3.Clamp(Transfer.Encode(rgb), Vector3.Zero, Vector3.One);
                var linearY = Transfer.Luma(rgb);
                var y8 = Transfer.Encode(linearY);
                var hi = Math.Max(encoded.X, Math.Max(encoded.Y, encoded.Z));
                var lo = Math.Min(encoded.X, Math.Min(encoded.Y, encoded.Z));
                var chroma = hi - lo;
                var sat = chroma / Math.Max(.001f, hi);
                count++;
                luma[Bin(y8)]++;
                red[Bin(encoded.X)]++;
                green[Bin(encoded.Y)]++;
                blue[Bin(encoded.Z)]++;
                saturation += sat;
                if (hi <= .012f) blacks++;
                if (lo >= .995f) whites++;
                if (encoded.X > encoded.Y && encoded.Y >= encoded.Z && sat is > .16f and < .67f &&
                    encoded.Y - encoded.Z > (encoded.X - encoded.Y) * .17f && y8 is > .26f and < .88f) warm++;
                if (y8 is > .24f and < .9f && sat < .17f && rgb.X > .012f && rgb.Y > .012f && rgb.Z > .012f)
                    neutral[y8 < .56f ? 0 : 1].Add((MathF.Log2(rgb.X / rgb.Y), MathF.Log2(rgb.Z / rgb.Y)));
                if (x > 0 && x + 1 < image.Width && y > 0 && y + 1 < image.Height && y8 < .6f)
                {
                    var l = Transfer.Luma(Transfer.Rgb(image.Pixels[i - 1]));
                    var r = Transfer.Luma(Transfer.Rgb(image.Pixels[i + 1]));
                    var t = Transfer.Luma(Transfer.Rgb(image.Pixels[i - image.Width]));
                    var b = Transfer.Luma(Transfer.Rgb(image.Pixels[i + image.Width]));
                    if (MathF.Abs(l - r) + MathF.Abs(t - b) < .048f)
                        noise.Add(MathF.Abs(linearY - (l + r + t + b) / 4));
                }
            }
        if (count == 0) count = 1;
        var (temperature, tint, confidence) = White(neutral, count);
        return new(luma, red, green, blue, count, Quantile(luma, .05), Quantile(luma, .25), Quantile(luma, .5),
            Quantile(luma, .75), Quantile(luma, .95), Quantile(luma, .99), (double)blacks / count,
            (double)whites / count, Median(noise), saturation / count, (double)warm / count, temperature, tint, confidence);
    }

    public static ImmutableDictionary<Parameter, double> Propose(ImageAnalysis a, AutoMode mode, bool balanceWhite)
    {
        var lowKey = a.P75 < .38 && a.Median < .24;
        var highKey = a.P25 > .63;
        var strength = mode switch { AutoMode.Balanced => 1.14, AutoMode.Vivid => 1.05, AutoMode.Soft => .7, AutoMode.Print => .9, _ => .88 };
        var gain = Math.Clamp(Math.Log2(Transfer.Decode(.51f) / Math.Max(.018, Transfer.Decode((float)a.Median))) * .30, -.50, .50);
        if (lowKey) gain = Math.Clamp(gain, -.08, .13);
        if (highKey) gain = Math.Max(gain, -.17);
        if (gain > 0 && a.P99 > .67)
        {
            var headroom = Math.Log2(Transfer.Decode(.979f) / Math.Max(.001, Transfer.Decode((float)a.P99)));
            gain = Math.Min(gain, Math.Max(0, headroom) * .82 / strength);
        }
        if (a.ClippedWhite > .002) gain = Math.Min(gain, .035);
        var forecast = Transfer.Encode(Transfer.Decode((float)a.P99) * MathF.Pow(2, (float)(gain * strength)));
        var noisy = Math.Clamp(a.Noise / .022, 0, 1);
        var skin = Math.Clamp(a.SkinFraction * 3.3, 0, 1);
        var range = a.P95 - a.P05;
        var contrast = Math.Clamp((.69 - range) * 34, -8, 11);
        if (mode == AutoMode.Soft) contrast = Math.Min(0, contrast) - 7;
        var shadows = Math.Clamp((.26 - a.P25) * 69, -5, lowKey ? 6 : 15) * (1 - .65 * noisy);
        var high = a.P95 > .86 ? Math.Clamp((a.P95 - .84) * 85, 0, 13) : 0;
        var darkEnough = a.P05 < .035 || lowKey;
        var result = ImmutableDictionary.CreateBuilder<Parameter, double>();
        void Put(Parameter id, double value)
        {
            var spec = Parameters.ById[id];
            result[id] = Math.Round(Math.Clamp(value, spec.Min, spec.Max), 3);
        }
        Put(Parameter.Exposure, gain * strength);
        Put(Parameter.Contrast, contrast * strength);
        Put(Parameter.Shadows, shadows * strength + (mode == AutoMode.Print ? 3 : 0));
        Put(Parameter.Highlights, -high * strength);
        Put(Parameter.Recovery, Math.Clamp((forecast - .91) * 185, 0, 26));
        Put(Parameter.Blacks, mode == AutoMode.Print ? 3 : darkEnough ? 0 : -Math.Min(5, a.P05 * 17));
        Put(Parameter.LocalContrast, (mode is AutoMode.Balanced or AutoMode.Print ? 9 : 4) * (1 - .7 * noisy) * (1 - .55 * skin));
        Put(Parameter.Vibrance, (mode == AutoMode.Vivid ? 15 : mode == AutoMode.Soft ? 0 : 5) * (1 - .45 * skin) * (1 - a.Saturation));
        Put(Parameter.Sharpness, (mode == AutoMode.Print ? 23 : 16) * (1 - .8 * noisy) * (1 - .6 * skin));
        Put(Parameter.SharpMask, 42 + skin * 21);
        Put(Parameter.SharpThreshold, 8 + noisy * 24);
        Put(Parameter.LumaDenoise, Math.Clamp((a.Noise - .004) * 700, 0, 15));
        Put(Parameter.ChromaDenoise, Math.Clamp((a.Noise - .004) * 890, 0, 20));
        if (balanceWhite && !lowKey && a.WhiteConfidence > .54 && a.Saturation < .57)
        {
            Put(Parameter.Temperature, Math.Clamp(a.Temperature, -14, 14) * a.WhiteConfidence);
            Put(Parameter.Tint, Math.Clamp(a.Tint, -12, 12) * a.WhiteConfidence);
        }
        return result.ToImmutable();
    }

    private static (double, double, double) White(List<(float R, float B)>[] samples, int count)
    {
        if (samples.Any(l => l.Count < Math.Max(12, count * .028))) return (0, 0, 0);
        var dark = (Median(samples[0].Select(c => c.R).ToList()), Median(samples[0].Select(c => c.B).ToList()));
        var light = (Median(samples[1].Select(c => c.R).ToList()), Median(samples[1].Select(c => c.B).ToList()));
        var distance = Math.Abs(dark.Item1 - light.Item1) + Math.Abs(dark.Item2 - light.Item2);
        var r = (dark.Item1 + light.Item1) / 2;
        var b = (dark.Item2 + light.Item2) / 2;
        if (Math.Abs(r) + Math.Abs(b) < .024) return (0, 0, 0);
        var confidence = Math.Clamp((samples[0].Count + samples[1].Count) / (.24 * count), 0, 1) *
            Math.Clamp(1 - distance / .16, 0, 1);
        return ((b - r) / 1.3 * 100, -(r + b) / 1.8 * 100, confidence);
    }

    private static int Bin(float x) => (int)(Math.Clamp(x, 0, 1) * 255 + .5f);
    private static float Median(List<float> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }

    private static double Quantile(int[] bins, double rank)
    {
        var target = Math.Max(1, (int)Math.Ceiling(bins.Sum() * rank));
        for (var i = 0; i < bins.Length; i++) { target -= bins[i]; if (target <= 0) return i / 255d; }
        return 0;
    }
}
