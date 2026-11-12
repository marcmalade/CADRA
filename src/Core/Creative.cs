using System.Collections.Immutable;

namespace Cadra.Core;

public enum CreativeEffect
{
    None, Negative, Duotone, Tritone, FourTone, Gradient, Posterize, Halftone, Pearl, Iridescent, Diamond, Sparkles, Prism
}

public sealed record CreativeLook(CreativeEffect Effect = CreativeEffect.None, double Amount = 1,
    uint Dark = 0xFF181E35, uint Mid = 0xFFBD545F, uint Light = 0xFFFFE6AF, uint Highlight = 0xFFFFFFFF,
    double Scale = 1, double Angle = 45)
{
    public bool Neutral => Effect == CreativeEffect.None || Amount == 0;

    public void Check()
    {
        if (!Enum.IsDefined(Effect) || !double.IsFinite(Amount + Scale + Angle) || Amount is < 0 or > 1 ||
            Scale is < .2 or > 5 || Angle is < -180 or > 180)
            throw new InvalidDataException("Effet créatif invalide.");
    }
}

public enum ArtTool { Brush, Spray, Stamp, Eraser, Fill, Gradient, Text, Clone }
public enum BrushTip { Round, Square, Chisel, Pencil, Dry, Pastel, Star, Diamond, Heart, Leaf }
public readonly record struct ArtPoint(double X, double Y);

public sealed record ArtMark(ArtTool Tool, BrushTip Tip, uint Color, uint EndColor, double Size,
    double Opacity, ImmutableArray<ArtPoint> Points, Box? Selection = null, string? Text = null, int Seed = 0, ArtPoint? Sample = null)
{
    public static void Check(ImmutableArray<ArtMark> marks)
    {
        if (marks.IsDefault || marks.Length > 150 || marks.Any(m => m is null) ||
            marks.Sum(m => m.Points.IsDefault ? 0 : (long)m.Points.Length) > 18000)
            throw new InvalidDataException("Le dessin dépasse la capacité de la recette.");
        foreach (var mark in marks)
        {
            if (!Enum.IsDefined(mark.Tool) || !Enum.IsDefined(mark.Tip) || !double.IsFinite(mark.Size + mark.Opacity) ||
                mark.Size is < .001 or > .4 || mark.Opacity is < 0 or > 1 || mark.Points.IsDefaultOrEmpty ||
                mark.Points.Length > 400 || mark.Points.Any(p => !Valid(p)) ||
                mark.Tool == ArtTool.Clone && (mark.Sample is not { } sample || !Valid(sample)) ||
                mark.Selection is { } box && !new Box(0, 0, 1, 1).Contains(box) || mark.Text is { Length: > 500 })
                throw new InvalidDataException("Un trait du dessin est invalide.");
        }

        static bool Valid(ArtPoint p) => double.IsFinite(p.X + p.Y) && p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1;
    }
}
