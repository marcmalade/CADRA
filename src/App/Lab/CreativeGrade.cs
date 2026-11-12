using System.Numerics;
using Cadra.Core;

namespace Cadra.Lab;

internal sealed class CreativeGrade(CreativeLook look)
{
    private readonly Vector3 _dark = Color(look.Dark), _mid = Color(look.Mid),
        _light = Color(look.Light), _highlight = Color(look.Highlight);
    private readonly float _cos = MathF.Cos((float)(look.Angle * Math.PI / 180));
    private readonly float _sin = MathF.Sin((float)(look.Angle * Math.PI / 180));
    private readonly float _scale = (float)look.Scale;

    internal Vector3 Apply(Vector3 rgb, float u, float v)
    {
        var y = Math.Clamp(Transfer.Encode(Transfer.Luma(rgb)), 0, 1);
        var amount = (float)look.Amount;
        var t = Math.Clamp(.5f + ((u - .5f) * _cos + (v - .5f) * _sin) / _scale, 0, 1);
        var x = u * _cos + v * _sin;
        var z = v * _cos - u * _sin;
        var spectral = t * 2.2f + .24f * y;
        var strength = .45f + .55f * y;
        Vector3 next;
        switch (look.Effect)
        {
            case CreativeEffect.Negative:
                next = Vector3.One - Vector3.Clamp(Transfer.Encode(rgb), Vector3.Zero, Vector3.One);
                break;
            case CreativeEffect.Duotone:
                next = Vector3.Lerp(_dark, _light, y);
                break;
            case CreativeEffect.Tritone:
                next = y < .5f ? Vector3.Lerp(_dark, _mid, 2 * y) : Vector3.Lerp(_mid, _light, 2 * y - 1);
                break;
            case CreativeEffect.FourTone:
                next = y < 1f / 3 ? Vector3.Lerp(_dark, _mid, 3 * y) :
                    y < 2f / 3 ? Vector3.Lerp(_mid, _light, 3 * y - 1) : Vector3.Lerp(_light, _highlight, 3 * y - 2);
                break;
            case CreativeEffect.Gradient:
                next = Vector3.Lerp(_dark, _light, t);
                amount *= ((look.Dark >> 24) * (1 - t) + (look.Light >> 24) * t) / 255;
                break;
            case CreativeEffect.Posterize:
                var levels = Math.Max(2, (int)Math.Round(2 + _scale * 3));
                var source = Transfer.Encode(rgb) * (levels - 1);
                next = new Vector3(MathF.Round(source.X), MathF.Round(source.Y), MathF.Round(source.Z)) / (levels - 1);
                break;
            case CreativeEffect.Halftone:
                var gx = Fract(x * 90 / _scale) - .5f;
                var gy = Fract(z * 90 / _scale) - .5f;
                var dot = MathF.Sqrt(gx * gx + gy * gy) < MathF.Sqrt(1 - y) * .57f;
                next = dot ? _dark : _light;
                break;
            case CreativeEffect.Pearl:
                next = Vector3.Lerp(new Vector3(.77f, .81f, .87f), Spectrum(spectral), .18f) * strength;
                amount *= .42f + .52f * y;
                break;
            case CreativeEffect.Iridescent:
                next = Spectrum(spectral + .12f * MathF.Sin(z * 18)) * strength;
                amount *= .28f + .72f * y;
                break;
            case CreativeEffect.Diamond:
                var fx = Fract(x * 48 / _scale);
                var fy = Fract(z * 48 / _scale);
                var facet = fx + fy < 1 ? .36f + .64f * fx : .28f + .72f * fy;
                next = Vector3.Lerp(Spectrum(spectral + facet * .39f), Vector3.One, MathF.Pow(facet, 9)) * strength;
                amount *= .5f + .5f * y;
                break;
            case CreativeEffect.Sparkles:
                var sx = x * 66 / _scale;
                var sy = z * 66 / _scale;
                var seed = Fract(MathF.Sin(MathF.Floor(sx) * 47.1f + MathF.Floor(sy) * 71.7f) * 5196);
                var dx = MathF.Abs(Fract(sx) - (.2f + seed * .6f));
                var dy = MathF.Abs(Fract(sy) - (.8f - seed * .6f));
                var spark = seed < .33f ? 0 : Math.Clamp(1 - Math.Min(dx * 32 + dy * 4, dx * 4 + dy * 32), 0, 1);
                next = Vector3.Lerp(_light, Vector3.One, spark);
                amount *= spark * (.62f + .38f * y);
                break;
            case CreativeEffect.Prism:
                var band = Fract(x * 5 / _scale + .14f * MathF.Sin(z * 12));
                next = Spectrum(band + y * .25f) * strength;
                amount *= Math.Clamp(1 - Math.Abs(band - .5f) * 2, 0, 1);
                break;
            default: return rgb;
        }
        return Vector3.Lerp(rgb, Transfer.Decode(next), amount);
    }

    private static float Fract(float x) => x - MathF.Floor(x);
    private static Vector3 Spectrum(float hue)
    {
        var a = 2 * MathF.PI * hue;
        return new(.65f + .35f * MathF.Cos(a), .65f + .35f * MathF.Cos(a - 2.0944f), .65f + .35f * MathF.Cos(a + 2.0944f));
    }
    private static Vector3 Color(uint argb) => new((argb >> 16 & 255) / 255f, (argb >> 8 & 255) / 255f, (argb & 255) / 255f);
}
