using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Preparation;
using SkiaSharp;

namespace Cadra.Lab;

internal sealed class ArtworkSurface(SKBitmap image, ImmutableArray<ArtMark> marks, double angle, PhotoCutout? cutout) : FrameworkElement, IDisposable
{
    public ImmutableArray<ArtMark> Marks { get; private set; } = marks;
    public Func<ArtMark?>? Tool { get; set; }
    public Action<Exception>? Error { get; set; }
    public Box? Selection { get; set; }
    private readonly Stack<ImmutableArray<ArtMark>> _undo = new(), _redo = new();
    private ArtMark? _tool;
    private readonly List<ArtPoint> _points = [];
    private ArtPoint? _selectionStart, _selectionEnd;
    private ArtPoint? _cloneSample;
    private bool _selecting;
    private BitmapSource? _preview;
    private readonly SKImage _source = SKImage.FromBitmap(image);
    private readonly Box _crop = cutout?.Crop ?? PhotoCutout.Unit;
    private readonly SKPath? _mask = cutout is { Masks.IsEmpty: false } ? CutoutRenderer.Combine(cutout.Masks, PhotoCutout.Unit) : null;
    private bool _invalid = true;
    private Rect ImageRect
    {
        get
        {
            var (sin, cos) = Math.SinCos(angle * Math.PI / 180);
            var w = image.Width * _crop.W;
            var h = image.Height * _crop.H;
            var scale = Math.Min(Math.Max(1, ActualWidth) / (Math.Abs(cos) * w + Math.Abs(sin) * h),
                Math.Max(1, ActualHeight) / (Math.Abs(sin) * w + Math.Abs(cos) * h));
            var width = w * scale;
            var height = h * scale;
            return new((ActualWidth - width) / 2, (ActualHeight - height) / 2, width, height);
        }
    }
    private RotateTransform Rotation(Rect r, bool inverse = false) => new(inverse ? -angle : angle,
        r.X + r.Width / 2, r.Y + r.Height / 2);

    public void Dispose()
    {
        _mask?.Dispose();
        _source.Dispose();
    }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Clear() { if (!Marks.IsEmpty) Change([]); }
    public void ClearSelection() { Selection = null; InvalidateVisual(); }

    private void Step(Stack<ImmutableArray<ArtMark>> from, Stack<ImmutableArray<ArtMark>> to)
    {
        if (!from.TryPop(out var prior)) return;
        to.Push(Marks);
        Marks = prior;
        Redraw();
    }

    private void Change(ImmutableArray<ArtMark> next)
    {
        ArtMark.Check(next);
        _undo.Push(Marks);
        _redo.Clear();
        Marks = next;
        Redraw();
    }

    private void Redraw()
    {
        _invalid = true;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var rect = ImageRect;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.PushTransform(Rotation(rect));
        if (_invalid)
        {
            using var bitmap = new SKBitmap(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawImage(_source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
                var all = _tool is { } tool && _points.Count > 0 ? Marks.Add(tool with { Points = [.. _points] }) : Marks;
                CreativeInk.Draw(canvas, bitmap.Width, bitmap.Height, all, _source);
            }
            using var crop = cutout is null ? null : CutoutRenderer.Apply(bitmap, cutout);
            _preview = Imaging.Wpf(crop ?? bitmap);
            _invalid = false;
        }
        dc.DrawImage(_preview, rect);
        if (_cloneSample is { } sample && _tool?.Tool == ArtTool.Clone)
        {
            var point = new Point(rect.X + (sample.X - _crop.X) / _crop.W * rect.Width,
                rect.Y + (sample.Y - _crop.Y) / _crop.H * rect.Height);
            dc.DrawEllipse(null, new Pen(Brushes.White, 1.4), point, 6, 6);
        }
        var selection = _selectionStart is { } a && _selectionEnd is { } b ? SelectionBox(a, b) : Selection;
        if (selection is { Valid: true } clip)
        {
            var position = clip.RelativeTo(_crop).In(new Box(rect.X, rect.Y, rect.Width, rect.Height));
            var border = new Rect(position.X, position.Y, position.W, position.H);
            dc.DrawRectangle(null, new Pen(Brushes.Black, 2), border);
            dc.DrawRectangle(null, new Pen(Brushes.White, 1) { DashStyle = DashStyles.Dash }, border);
        }
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var rect = ImageRect;
        var position = Rotation(rect, inverse: true).Transform(e.GetPosition(this));
        if (!rect.Contains(position)) return;
        if (_mask is not null && !_mask.Contains((float)((position.X - rect.X) / rect.Width), (float)((position.Y - rect.Y) / rect.Height)))
        {
            Error?.Invoke(new InvalidOperationException("Commencez le trait dans la partie visible de la découpe."));
            return;
        }
        try
        {
            Focus();
            _tool = Tool?.Invoke();
            var p = Normalized(e.GetPosition(this));
            _points.Clear();
            if (_tool is { Tool: ArtTool.Clone })
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
                {
                    _cloneSample = p;
                    _tool = null;
                    e.Handled = true;
                    return;
                }
                if (_cloneSample is null) throw new FormatException("Alt+clic sur la photo pour choisir la source du clonage.");
                _tool = _tool with { Sample = _cloneSample };
            }
            if (_tool is { Tool: ArtTool.Text or ArtTool.Stamp or ArtTool.Fill } mark)
            {
                Change(Marks.Add(mark with { Points = [p], Selection = Selection }));
                _tool = null;
            }
            else if (_tool is null)
            {
                _selecting = true;
                _selectionStart = _selectionEnd = p;
                CaptureMouse();
            }
            else
            {
                _tool = _tool with { Selection = Selection };
                _points.Add(p);
                CaptureMouse();
                Redraw();
            }
            e.Handled = true;
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException)
        {
            _tool = null;
            Error?.Invoke(ex);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured) return;
        var point = Normalized(e.GetPosition(this));
        if (_selecting)
        {
            _selectionEnd = point;
            InvalidateVisual();
        }
        else if (_tool is not null && _points.Count > 0 && _points[^1] != point)
        {
            if (_tool.Tool == ArtTool.Gradient && _points.Count == 2 || _points.Count == 400) _points[^1] = point;
            else _points.Add(point);
            Redraw();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        try
        {
            var end = Normalized(e.GetPosition(this));
            if (_selecting && _selectionStart is { } start)
                Selection = SelectionBox(start, end);
            else if (_tool is { } tool && _points.Count != 0)
            {
                if (_points[^1] != end)
                {
                    if (tool.Tool == ArtTool.Gradient && _points.Count == 2 || _points.Count == 400) _points[^1] = end;
                    else _points.Add(end);
                }
                Change(Marks.Add(tool with { Points = [.. _points] }));
            }
        }
        catch (InvalidDataException ex) { Error?.Invoke(ex); }
        finally { ReleaseMouseCapture(); e.Handled = true; }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _selecting = false;
        _selectionStart = _selectionEnd = null;
        _tool = null;
        _points.Clear();
        Redraw();
    }

    private ArtPoint Normalized(Point p)
    {
        var r = ImageRect;
        p = Rotation(r, inverse: true).Transform(p);
        return new(_crop.X + Math.Clamp((p.X - r.X) / r.Width, 0, 1) * _crop.W,
            _crop.Y + Math.Clamp((p.Y - r.Y) / r.Height, 0, 1) * _crop.H);
    }

    private static Box? SelectionBox(ArtPoint a, ArtPoint b)
    {
        var width = Math.Abs(a.X - b.X);
        var height = Math.Abs(a.Y - b.Y);
        return width > .002 && height > .002 ? new Box(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), width, height) : null;
    }
}
