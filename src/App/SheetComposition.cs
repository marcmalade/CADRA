using System.Windows.Input;
using Cadra.Core;
using SkiaSharp;

namespace Cadra;

internal readonly record struct SelectedEdge(Guid Cell, EdgePick Pick);

public sealed partial class SheetView
{
    private sealed record SnapGuides(Page Page, EdgeContact? Edge, AxisContact? X, AxisContact? Y);

    private readonly Dictionary<Guid, Contour> _contours = [];
    private Page? _contourPage;
    private Project? _contourProject;
    private Cell[] _layers = [];
    private Guid? _dragAnchor;
    private EdgeContact? _contact;
    private AxisContact? _axisX, _axisY;
    private SnapGuides? _lastSnap;
    private bool _dragBlocked;
    private SelectedEdge? _firstEdge, _secondEdge, _hover;
    private bool _inspectingEdges;

    internal Action<string>? CompositionNotice { get; set; }
    internal Action? EdgeSelectionChanged { get; set; }
    internal bool ReverseJoin { get; set; }
    internal SelectedEdge? FirstEdge { get { Scene(); return _firstEdge; } }
    internal SelectedEdge? SecondEdge { get { Scene(); return _secondEdge; } }

    internal bool InspectingEdges
    {
        get => _inspectingEdges;
        set
        {
            if (_inspectingEdges == value) return;
            _inspectingEdges = value;
            Cursor = value ? Cursors.Cross : Cursors.Arrow;
            _firstEdge = _secondEdge = _hover = null;
            _lastSnap = null;
            InvalidateVisual();
        }
    }

    private Cell[] Scene()
    {
        if (State is null) return [];
        if (ReferenceEquals(State.Page, _contourPage) && ReferenceEquals(State.Project, _contourProject)) return _layers;
        if (!ReferenceEquals(_contourPage, State.Page)) _firstEdge = _secondEdge = _hover = null;
        _contourPage = State.Page;
        _contourProject = State.Project;
        _contours.Clear();
        return _layers = PageRenderer.LayerOrder(State.Page);
    }

    private Placement? LayerPlacement(Cell cell) => State!.Page.Placements.GetValueOrDefault(cell.Id);
    private Photo? LayerPhoto(Placement? placement) => placement?.PhotoId is { } id ? State!.Photos.GetValueOrDefault(id) : null;

    private SKPath Outline(Cell cell)
    {
        var placement = LayerPlacement(cell);
        var photo = LayerPhoto(placement);
        return PageRenderer.VisiblePath(cell, placement, photo, photo is null ? null : Recipe?.Invoke(State!.Page, cell, photo));
    }

    private Contour ContourOf(Cell cell)
    {
        if (_contours.TryGetValue(cell.Id, out var cached)) return cached;
        using var path = Outline(cell);
        return _contours[cell.Id] = new Contour(path);
    }

    private Box Envelope(Cell cell)
    {
        var angle = (LayerPlacement(cell)?.Layer?.Rotation ?? 0) * Math.PI / 180;
        if (angle == 0) return cell.Bounds;
        var (sin, cos) = Math.SinCos(angle);
        var b = cell.Bounds;
        var w = Math.Abs(b.W * cos) + Math.Abs(b.H * sin);
        var h = Math.Abs(b.W * sin) + Math.Abs(b.H * cos);
        return new(b.CenterX - w / 2, b.CenterY - h / 2, w, h);
    }

    private Cell? HitLayer(SheetPoint point, bool frame)
    {
        var cells = Scene();
        if (!frame && !View.Clean)
            for (var i = cells.Length - 1; i >= 0; i--)
            {
                var c = cells[i];
                if (State!.Cells.Contains(c.Id) && Math.Abs(c.Bounds.Right - point.X) * _scale <= 10 &&
                    Math.Abs(c.Bounds.Bottom - point.Y) * _scale <= 10) return c;
            }

        Cell? empty = null;
        for (var i = cells.Length - 1; i >= 0; i--)
        {
            var cell = cells[i];
            var placement = LayerPlacement(cell);
            if (frame && cell.Bounds.Contains(point.X, point.Y)) return cell;
            if (!Envelope(cell).Contains(point.X, point.Y)) continue;
            if (placement?.PhotoId is null && placement?.Layer is null) { empty ??= cell; continue; }
            if (placement?.Layer?.Opacity == 0) continue;
            using var path = Outline(cell);
            if (path.Contains((float)point.X, (float)point.Y)) return cell;
        }
        return empty;
    }

