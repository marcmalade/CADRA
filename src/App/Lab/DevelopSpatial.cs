using System.Numerics;
using Cadra.Core;
using P = Cadra.Core.Parameter;

namespace Cadra.Lab;

public static partial class DevelopEngine
{
    public static (double W, double H) PhotoDimensions(double width, double height, ResolvedDevelopment? d) =>
        d is null ? (width, height) : (width * (1 - (d[P.CropLeft] + d[P.CropRight]) / 100),
            height * (1 - (d[P.CropTop] + d[P.CropBottom]) / 100));

    private static LinearImage Warp(LinearImage input, ResolvedDevelopment d, CancellationToken cancel)
    {
        var left = d[P.CropLeft] / 100;
        var top = d[P.CropTop] / 100;
        var (width, height) = PhotoDimensions(input.Width, input.Height, d);
        var w = Math.Max(1, (int)Math.Round(width));
        var h = Math.Max(1, (int)Math.Round(height));
        var angle = -d[P.Rotation] * MathF.PI / 180;
        var xPerspective = d[P.Horizontal] / 100 * .40f;
        var yPerspective = d[P.Vertical] / 100 * .40f;
        var barrel = d[P.Distortion] / 100 * .39f;
        var chromatic = d[P.Chromatic] / 100 * .026f;
        var scale = 100 / d[P.Scale];
        if (left == 0 && top == 0 && w == input.Width && h == input.Height &&
            angle == 0 && xPerspective == 0 && yPerspective == 0 && barrel == 0 && chromatic == 0 && scale == 1) return input;
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        var output = new Vector4[checked(w * h)];
        var cx = input.Width / 2f;
        var cy = input.Height / 2f;
        var radius = Math.Max(cx, cy);
        LinearCodec.Rows(h, cancel, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var dx = (x + .5f + left * input.Width - cx) / radius;
                var dy = (y + .5f + top * input.Height - cy) / radius;
                var k = scale / (1 + xPerspective * dx + yPerspective * dy);
                var u = (dx * cos - dy * sin) * k;
                var v = (dx * sin + dy * cos) * k;
                var r2 = u * u + v * v;
                var radial = 1 + barrel * r2;
                var sx = u * radial * radius;
                var sy = v * radial * radius;
                var sample = Sample(input, cx + sx - .5f, cy + sy - .5f);
                if (chromatic != 0 && sample.W > 0)
                {
                    var a = Sample(input, cx + sx * (1 + chromatic * r2) - .5f, cy + sy * (1 + chromatic * r2) - .5f);
                    var b = Sample(input, cx + sx * (1 - chromatic * r2) - .5f, cy + sy * (1 - chromatic * r2) - .5f);
                    if (a.W > .01f) sample.X = a.X;
                    if (b.W > .01f) sample.Z = b.Z;
                }
                output[y * w + x] = sample;
            }
        });
        return new(w, h, output);
    }

    private static Vector4 Sample(LinearImage input, float x, float y)
    {
        if (x < -.5f || x >= input.Width - .5f || y < -.5f || y >= input.Height - .5f) return Vector4.Zero;
        x = Math.Clamp(x, 0, input.Width - 1);
        y = Math.Clamp(y, 0, input.Height - 1);
        var x0 = (int)x; var y0 = (int)y;
        var x1 = Math.Min(x0 + 1, input.Width - 1); var y1 = Math.Min(y0 + 1, input.Height - 1);
        Vector4 At(int a, int b)
        {
            var value = input.Pixels[b * input.Width + a];
            return new(Transfer.Rgb(value) * value.W, value.W);
        }
        var result = Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x1, y0), x - x0),
            Vector4.Lerp(At(x0, y1), At(x1, y1), x - x0), y - y0);
        return result.W <= .00001f ? Vector4.Zero : new(Transfer.Rgb(result) / result.W, result.W);
    }

    private static Vector4[] Detail(Vector4[] pixels, int w, int h, ResolvedDevelopment d, float film, float effects,
        CancellationToken cancel)
    {
        var sharp = (d[P.Sharpness] + d[P.FilmSharpness] * film + .7f * d[P.PrintSharpness] * effects) / 100;
        var texture = d[P.Texture] / 100 * .46f;
        var clarity = (d[P.Clarity] + d[P.LocalContrast] + d[P.FilmMicrocontrast] * film) / 100 * .46f;
        var soften = (d[P.SoftFocus] + d[P.Diffusion] * .56f) / 100 * effects;
        var glow = d[P.Glow] / 100 * effects;
        var bloom = d[P.Bloom] / 100 * effects;
        var halation = (d[P.Halation] * effects + d[P.FilmHalation] * film) / 100;
        var ld = d[P.LumaDenoise] / 100;
        var cd = d[P.ChromaDenoise] / 100;
        if (sharp == 0 && texture == 0 && clarity == 0 && soften == 0 && glow == 0 && bloom == 0 && halation == 0 && ld == 0 && cd == 0)
            return pixels;
        var scale = Math.Max(.38f, Math.Max(w, h) / 1800f);
        var radius = Math.Clamp((int)MathF.Round(d[P.SharpRadius] * scale), 1, 35);
        var near = Blur(pixels, w, h, radius, cancel);
        var wide = clarity != 0 || soften != 0 || glow != 0 || bloom != 0 || halation != 0
            ? Blur(pixels, w, h, Math.Clamp((int)MathF.Round(13 * scale), 3, 96), cancel) : null;
        var output = new Vector4[pixels.Length];
        var threshold = d[P.SharpThreshold] / 100 * .047f;
        var mask = d[P.SharpMask] / 100;
        var dehalo = d[P.Dehalo] / 100;
        LinearCodec.Rows(h, cancel, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                var original = pixels[i];
                if (original.W <= 0) continue;
                var rgb = Transfer.Rgb(original);
                var close = near[i];
                var difference = rgb - close;
                var delta = Transfer.Luma(difference);
                var edge = MathF.Abs(delta);
                var y0 = Transfer.Luma(rgb);
                var thresholded = Smooth(threshold, threshold + .026f, edge);
                var baseNoise = 1 - Smooth(.014f, .095f, edge);
                rgb -= new Vector3(delta) * ld * baseNoise * .83f;
                rgb -= (difference - new Vector3(delta)) * cd * (.5f + .5f * baseNoise);
                var baseSharp = delta * (sharp * thresholded * Mix(1, Smooth(.011f, .076f, edge), mask) * .83f + texture);
                var cap = .16f * (1 - .74f * dehalo);
                rgb += new Vector3(Math.Clamp(baseSharp, -cap, cap));
                if (wide is not null)
                {
                    var blur = wide[i];
                    var glowY = Transfer.Luma(blur);
                    var darks = 1 - Smooth(.66f, .96f, y0);
                    rgb += new Vector3((y0 - glowY) * clarity * (.36f + .64f * darks));
                    rgb = Vector3.Lerp(rgb, blur, soften * (.30f + .23f * Smooth(.12f, .75f, y0)));
                    var spill = Math.Max(0, glowY - y0);
                    rgb += new Vector3(spill * glow * .65f + Math.Max(0, glowY - .48f) * bloom * darks * .30f);
                    rgb += new Vector3(1, .30f, .12f) * (spill * Smooth(.43f, .82f, glowY) * halation * .48f);
                }
                output[i] = new(rgb, original.W);
            }
        });
        return output;
    }

    private static Vector3[] Blur(Vector4[] source, int w, int h, int radius, CancellationToken cancel)
    {
        var horizontal = new Vector4[source.Length];
        var output = new Vector3[source.Length];
        var width = 2 * radius + 1;
        LinearCodec.Rows(h, cancel, y =>
        {
            var row = y * w;
            Vector4 At(int x)
            {
                var p = source[row + Math.Clamp(x, 0, w - 1)];
                return new(Transfer.Rgb(p) * p.W, p.W);
            }
            var sum = Vector4.Zero;
            for (var x = -radius; x <= radius; x++) sum += At(x);
            for (var x = 0; x < w; x++)
            {
                horizontal[row + x] = sum / width;
                sum += At(x + radius + 1) - At(x - radius);
            }
        });
        LinearCodec.Rows(w, cancel, x =>
        {
            Vector4 At(int y) => horizontal[Math.Clamp(y, 0, h - 1) * w + x];
            var sum = Vector4.Zero;
            for (var y = -radius; y <= radius; y++) sum += At(y);
            for (var y = 0; y < h; y++)
            {
                var i = y * w + x;
                output[i] = sum.W > .00001f ? Transfer.Rgb(sum) / sum.W : Transfer.Rgb(source[i]);
                sum += At(y + radius + 1) - At(y - radius);
            }
        });
        return output;
    }

    private static float Grain(float x, float y)
    {
        var a = (int)x; var b = (int)y;
        var u = x - a; var v = y - b;
        static float Hash(int x, int y)
        {
            var p = unchecked((uint)x * 374761393u + (uint)y * 668265263u + 1576389271u);
            p = (p ^ (p >> 13)) * 1274126177;
            return ((p ^ (p >> 16)) & 65535) / 32767.5f - 1;
        }
        return Mix(Mix(Hash(a, b), Hash(a + 1, b), u), Mix(Hash(a, b + 1), Hash(a + 1, b + 1), u), v);
    }
}
