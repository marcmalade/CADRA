namespace Cadra.Core;

public enum LayerBlend { Normal, Multiply, Screen, Overlay, Darken, Lighten, Difference }
public enum LayerEdge { Sharp, Feather, Spray }

public sealed record LayerStyle(double Rotation = 0, double Opacity = 1, LayerBlend Blend = LayerBlend.Normal,
    LayerEdge Edge = LayerEdge.Sharp, double EdgeWidth = 2, bool Backdrop = false)
{
    public static LayerStyle Cutout { get; } = new();
    public static LayerStyle Framed { get; } = new(Backdrop: true);

    public bool Valid => double.IsFinite(Rotation) && Math.Abs(Rotation) <= 3600 &&
        double.IsFinite(Opacity) && Opacity is >= 0 and <= 1 &&
        double.IsFinite(EdgeWidth) && EdgeWidth is >= 0 and <= 25 && Enum.IsDefined(Blend) && Enum.IsDefined(Edge);
}

public readonly record struct SheetPoint(double X, double Y)
{
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double Angle => Math.Atan2(Y, X) * 180 / Math.PI;
    public double Dot(SheetPoint other) => X * other.X + Y * other.Y;
    public SheetPoint Left => new(-Y, X);
    public SheetPoint Rotate(double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return new(X * cos - Y * sin, X * sin + Y * cos);
    }
    public static SheetPoint operator +(SheetPoint a, SheetPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static SheetPoint operator -(SheetPoint a, SheetPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static SheetPoint operator *(SheetPoint a, double factor) => new(a.X * factor, a.Y * factor);
}

// Edges are directed with filled material on their left, including holes in a mask.
public readonly record struct SheetEdge(SheetPoint A, SheetPoint B, bool Curved = false)
{
    public double Length => (B - A).Length;
    public SheetPoint Along => (B - A) * (1 / Length);
    public SheetPoint Center => (A + B) * .5;
    public SheetEdge Translate(SheetPoint delta) => this with { A = A + delta, B = B + delta };
    public SheetPoint Nearest(SheetPoint point) => A + Along * Math.Clamp((point - A).Dot(Along), 0, Length);
}

public readonly record struct EdgeJoin(SheetPoint Translation, double Rotation)
{
    public static EdgeJoin Between(SheetEdge mobile, SheetPoint from, SheetEdge target, SheetPoint to, SheetPoint pivot, double gap)
    {
        var angle = Math.IEEERemainder(target.Along.Angle + 180 - mobile.Along.Angle, 360);
        var rotated = pivot + (from - pivot).Rotate(angle);
        return new(to - target.Along.Left * gap - rotated, angle);
    }
}

public readonly record struct EdgeContact(SheetEdge Mobile, SheetEdge Target, SheetPoint Correction, double Score)
{
    public static EdgeContact? Between(SheetEdge mobile, SheetEdge target, double tolerance)
    {
        var axis = target.Along;
        var facing = mobile.Along.Dot(axis);
        // For straight edges, only offer a seam when they are already parallel.
        // Curved edges contact locally, using the tangent of the sampled contour.
        if (facing > (mobile.Curved || target.Curved ? -.998 : -.9999999)) return null;
        var start = Math.Max(0, (mobile.B - target.A).Dot(axis));
        var end = Math.Min(target.Length, (mobile.A - target.A).Dot(axis));
        if (end - start < .025) return null;
        var normal = axis.Left;
        var point = target.A + axis * ((start + end) / 2);
        var offset = (point - mobile.Nearest(point)).Dot(normal);
        if (Math.Abs(offset) > tolerance) return null;
        var correction = normal * offset;
        return new(mobile.Translate(correction), target, correction,
            Math.Abs(offset) + (1 + facing) * tolerance - .08 * Math.Min(1, (end - start) / 5));
    }
}

public readonly record struct AxisContact(double Shift, double Target, double Low, double High, double Score)
{
    public static AxisContact? Find(Box moving, IEnumerable<Box> references, bool x, double reach)
    {
        AxisContact? best = null;
        var source = Positions(moving, x);
        foreach (var b in references)
        {
            var target = Positions(b, x);
            for (var i = 0; i < source.Length; i++)
                for (var j = 0; j < target.Length; j++)
                {
                    var shift = target[j] - source[i];
                    var score = Math.Abs(shift) + Gap(moving, b, !x) * .002 + (i == j ? 0 : .12);
                    if (Math.Abs(shift) > reach || score >= (best?.Score ?? double.PositiveInfinity)) continue;
                    best = new(shift, target[j], x ? Math.Min(moving.Y, b.Y) : Math.Min(moving.X, b.X),
                        x ? Math.Max(moving.Bottom, b.Bottom) : Math.Max(moving.Right, b.Right), score);
                }
        }
        return best;
    }

    private static double[] Positions(Box b, bool x) => x ? [b.X, b.CenterX, b.Right] : [b.Y, b.CenterY, b.Bottom];

    public static double Gap(Box a, Box b, bool x) => x
        ? Math.Max(0, Math.Max(a.X - b.Right, b.X - a.Right))
        : Math.Max(0, Math.Max(a.Y - b.Bottom, b.Y - a.Bottom));
}
