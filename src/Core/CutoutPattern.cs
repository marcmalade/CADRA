using System.Collections.Immutable;

namespace Cadra.Core;

public enum PatternGeometry { Horizontal, Vertical, Mosaic, Nest, Spiral, Rosette }

public sealed record PatternRecipe(PatternGeometry Geometry, int Count, int Columns, string SizeFormula,
    string OrderFormula = "i", double ReferenceWidth = 100, double Gap = 0, double Step = 0, bool Alternate = false,
    string ColumnFormula = "1")
{
    public ImmutableArray<CutoutTile> Generate(CutoutMask seed, double aspect)
    {
        if (!Enum.IsDefined(Geometry) || Count is < 2 or > 48 || Columns is < 2 or > 12 ||
            !double.IsFinite(ReferenceWidth + Gap + Step + aspect) || ReferenceWidth is < 5 or > 2000 ||
            Gap is < 0 or > 100 || Step is < 0 or > 500 || aspect <= 0 ||
            Geometry == PatternGeometry.Mosaic && Count * Columns > 48)
            throw new FormatException("Choisissez de 2 à 48 zones, avec un maximum de 48 tuiles en mosaïque.");
        seed.Check();
        var sizes = PatternFormula.Parse(SizeFormula);
        var order = PatternFormula.Parse(OrderFormula);
        double Size(int i, int n)
        {
            var value = sizes(i, n);
            return value > 0 ? value : throw new FormatException($"La taille de la zone {i} doit être positive.");
        }
        var localSeed = seed with { Bounds = PhotoCutout.Unit, Operation = CutoutOperation.Add };
        if (Geometry is PatternGeometry.Horizontal or PatternGeometry.Vertical or PatternGeometry.Mosaic)
        {
            var height = ReferenceWidth / aspect;
            var rows = Geometry == PatternGeometry.Vertical ? new[] { (Start: 0d, Length: 1d) } :
                Partitions(Count, height, Size);
            var columns = Geometry == PatternGeometry.Horizontal ? new[] { (Start: 0d, Length: 1d) } :
                Geometry == PatternGeometry.Vertical ? Partitions(Count, ReferenceWidth, Size) :
                    Partitions(Columns, ReferenceWidth, PatternFormula.Parse(ColumnFormula), step: false);
            var boxes = rows.SelectMany(y => columns.Select(x => new Box(x.Start, y.Start, x.Length, y.Length))).ToArray();
            var sourceOrder = Enumerable.Range(0, boxes.Length).OrderBy(i => order(i + 1, boxes.Length)).ToArray();
            return [.. boxes.Select((b, i) => new CutoutTile(boxes[sourceOrder[i]], b, localSeed))];
        }

        var weights = Enumerable.Range(1, Count).Select(i => Size(i, Count)).ToArray();
        var max = weights.Max();
        var b = seed.Bounds;
        var radius = Math.Min(Math.Min(b.CenterX, 1 - b.CenterX), Math.Min(b.CenterY, 1 - b.CenterY));
        var result = ImmutableArray.CreateBuilder<CutoutTile>(Count);
        for (var i = 0; i < Count; i++)
        {
            var ratio = weights[i] / max;
            var angle = order(i + 1, Count);
            double x = b.CenterX, y = b.CenterY, width = b.W, height = b.H;
            if (Geometry == PatternGeometry.Nest)
            {
                ratio = Math.Min(weights[i], Math.Min(2 * Math.Min(b.CenterX, 1 - b.CenterX) / b.W,
                    2 * Math.Min(b.CenterY, 1 - b.CenterY) / b.H));
                width *= ratio;
                height *= ratio;
            }
            else
            {
                var theta = angle * Math.PI / 180;
                var distance = radius * (Geometry == PatternGeometry.Spiral ? .78 * (i + 1d) / Count : .62);
                x += Math.Cos(theta) * distance;
                y += Math.Sin(theta) * distance;
                var pieceScale = (.21 + .41 * ratio) * (Geometry == PatternGeometry.Spiral ? 1 - .65 * i / Count : 1);
                width *= pieceScale;
                height *= pieceScale;
            }
            width = Math.Clamp(width, .012, 1);
            height = Math.Clamp(height, .012, 1);
            var box = new Box(Math.Clamp(x - width / 2, 0, 1 - width), Math.Clamp(y - height / 2, 0, 1 - height), width, height);
            var rotation = Geometry == PatternGeometry.Nest ? seed.Angle : (seed.Angle + angle + 180) % 360 - 180;
            if (rotation < -180) rotation += 360;
            result.Add(new(box, box, localSeed with { Angle = rotation }));
        }
        return result.MoveToImmutable();

        (double Start, double Length)[] Partitions(int number, double millimetres, Func<int, int, double> formula, bool step = true)
        {
            var values = Enumerable.Range(1, number).Select(i => formula(i, number)).ToArray();
            var usable = millimetres - (number - 1) * Gap;
            if (usable <= 0 || values.Any(v => v <= 0)) throw new FormatException("Les tailles doivent être positives et les gouttières tenir sur la surface.");
            var factor = step && Step > 0 ? Step : usable / values.Sum();
            var total = values.Sum() * factor + (number - 1) * Gap;
            if (total > millimetres + .0001) throw new FormatException("Le pas en millimètres dépasse la taille de référence.");
            var cursor = (millimetres - total) / 2;
            var partitions = new (double Start, double Length)[number];
            for (var i = 0; i < number; i++)
            {
                var length = values[i] * factor;
                if (length < .001 * millimetres)
                    throw new FormatException("Une zone est trop petite. Réduisez l’écart entre les valeurs de la formule.");
                partitions[i] = (Math.Max(0, cursor / millimetres), length / millimetres);
                cursor += length + Gap;
            }
            return partitions;
        }
    }

    public PhotoCutout Combine(PhotoCutout source, ImmutableArray<CutoutTile> pieces)
    {
        if (Geometry is PatternGeometry.Vertical or PatternGeometry.Horizontal or PatternGeometry.Mosaic)
            return source with { Tiles = pieces, Masks = [] };
        if (Geometry == PatternGeometry.Nest) pieces = [.. pieces.OrderByDescending(p => p.Destination.W * p.Destination.H)];
        return source with { Tiles = null, Masks = [.. pieces.Select((p, i) => p.Mask! with
        {
            Bounds = p.Destination, Operation = Geometry == PatternGeometry.Nest && Alternate && i % 2 == 1
                ? CutoutOperation.Subtract : CutoutOperation.Add
        })] };
    }
}

public sealed record CutoutPatternPreset(string Name, PatternRecipe Recipe, CutoutMask Seed, bool Favorite = false);
