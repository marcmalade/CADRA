using System.Collections.Immutable;

namespace Cadra.Core;

public enum CutoutShape { Rectangle, Rounded, Ellipse, Star, Cloud, Grains, Heart, Diamond, Hexagon, FreePath }
public enum CutoutOperation { Add, Subtract, Intersect }
public readonly record struct CutoutVertex(double X, double Y);

public sealed record CutoutMask(CutoutShape Shape, Box Bounds, CutoutOperation Operation = CutoutOperation.Add,
    double Angle = 0, int Detail = 5, double Roundness = .4, ImmutableArray<CutoutVertex>? Vertices = null)
{
    public void Check()
    {
        if (!Enum.IsDefined(Shape) || !Enum.IsDefined(Operation) || !PhotoCutout.Unit.Contains(Bounds) ||
            Bounds.W < .01 || Bounds.H < .01 || !double.IsFinite(Angle) || Angle is < -180 or > 180 ||
            Detail is < 3 or > 12 || !double.IsFinite(Roundness) || Roundness is < .15 or > .85 ||
            Shape == CutoutShape.FreePath && (Vertices is not { Length: >= 3 and <= 96 } points ||
                points.Any(p => !PhotoCutout.Unit.Contains(p.X, p.Y))))
            throw new InvalidDataException("Forme de découpe invalide.");
    }
}

public readonly record struct CutoutTile(Box Source, Box Destination, CutoutMask? Mask = null);
public sealed record GeneratedPattern(PatternRecipe Recipe, CutoutMask Seed);

public sealed record PhotoCutout(Box Crop, ImmutableArray<CutoutMask> Masks, ImmutableArray<CutoutTile>? Tiles = null,
    GeneratedPattern? Pattern = null)
{
    public static Box Unit { get; } = new(0, 0, 1, 1);
    public static PhotoCutout Full { get; } = new(Unit, []);

    public void Check()
    {
        if (!Unit.Contains(Crop) || Crop.W < .001 || Crop.H < .001 || Masks.IsDefault || Masks.Length > 48 ||
            Masks.Any(m => m is null) || !Masks.IsEmpty && Masks[0].Operation != CutoutOperation.Add)
            throw new InvalidDataException("Recadrage ou combinaison de masques invalide.");
        foreach (var mask in Masks) mask.Check();
        if (Tiles is { } tiles)
        {
            if (tiles.IsDefault || tiles.Length > 48 || tiles.Any(t => !Unit.Contains(t.Source) || !Unit.Contains(t.Destination)))
                throw new InvalidDataException("Disposition de tuiles invalide.");
            foreach (var tile in tiles) tile.Mask?.Check();
        }
        if (Pattern is { } pattern)
        {
            if (pattern.Recipe is not { SizeFormula.Length: >= 1 and <= 180, OrderFormula.Length: >= 1 and <= 180,
                ColumnFormula.Length: >= 1 and <= 180 } || pattern.Seed is null)
                throw new InvalidDataException("Modèle de motif invalide.");
            pattern.Seed.Check();
        }
    }
}
