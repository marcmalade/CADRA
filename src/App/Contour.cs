using Cadra.Core;
using SkiaSharp;

namespace Cadra;

internal readonly record struct EdgePick(SheetEdge Edge, SheetPoint Point, SheetEdge Tangent, double Distance);

internal sealed class Contour
{
    private readonly record struct Span(SheetEdge Edge, Curve? Curve, double Low, double High, bool Reversed);

    private readonly record struct Curve(SKPathVerb Verb, SheetPoint A, SheetPoint B, SheetPoint C, SheetPoint D, double Weight)
    {
        public SheetPoint At(double t)
        {
            var u = 1 - t;
            if (Verb == SKPathVerb.Cubic) return A * (u * u * u) + B * (3 * u * u * t) + C * (3 * u * t * t) + D * (t * t * t);
            var f = 2 * u * t * Weight;
            return (A * (u * u) + B * f + C * (t * t)) * (1 / (u * u + f + t * t));
        }
    }

    private readonly List<Span> _spans = [];
    private readonly SheetEdge[] _edges;
    private readonly EdgeIndex? _index;
    public Box Bounds { get; }

    public Contour(SKPath path)
    {
        var bounds = path.TightBounds;
        Bounds = new(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        using var it = path.CreateRawIterator();
        Span<SKPoint> points = stackalloc SKPoint[4];
        SheetPoint start = default, last = default;
        var open = false;
        SKPathVerb verb;
        while ((verb = it.Next(points)) != SKPathVerb.Done && _spans.Count < 24000)
        {
            var a = new SheetPoint(points[0].X, points[0].Y);
            var b = new SheetPoint(points[1].X, points[1].Y);
            switch (verb)
            {
                case SKPathVerb.Move:
                    if (open) Add(last, start);
                    start = last = a;
                    open = true;
                    break;
                case SKPathVerb.Close:
                    Add(last, start);
                    open = false;
                    break;
                case SKPathVerb.Line:
                    Add(a, b);
                    last = b;
                    break;
                case SKPathVerb.Quad:
                case SKPathVerb.Conic:
                case SKPathVerb.Cubic:
                    var c = new SheetPoint(points[2].X, points[2].Y);
                    var d = verb == SKPathVerb.Cubic ? new SheetPoint(points[3].X, points[3].Y) : c;
                    var curve = new Curve(verb, a, b, c, d, verb == SKPathVerb.Conic ? it.ConicWeight() : 1);
                    Divide(curve, a, d, 0, 1, 0);
                    last = d;
                    break;
            }
        }
        if (open) Add(last, start);
        _edges = _spans.Select(s => s.Edge).ToArray();
        if (_edges.Length > 48) _index = new EdgeIndex(_edges, 0, _edges.Length);

        void Divide(Curve curve, SheetPoint a, SheetPoint b, double low, double high, int level)
        {
            var t = (low + high) / 2;
            var mid = curve.At(t);
            var chord = b - a;
            var error = Math.Max((mid - (a + chord * .5)).Length,
                Math.Max((curve.At((3 * low + high) / 4) - (a + chord * .25)).Length,
                    (curve.At((low + 3 * high) / 4) - (a + chord * .75)).Length));
            if (level >= 12 || error < .015 && chord.Length < 3.5)
            {
                Add(a, b, curve, low, high);
                return;
            }
            Divide(curve, a, mid, low, t, level + 1);
            Divide(curve, mid, b, t, high, level + 1);
        }

        void Add(SheetPoint a, SheetPoint b, Curve? curve = null, double low = 0, double high = 1)
        {
            var edge = new SheetEdge(a, b, curve.HasValue);
            if (edge.Length < .0005 || _spans.Count >= 24000) return;
            var mid = curve?.At((low + high) / 2) ?? edge.Center;
            var normal = edge.Along.Left * Math.Min(.035, edge.Length / 8);
            bool Inside(SheetPoint p) => path.Contains((float)p.X, (float)p.Y);
            var reverse = !Inside(mid + normal) && Inside(mid - normal);
            _spans.Add(new(reverse ? edge with { A = b, B = a } : edge, curve, low, high, reverse));
        }
    }

    public IEnumerable<SheetEdge> Near(Box box, double reach)
    {
        var area = box.Inset(Insets.All(-reach));
        return _index is { } index ? index.Query(_edges, area) : _edges.Where(e => Intersects(EdgeBounds(e), area));
    }

    public static Box EdgeBounds(SheetEdge edge) => new(Math.Min(edge.A.X, edge.B.X), Math.Min(edge.A.Y, edge.B.Y),
        Math.Abs(edge.A.X - edge.B.X), Math.Abs(edge.A.Y - edge.B.Y));

    private static bool Intersects(Box a, Box b) => a.X <= b.Right && a.Right >= b.X && a.Y <= b.Bottom && a.Bottom >= b.Y;

    private sealed class EdgeIndex
    {
        private readonly Box _bounds;
        private readonly int _start, _count;
        private readonly EdgeIndex? _left, _right;

        public EdgeIndex(SheetEdge[] edges, int start, int count)
        {
            _start = start;
            _count = count;
            var (x, y, right, bottom) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
            for (var i = start; i < start + count; i++)
            {
                var b = EdgeBounds(edges[i]);
                x = Math.Min(x, b.X); y = Math.Min(y, b.Y);
                right = Math.Max(right, b.Right); bottom = Math.Max(bottom, b.Bottom);
            }
            _bounds = new(x, y, right - x, bottom - y);
            if (count <= 16) return;
            var horizontal = _bounds.W > _bounds.H;
            Array.Sort(edges, start, count, Comparer<SheetEdge>.Create((a, b) =>
                horizontal ? a.Center.X.CompareTo(b.Center.X) : a.Center.Y.CompareTo(b.Center.Y)));
            _left = new(edges, start, count / 2);
            _right = new(edges, start + count / 2, count - count / 2);
        }

        public IEnumerable<SheetEdge> Query(SheetEdge[] edges, Box area)
        {
            if (!Intersects(_bounds, area)) yield break;
            if (_left is not null && _right is not null)
            {
                foreach (var edge in _left.Query(edges, area)) yield return edge;
                foreach (var edge in _right.Query(edges, area)) yield return edge;
                yield break;
            }
            for (var i = _start; i < _start + _count; i++)
                if (Intersects(EdgeBounds(edges[i]), area)) yield return edges[i];
        }
    }

    public EdgePick? Pick(SheetPoint point, double reach)
    {
        EdgePick? best = null;
        foreach (var span in _spans)
        {
            var edge = span.Edge;
            var near = edge.Nearest(point);
            if ((near - point).Length > (best?.Distance ?? reach) + .025) continue;
            var tangent = edge;
            if (span.Curve is { } curve)
            {
                var (low, high) = (span.Low, span.High);
                for (var i = 0; i < 14; i++)
                {
                    var p = low + (high - low) / 3;
                    var q = high - (high - low) / 3;
                    if ((curve.At(p) - point).Length <= (curve.At(q) - point).Length) high = q;
                    else low = p;
                }
                var t = (low + high) / 2;
                near = curve.At(t);
                var dir = curve.At(Math.Min(1, t + .00001)) - curve.At(Math.Max(0, t - .00001));
                if (dir.Length > 1e-8)
                {
                    dir *= (span.Reversed ? -1 : 1) / dir.Length;
                    tangent = new(near - dir, near + dir, true);
                }
            }
            var distance = (near - point).Length;
            if (distance <= reach && distance < (best?.Distance ?? double.PositiveInfinity))
                best = new(edge, near, tangent, distance);
        }
        return best;
    }
}
