namespace Cadra.Core;

public enum EdgeJoinDirection { FirstToSecond, SecondToFirst }

public readonly record struct PlanUnits(bool Pixels, int Dpi)
{
    private double Scale => Pixels ? Math.Clamp(Dpi, 72, 1200) / 25.4 : 1;
    public double Display(double mm) => Pixels ? Math.Round(mm * Scale, MidpointRounding.AwayFromZero) : mm;
    public double Millimetres(double value) => value / Scale;
}

public sealed record ZoneBounds(double? X = null, double? Y = null, double? Width = null, double? Height = null,
    bool KeepRatio = false, bool IndividualSize = false, bool Exact = true)
{
    public bool HasChanges => X.HasValue || Y.HasValue || Width.HasValue || Height.HasValue;

    public static Box Envelope(IEnumerable<Box> boxes)
    {
        var items = boxes.ToArray();
        return new(items.Min(b => b.X), items.Min(b => b.Y), items.Max(b => b.Right) - items.Min(b => b.X),
            items.Max(b => b.Bottom) - items.Min(b => b.Y));
    }

    public Dictionary<Guid, Box> Resize(IReadOnlyCollection<Cell> cells)
    {
        var group = Envelope(cells.Select(c => c.Bounds));
        var x = X ?? group.X;
        var y = Y ?? group.Y;
        (double X, double Y) Scale(Box box)
        {
            var w = Width / box.W;
            var h = Height / box.H;
            return KeepRatio ? (w ?? h ?? 1, w ?? h ?? 1) : (w ?? 1, h ?? 1);
        }
        var scale = IndividualSize ? (X: 1d, Y: 1d) : Scale(group);
        return cells.ToDictionary(c => c.Id, c =>
        {
            var b = c.Bounds;
            var size = IndividualSize ? Scale(b) : scale;
            return new Box(x + (b.X - group.X) * scale.X, y + (b.Y - group.Y) * scale.Y, b.W * size.X, b.H * size.Y);
        });
    }
}

public sealed record LayerEdits(double? Rotation = null, double? Opacity = null, LayerBlend? Blend = null,
    LayerEdge? Edge = null, double? EdgeWidth = null, bool? Backdrop = null)
{
    public bool HasChanges => Rotation.HasValue || Opacity.HasValue || Blend.HasValue || Edge.HasValue || EdgeWidth.HasValue || Backdrop.HasValue;
    public LayerStyle Apply(LayerStyle layer) => layer with { Rotation = Rotation ?? layer.Rotation,
        Opacity = Opacity ?? layer.Opacity, Blend = Blend ?? layer.Blend, Edge = Edge ?? layer.Edge,
        EdgeWidth = EdgeWidth ?? layer.EdgeWidth, Backdrop = Backdrop ?? layer.Backdrop };
}
