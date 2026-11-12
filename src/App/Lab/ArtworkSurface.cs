using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Lab;

internal sealed class ArtworkSurface(BitmapSource image, ImmutableArray<ArtMark> marks, int turns) : FrameworkElement, IDisposable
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
    private BitmapSource? _overlay;
    private SKImage? _cloneSource;
    private bool _invalid = true;
    private bool Sideways => turns % 2 != 0;
    private Rect ImageRect
    {
        get
        {
            var ratio = Sideways ? image.PixelHeight / (double)image.PixelWidth : image.PixelWidth / (double)image.PixelHeight;
            var width = Math.Min(Math.Max(1, ActualWidth), Math.Max(1, ActualHeight) * ratio);
            var height = width / ratio;
            return new((ActualWidth - width) / 2, (ActualHeight - height) / 2, width, height);
        }
    }
    private Rect PhotoRect
    {
        get
        {
            var r = ImageRect;
            return Sideways ? new(r.X + (r.Width - r.Height) / 2, r.Y + (r.Height - r.Width) / 2, r.Height, r.Width) : r;
        }
    }
    private RotateTransform Rotation(Rect r, bool inverse = false) => new(turns * (inverse ? -90 : 90),
        r.X + r.Width / 2, r.Y + r.Height / 2);

    public void Dispose() => _cloneSource?.Dispose();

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
        var rect = PhotoRect;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.PushTransform(Rotation(rect));
        dc.DrawImage(image, rect);
        if (_invalid)
        {
            using var bitmap = new SKBitmap(image.PixelWidth, image.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                var all = _tool is { } tool && _points.Count > 0 ? Marks.Add(tool with { Points = [.. _points] }) : Marks;
                var source = all.Any(m => m.Tool == ArtTool.Clone) ? CloneSource() : null;
                CreativeInk.Draw(canvas, bitmap.Width, bitmap.Height, all, source);
            }
            _overlay = Imaging.Wpf(bitmap);
            _invalid = false;
        }
        dc.DrawImage(_overlay, rect);
        if (_cloneSample is { } sample && _tool?.Tool == ArtTool.Clone)
        {
            var point = new Point(rect.X + sample.X * rect.Width, rect.Y + sample.Y * rect.Height);
            dc.DrawEllipse(null, new Pen(Brushes.White, 1.4), point, 6, 6);
        }
        var selection = _selectionStart is { } a && _selectionEnd is { } b ? SelectionBox(a, b) : Selection;
        if (selection is { Valid: true } clip)
        {
            var border = new Rect(rect.X + clip.X * rect.Width, rect.Y + clip.Y * rect.Height,
                clip.W * rect.Width, clip.H * rect.Height);
            dc.DrawRectangle(null, new Pen(Brushes.Black, 2), border);
            dc.DrawRectangle(null, new Pen(Brushes.White, 1) { DashStyle = DashStyles.Dash }, border);
        }
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        if (!ImageRect.Contains(position)) return;
        try
        {
            Focus();
            _tool = Tool?.Invoke();
            var p = Normalized(position);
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
        var r = PhotoRect;
        p = Rotation(r, inverse: true).Transform(p);
        return new(Math.Clamp((p.X - r.X) / r.Width, 0, 1), Math.Clamp((p.Y - r.Y) / r.Height, 0, 1));
    }

    private SKImage CloneSource()
    {
        if (_cloneSource is not null) return _cloneSource;
        using var bitmap = new SKBitmap(image.PixelWidth, image.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        image.CopyPixels(Int32Rect.Empty, bitmap.GetPixels(), checked(bitmap.RowBytes * bitmap.Height), bitmap.RowBytes);
        bitmap.NotifyPixelsChanged();
        return _cloneSource = SKImage.FromBitmap(bitmap);
    }

    private static Box? SelectionBox(ArtPoint a, ArtPoint b)
    {
        var width = Math.Abs(a.X - b.X);
        var height = Math.Abs(a.Y - b.Y);
        return width > .002 && height > .002 ? new Box(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), width, height) : null;
    }
}
