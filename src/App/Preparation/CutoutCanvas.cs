using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using MediaGeometry = System.Windows.Media.Geometry;

namespace Cadra.Preparation;

internal sealed class CutoutCanvas : FrameworkElement
{
    public BitmapSource? Source { get; set; }
    public int Turns { get; set; }
    public PhotoCutout Cutout { get; set; } = PhotoCutout.Full;
    public int MaskIndex { get; set; } = -1;
    public double Ratio { get; set; }
    public bool Trace { get; set; }
    public event Action<PhotoCutout>? Changed;

    private readonly List<Point> _trace = [];
    private Point? _start;
    private Box _initial;
    private int _edgeX, _edgeY;
    private bool _moving, _drawing, _changed;
    private const double Minimum = .015;
    private Rect ImageRect
    {
        get
        {
            if (Source is null || ActualWidth <= 40 || ActualHeight <= 40) return Rect.Empty;
            var available = new Box(20, 20, ActualWidth - 40, ActualHeight - 40);
            var ratio = Source.PixelWidth / (double)Source.PixelHeight;
            var rect = available.Fit(Turns % 2 == 0 ? ratio : 1 / ratio);
            return Turns % 2 == 0 ? RectOf(rect) :
                new(rect.CenterX - rect.H / 2, rect.CenterY - rect.W / 2, rect.H, rect.W);
        }
    }