    private SelectedEdge? NearestEdge(SheetPoint point, Guid? preferOther = null)
    {
        var reach = 10 / _scale;
        SelectedEdge? best = null;
        var score = double.PositiveInfinity;
        foreach (var cell in Scene().Reverse())
        {
            var place = LayerPlacement(cell);
            if (place?.Layer?.Opacity == 0 || !Envelope(cell).Inset(Insets.All(-reach)).Contains(point.X, point.Y)) continue;
            if (ContourOf(cell).Pick(point, reach) is not { } pick) continue;
            var distance = pick.Distance + (cell.Id == preferOther ? 1 / _scale : 0);
            if (distance >= score - 1e-6) continue;
            score = distance;
            best = new(cell.Id, pick);
        }
        return best;
    }

    private void SelectEdge(SheetPoint point)
    {
        if (NearestEdge(point, _firstEdge?.Cell) is not { } selected)
            _firstEdge = _secondEdge = null;
        else if (_firstEdge is not { } first || first.Cell == selected.Cell)
        {
            _firstEdge = selected;
            _secondEdge = null;
        }
        else _secondEdge = selected;

        if ((ReverseJoin ? _secondEdge ?? _firstEdge : _firstEdge) is { } mobile)
        {
            State!.Cells.Clear();
            State.Cells.Add(mobile.Cell);
        }
        EdgeSelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private void HoverEdge(System.Windows.Point point)
    {
        if (!InspectingEdges || View.Clean || View.MultiPage || _scale <= 0) return;
        var p = Mm(point);
        var next = NearestEdge(new(p.X, p.Y), _firstEdge?.Cell);
        if (next == _hover) return;
        _hover = next;
        InvalidateVisual();
    }

    internal void RefreshJoined(Guid first, SheetPoint firstPoint, Guid second, SheetPoint secondPoint)
    {
        var cells = Scene();
        var a = cells.FirstOrDefault(c => c.Id == first);
        var b = cells.FirstOrDefault(c => c.Id == second);
        if (a is not null && ContourOf(a).Pick(firstPoint, .2) is { } m) _firstEdge = new(first, m);
        if (b is not null && ContourOf(b).Pick(secondPoint, .2) is { } t) _secondEdge = new(second, t);
        InvalidateVisual();
    }

    private Dictionary<Guid, Box> DragLayers(SheetPoint delta, bool bypass)
    {
        var cells = Scene();
        var start = _startCells!;
        var active = cells.First(c => c.Id == _dragAnchor);
        var others = cells.Where(c => !start.ContainsKey(c.Id)).ToArray();
        Dictionary<Guid, Box> Shift(SheetPoint move) => start.ToDictionary(p => p.Key,
            p => p.Value with { X = p.Value.X + move.X, Y = p.Value.Y + move.Y });
        var page = State!.Page;
        bool Allowed(SheetPoint move)
        {
            var allowed = page.Paper.Bounds.Inset(Insets.All(-page.Bleed));
            foreach (var box in start.Values)
            {
                var moved = box with { X = box.X + move.X, Y = box.Y + move.Y };
                if (!allowed.Contains(moved) || !page.AllowOverlap && others.Any(c => c.Bounds.Overlaps(moved))) return false;
            }
            return true;
        }
        _contact = null;
        _axisX = _axisY = null;
        var grid = View.Snap && !bypass && View.GridStep > 0 ? View.GridStep : 0;
        var reach = Math.Clamp(View.MagnetReach / _scale, .2, 12);
        var original = delta;
        if (!bypass && others.Length > 0 && (View.EdgeSnap || View.AxisSnap))
        {
            var source = ContourOf(active);
            var box = source.Bounds.Valid ? source.Bounds : active.Bounds;
            var moved = box with { X = box.X + delta.X, Y = box.Y + delta.Y };
            var near = others.Where(c => LayerPlacement(c)?.Layer?.Opacity != 0)
                .Select(c => (Cell: c, Box: Envelope(c))).ToArray();
            if (View.EdgeSnap)
            {
                var candidates = near.Where(c => Within(moved, c.Box, reach))
                    .OrderBy(c => AxisContact.Gap(moved, c.Box, true) + AxisContact.Gap(moved, c.Box, false)).Take(24);
                foreach (var candidate in candidates)
                    foreach (var target in ContourOf(candidate.Cell).Near(moved, reach))
                    {
                        var bounds = Contour.EdgeBounds(target);
                        var query = bounds with { X = bounds.X - original.X, Y = bounds.Y - original.Y };
                        foreach (var part in source.Near(query, reach))
                        {
                            var mobile = part.Translate(original);
                            if (EdgeContact.Between(mobile, target, reach) is not { } snap ||
                                snap.Score >= (_contact?.Score ?? double.PositiveInfinity) || !Allowed(original + snap.Correction)) continue;
                            _contact = snap;
                        }
                    }
                if (_contact is { } contact) delta += contact.Correction;
            }

            if (View.AxisSnap)
            {
                moved = box with { X = box.X + delta.X, Y = box.Y + delta.Y };
                // Compute true silhouette bounds only for candidates near an axis.
                var bounds = near.Where(c => AxisContact.Gap(moved, c.Box, true) <= reach || AxisContact.Gap(moved, c.Box, false) <= reach)
                    .Select(c => ContourOf(c.Cell).Bounds).Where(b => b.Valid).ToArray();
                if (_contact is null || Math.Abs(_contact.Value.Target.Along.X) > .99999)
                    _axisX = AxisContact.Find(moved, bounds, true, reach);
                if (_contact is null || Math.Abs(_contact.Value.Target.Along.Y) > .99999)
                    _axisY = AxisContact.Find(moved, bounds, false, reach);
                var adjust = new SheetPoint(_axisX?.Shift ?? 0, _axisY?.Shift ?? 0);
                if (_contact is { } join && EdgeContact.Between(join.Mobile.Translate(adjust), join.Target, .02) is null || !Allowed(delta + adjust))
                    _axisX = _axisY = null;
                else
                {
                    delta += adjust;
                    if (_contact is { } snap) _contact = snap with { Mobile = snap.Mobile.Translate(adjust) };
                }
            }
        }

        if (grid > 0 && _contact is null)
        {
            double Grid(double n) => Math.Round(n / grid) * grid;
            var b = start[active.Id];
            var snapped = new SheetPoint(_axisX.HasValue ? delta.X : Grid(b.X + delta.X) - b.X,
                _axisY.HasValue ? delta.Y : Grid(b.Y + delta.Y) - b.Y);
            if (Allowed(snapped)) delta = snapped;
        }
        _dragBlocked = !Allowed(delta);
        return Shift(delta);
    }

    private static bool Within(Box a, Box b, double distance) =>
        AxisContact.Gap(a, b, true) <= distance && AxisContact.Gap(a, b, false) <= distance;

    private void DrawCompositionGuides(SKCanvas canvas)
    {
        Scene();
        var previous = ReferenceEquals(_lastSnap?.Page, State?.Page) ? _lastSnap : null;
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        using var dash = SKPathEffect.CreateDash([(float)(5 / _scale), (float)(3 / _scale)], 0);
        var cyan = new SKColor(24, 211, 235);
        var lime = new SKColor(167, 247, 108);
        void Line(SheetPoint a, SheetPoint b, SKColor color, double width, bool dashed = false)
        {
            paint.Color = color;
            paint.StrokeWidth = (float)(width / _scale);
            paint.PathEffect = dashed ? dash : null;
            canvas.DrawLine((float)a.X, (float)a.Y, (float)b.X, (float)b.Y, paint);
        }
        void Edge(SheetEdge edge, SKColor color, double width = 2.5)
        {
            Line(edge.A, edge.B, new SKColor(18, 24, 26, 207), width + 2);
            Line(edge.A, edge.B, color, width);
        }
        if ((_axisX ?? previous?.X) is { } x) Line(new(x.Target, x.Low - 4), new(x.Target, x.High + 4), cyan, 1.65, true);
        if ((_axisY ?? previous?.Y) is { } y) Line(new(y.Low - 4, y.Target), new(y.High + 4, y.Target), cyan, 1.65, true);
        if ((_contact ?? previous?.Edge) is { } snap)
        {
            Edge(snap.Target, cyan, 6);
            Line(snap.Mobile.A, snap.Mobile.B, lime, 2.5);
        }
        if (_dragBlocked && _drag is not null)
        {
            paint.IsStroke = true;
            paint.Color = new SKColor(255, 98, 95);
            paint.StrokeWidth = (float)(2 / _scale);
            paint.PathEffect = dash;
            foreach (var b in _drag.Values) canvas.DrawRect((float)b.X, (float)b.Y, (float)b.W, (float)b.H, paint);
            paint.IsStroke = false;
        }

        if (_hover is { } hover) Edge(hover.Pick.Edge, SKColors.White);
        void Picked(SelectedEdge? item, SKColor color)
        {
            if (item is not { } selected) return;
            var pick = selected.Pick;
            var tangent = pick.Tangent.Along;
            Edge(pick.Edge.Curved ? new(pick.Point - tangent * (9 / _scale), pick.Point + tangent * (9 / _scale), true) : pick.Edge, color);
            paint.PathEffect = null;
            paint.Color = SKColors.Black;
            canvas.DrawCircle((float)pick.Point.X, (float)pick.Point.Y, (float)(5.2 / _scale), paint);
            paint.Color = color;
            canvas.DrawCircle((float)pick.Point.X, (float)pick.Point.Y, (float)(3.5 / _scale), paint);
        }
        Picked(ReverseJoin ? _firstEdge : _secondEdge, cyan);
        Picked(ReverseJoin ? _secondEdge : _firstEdge, lime);
    }
}