    private Box EditArea => MaskIndex >= 0 ? Cutout.Crop : PhotoCutout.Unit;
    private Box Current => MaskIndex >= 0 ? Cutout.Masks[MaskIndex].Bounds : Cutout.Crop;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(25, 25, 25)), null, new Rect(RenderSize));
        var image = ImageRect;
        if (Source is null || image.IsEmpty) return;
        dc.PushTransform(Rotation(image));
        dc.DrawImage(Source, image);
        var crop = Screen(Cutout.Crop);
        var cropRect = new RectangleGeometry(crop);
        var visible = (MediaGeometry)cropRect;
        try
        {
            using var path = CutoutRenderer.Combine(Cutout.Masks, new Box(crop.X, crop.Y, crop.Width, crop.Height));
            if (path is { IsEmpty: false }) visible = MediaGeometry.Parse(path.ToSvgPathData());
            else if (path is not null) visible = MediaGeometry.Empty;
        }
        catch (InvalidDataException) { }
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(157, 0, 0, 0)), null,
            new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(image), visible));
        dc.DrawRectangle(null, new Pen(Brushes.White, 1) { DashStyle = DashStyles.Dash }, crop);
        if (Cutout.Tiles is { } tiles)
            foreach (var tile in tiles)
                dc.DrawRectangle(null, new Pen(Brushes.DarkGray, 1), Screen(tile.Destination.In(Cutout.Crop)));

        if (MaskIndex >= 0)
        {
            using var outline = CutoutRenderer.Path(Cutout.Masks[MaskIndex], new(crop.X, crop.Y, crop.Width, crop.Height));
            dc.DrawGeometry(null, new Pen(Brushes.Gold, 1.4), MediaGeometry.Parse(outline.ToSvgPathData()));
        }
        var bounds = Screen(Current.In(EditArea));
        var pen = new Pen(Brushes.White, 1);
        dc.DrawRectangle(null, pen, bounds);
        if (!Trace)
            for (var y = -1; y <= 1; y++)
                for (var x = -1; x <= 1; x++)
                {
                    if (x == 0 && y == 0) continue;
                    var point = Handle(bounds, x, y);
                    dc.DrawRectangle(Brushes.Black, pen, new Rect(point.X - 4, point.Y - 4, 8, 8));
                }
        if (_trace.Count > 1)
        {
            var drawing = new StreamGeometry();
            using (var context = drawing.Open())
            {
                context.BeginFigure(_trace[0], false, false);
                context.PolyLineTo(_trace.Skip(1).ToArray(), true, false);
            }
            dc.DrawGeometry(null, new Pen(Brushes.Gold, 2), drawing);
        }
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var image = ImageRect;
        if (image.IsEmpty) return;
        var point = Rotation(image, true).Transform(e.GetPosition(this));
        var edit = Screen(EditArea);
        var bounds = Screen(Current.In(EditArea));
        (_edgeX, _edgeY) = Hit(bounds, point);
        if (!edit.Contains(point) && _edgeX == 0 && _edgeY == 0) return;
        Focus();
        _initial = Current;
        _start = Relative(point, edit);
        _moving = _edgeX == 0 && _edgeY == 0 && bounds.Contains(point) && Current != PhotoCutout.Unit;
        _drawing = !_moving && _edgeX == 0 && _edgeY == 0;
        _trace.Clear();
        if (Trace) _trace.Add(Clamp(point, Screen(Cutout.Crop)));
        _changed = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var image = ImageRect;
        if (image.IsEmpty) return;
        var point = Rotation(image, true).Transform(e.GetPosition(this));
        if (_start is not { } start || !IsMouseCaptured)
        {
            var rect = Screen(Current.In(EditArea));
            var (x, y) = Hit(rect, point);
            Cursor = Trace ? Cursors.Pen : x != 0 && y != 0 ? Cursors.SizeNWSE : x != 0 ? Cursors.SizeWE :
                y != 0 ? Cursors.SizeNS : rect.Contains(point) && Current != PhotoCutout.Unit ? Cursors.SizeAll : Cursors.Cross;
            return;
        }
        if (Trace)
        {
            var clamped = Clamp(point, Screen(Cutout.Crop));
            if (_trace.Count < 1200 && (_trace[^1] - clamped).Length >= 3) _trace.Add(clamped);
            InvalidateVisual();
            return;
        }
        // The edit region must stay fixed for the entire crop gesture.
        var edit = Screen(EditArea);
        var to = Relative(point, edit);
        var next = Drag(start, to, Ratio > 0 && MaskIndex < 0 ? Ratio / (image.Width / image.Height) : 0);
        if (next == Current) return;
        Cutout = MaskIndex < 0 ? Cutout with { Crop = next } :
            Cutout with { Masks = Cutout.Masks.SetItem(MaskIndex, Cutout.Masks[MaskIndex] with { Bounds = next }) };
        _changed = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        var traced = Trace ? TracedMask() : null;
        if (traced is not null)
        {
            Cutout = Cutout with { Masks = Cutout.Masks.Add(traced) };
            MaskIndex = Cutout.Masks.Length - 1;
            Trace = false;
        }
        var change = _changed || traced is not null;
        ReleaseMouseCapture();
        if (change) Changed?.Invoke(Cutout);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _start = null;
        _trace.Clear();
        InvalidateVisual();
    }

    private Box Drag(Point start, Point to, double ratio)
    {
        if (_moving)
            return _initial with { X = Math.Clamp(_initial.X + to.X - start.X, 0, 1 - _initial.W),
                Y = Math.Clamp(_initial.Y + to.Y - start.Y, 0, 1 - _initial.H) };
        var l = _initial.X;
        var r = _initial.Right;
        var t = _initial.Y;
        var b = _initial.Bottom;
        if (_drawing)
        {
            if (Math.Abs(to.X - start.X) < Minimum || Math.Abs(to.Y - start.Y) < Minimum) return Current;
            l = Math.Min(start.X, to.X); r = Math.Max(start.X, to.X);
            t = Math.Min(start.Y, to.Y); b = Math.Max(start.Y, to.Y);
        }
        else
        {
            if (_edgeX == -1) l = Math.Clamp(to.X, 0, r - Math.Min(Minimum, _initial.W));
            if (_edgeX == 1) r = Math.Clamp(to.X, l + Math.Min(Minimum, _initial.W), 1);
            if (_edgeY == -1) t = Math.Clamp(to.Y, 0, b - Math.Min(Minimum, _initial.H));
            if (_edgeY == 1) b = Math.Clamp(to.Y, t + Math.Min(Minimum, _initial.H), 1);
        }
        var bounds = new Box(l, t, r - l, b - t);
        if (ratio <= 0) return bounds;
        var fitted = bounds.Fit(ratio);
        var x = (_drawing ? to.X < start.X : _edgeX < 0) ? r - fitted.W : _edgeX == 0 && !_drawing ? fitted.X : l;
        var y = (_drawing ? to.Y < start.Y : _edgeY < 0) ? b - fitted.H : _edgeY == 0 && !_drawing ? fitted.Y : t;
        return fitted.W >= .001 && fitted.H >= .001 ? fitted with { X = x, Y = y } : Current;
    }

    private CutoutMask? TracedMask()
    {
        if (_trace.Count < 3 || Cutout.Masks.Length >= 48) return null;
        var area = Screen(Cutout.Crop);
        var list = _trace.Select(p => Relative(p, area)).ToArray();
        var x = list.Min(p => p.X); var y = list.Min(p => p.Y);
        var w = list.Max(p => p.X) - x; var h = list.Max(p => p.Y) - y;
        if (w < .012 || h < .012) return null;
        var count = Math.Min(96, list.Length);
        var points = ImmutableArray.CreateBuilder<CutoutVertex>(count);
        for (var i = 0; i < count; i++)
        {
            var p = list[(int)Math.Round(i * (list.Length - 1d) / (count - 1))];
            points.Add(new(Math.Clamp((p.X - x) / w, 0, 1), Math.Clamp((p.Y - y) / h, 0, 1)));
        }
        return new(CutoutShape.FreePath, new Box(x, y, w, h), Vertices: points.MoveToImmutable());
    }

    private static Point Clamp(Point p, Rect r) => new(Math.Clamp(p.X, r.Left, r.Right), Math.Clamp(p.Y, r.Top, r.Bottom));
    private static Point Relative(Point p, Rect r)
    {
        p = Clamp(p, r);
        return new((p.X - r.X) / r.Width, (p.Y - r.Y) / r.Height);
    }
    private static (int X, int Y) Hit(Rect rect, Point point)
    {
        for (var y = -1; y <= 1; y++)
            for (var x = -1; x <= 1; x++)
                if ((x != 0 || y != 0) && (Handle(rect, x, y) - point).Length <= 11) return (x, y);
        return (0, 0);
    }
    private static Point Handle(Rect r, int x, int y) => new(r.X + r.Width * (x + 1) / 2, r.Y + r.Height * (y + 1) / 2);
    private RotateTransform Rotation(Rect r, bool inverse = false) => new(Turns * (inverse ? -90 : 90),
        r.X + r.Width / 2, r.Y + r.Height / 2);
    private Rect Screen(Box b)
    {
        var r = ImageRect;
        return RectOf(b.In(new(r.X, r.Y, r.Width, r.Height)));
    }
    private static Rect RectOf(Box b) => new(b.X, b.Y, b.W, b.H);
}
