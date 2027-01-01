using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Lab;
using Geometry = Cadra.Core.Geometry;
using Page = Cadra.Core.Page;
using SkiaSharp;

namespace Cadra;

public sealed partial class SheetView : FrameworkElement
{
    public Workspace? State { get; set; }
    public ViewOptions View { get; set; } = new();
    public double Zoom { get; set; } = 1;
    public Vector Pan { get; set; }
    public Action? SelectionChanged { get; set; }
    public Action<IReadOnlyDictionary<Guid, Box>>? MoveCells { get; set; }
    public Action<double, double>? MoveCrop { get; set; }
    public Action<Guid?, Guid[]>? DropPhotos { get; set; }
    internal Action<Guid[], SheetPoint, bool>? DropLayers { get; set; }
    public Action<Guid, Guid>? Exchange { get; set; }
    public Action? EditPlacement { get; set; }
    public Action? ViewChanged { get; set; }
    public Func<Page, Cell, Photo, ResolvedDevelopment?>? Recipe { get; set; }
    public Action<string>? RenderError { get; set; }
    private WriteableBitmap? _frame;
    private Box _sheet;
    private double _scale;
    private Point? _start;
    private Vector _panStart;
    private bool _panning;
    private bool _resizing;
    private bool _cropping;
    private Guid? _swapFrom;
    private Dictionary<Guid, Box>? _startCells;
    private Dictionary<Guid, Box>? _drag;
    private readonly record struct ImageKey(string Path, int Orientation, int Size, string Recipe, PhotoCutout? Cutout);
    private readonly Dictionary<ImageKey, (SKBitmap? Image, long Used)> _cache = [];
    private readonly Dictionary<ImageKey, CancellationTokenSource> _pending = [];
    private readonly HashSet<ImageKey> _requested = [];
    private readonly SemaphoreSlim _decode = new(3);
    private long _clock;
    private long _bytes;
    private readonly List<(Box Box, int Page)> _overview = [];

    public SheetView()
    {
        AllowDrop = true;
        ToolTip = "Glisser pour déplacer · poignée pour redimensionner · Alt+glisser pour recadrer · Maj+glisser pour échanger";
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (State is null || ActualWidth < 10 || ActualHeight < 10) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = Math.Max(1, (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
        if (_frame is null || _frame.PixelWidth != width || _frame.PixelHeight != height)
            _frame = new WriteableBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32, null);
        _frame.Lock();
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul),
                _frame.BackBuffer, _frame.BackBufferStride);
            var canvas = surface.Canvas;
            canvas.Clear(SKColor.Parse("#222222"));
            canvas.Scale((float)dpi.DpiScaleX, (float)dpi.DpiScaleY);
            _requested.Clear();
            if (View.MultiPage) DrawOverview(canvas);
            else DrawPage(canvas);
            foreach (var pair in _pending.ToArray())
                if (!_requested.Contains(pair.Key)) pair.Value.Cancel();
            canvas.Flush();
            _frame.AddDirtyRect(new Int32Rect(0, 0, width, height));
        }
        finally { _frame.Unlock(); }
        drawing.DrawImage(_frame, new Rect(0, 0, ActualWidth, ActualHeight));
    }

    private void DrawPage(SKCanvas canvas)
    {
        var vm = State!;
        var page = vm.Page;
        var margin = View.Rulers && !View.Clean ? 45 : 31;
        _scale = Math.Max(.01, Math.Min((ActualWidth - margin * 2) / page.Paper.Width,
            (ActualHeight - margin * 2) / page.Paper.Height)) * Zoom;
        var w = _scale * page.Paper.Width;
        var h = _scale * page.Paper.Height;
        _sheet = new((ActualWidth - w) / 2 + Pan.X, (ActualHeight - h) / 2 + Pan.Y, w, h);
        using var shadow = new SKPaint { Color = new SKColor(10, 10, 10, 185) };
        canvas.DrawRect((float)_sheet.X + 2, (float)_sheet.Y + 4, (float)w, (float)h, shadow);
        canvas.Save();
        canvas.Translate((float)_sheet.X, (float)_sheet.Y);
        canvas.Scale((float)_scale);
        PageRenderer.Draw(canvas, page, vm.Photos, GetImage, _scale, View, vm.Cells,
            (cell, photo) => Recipe?.Invoke(page, cell, photo), _resizing && _dragBlocked ? null : _drag);
        if (!View.Clean) DrawCompositionGuides(canvas);
        canvas.Restore();
        if (View.Rulers && !View.Clean) DrawRulers(canvas, page.Paper);
    }

    private void DrawOverview(SKCanvas canvas)
    {
        _overview.Clear();
        var vm = State!;
        var count = vm.Project.Pages.Length;
        var columns = Math.Clamp((int)(ActualWidth / 170), 1, 10);
        var spacing = 16d;
        var tile = (ActualWidth - spacing * (columns + 1)) / columns;
        var tileH = Math.Clamp(tile * 1.12, 120, 240);
        var shown = Math.Max(1, (int)((ActualHeight - spacing) / (tileH + spacing))) * columns;
        var first = vm.Index / shown * shown;
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var font = new SKFont(SKTypeface.Default, 12);
        for (var i = first; i < Math.Min(first + shown, count); i++)
        {
            var page = vm.Project.Pages[i];
            var n = i - first;
            var view = new Box(spacing + n % columns * (tile + spacing), spacing + n / columns * (tileH + spacing), tile, tileH - 21);
            var b = view.Fit(page.Paper.Bounds.Aspect);
            var scale = b.W / page.Paper.Width;
            canvas.Save();
            canvas.Translate((float)b.X, (float)b.Y);
            canvas.Scale((float)scale);
            PageRenderer.Draw(canvas, page, vm.Photos, GetImage, scale, new(Clean: true), develop: (cell, photo) => Recipe?.Invoke(page, cell, photo));
            canvas.Restore();
            paint.Color = i == vm.Index ? SKColors.White : SKColors.Silver;
            canvas.DrawText((i + 1).ToString(), (float)b.CenterX, (float)(view.Bottom + 17), SKTextAlign.Center, font, paint);
            _overview.Add((b, i));
        }
    }

    private void DrawRulers(SKCanvas c, Paper paper)
    {
        using var paint = new SKPaint { IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 10);
        paint.Color = SKColor.Parse("#151515");
        c.DrawRect(0, 0, (float)ActualWidth, 22, paint);
        c.DrawRect(0, 0, 22, (float)ActualHeight, paint);
        paint.Color = SKColor.Parse("#A8A8A8");
        var step = _scale >= 2 ? 5 : _scale >= .9 ? 10 : 25;
        for (var i = 0; i <= paper.Width; i += step)
        {
            var x = (float)(_sheet.X + i * _scale);
            if (x < 22 || x > ActualWidth) continue;
            var major = i % (step * 2) == 0;
            c.DrawLine(x, major ? 15 : 18, x, 22, paint);
            if (major) c.DrawText(i.ToString(), x + 2, 12, SKTextAlign.Left, font, paint);
        }
        for (var i = 0; i <= paper.Height; i += step)
        {
            var y = (float)(_sheet.Y + i * _scale);
            if (y < 22 || y > ActualHeight) continue;
            var major = i % (step * 2) == 0;
            c.DrawLine(major ? 16 : 19, y, 22, y, paint);
            if (major) c.DrawText(i.ToString(), 14, y - 2, SKTextAlign.Right, font, paint);
        }
    }

    private SKBitmap? GetImage(Photo photo, int edge, ResolvedDevelopment? recipe)
    {
        var size = edge <= 224 ? 224 : edge <= 720 ? 720 : 1440;
        var key = new ImageKey(photo.Path, photo.Orientation, size, recipe?.Key ?? "", photo.Cutout);
        _requested.Add(key);
        if (_cache.TryGetValue(key, out var found))
        {
            _cache[key] = (found.Image, ++_clock);
            return found.Image;
        }
        if (!_pending.ContainsKey(key))
        {
            var job = new CancellationTokenSource();
            _pending.Add(key, job);
            _ = Decode(key, photo, recipe, job);
        }
        return _cache.GetValueOrDefault(key with { Size = 224 }).Image ??
            (photo.Cutout is null ? _cache.GetValueOrDefault(key with { Recipe = "" }).Image : null);
    }

    private async Task Decode(ImageKey key, Photo photo, ResolvedDevelopment? recipe, CancellationTokenSource job)
    {
        var acquired = false;
        var cancellation = job.Token;
        try
        {
            await _decode.WaitAsync(cancellation);
            acquired = true;
            var (bitmap, error) = await Task.Run(() =>
            {
                try { return (DevelopEngine.Render(photo, key.Size, recipe, cancellation), (string?)null); }
                catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException)) { return ((SKBitmap?)null, e.Message); }
            });
            if (cancellation.IsCancellationRequested) { bitmap?.Dispose(); return; }
            if (error is not null && File.Exists(photo.Path)) RenderError?.Invoke($"{photo.Name} · {error}");
            _cache[key] = (bitmap, ++_clock);
            if (bitmap is not null) _bytes += bitmap.ByteCount;
            while (_bytes > 170_000_000 || _cache.Count > 1800)
            {
                var oldest = _cache.MinBy(e => e.Value.Used);
                _cache.Remove(oldest.Key);
                if (oldest.Value.Image is not { } image) continue;
                _bytes -= image.ByteCount;
                image.Dispose();
            }
            InvalidateVisual();
        }
        catch (OperationCanceledException) { }
        finally
        {
            _pending.Remove(key);
            if (acquired) _decode.Release();
            job.Dispose();
            if (cancellation.IsCancellationRequested) InvalidateVisual();
        }
    }

    private Point Mm(Point p) => new((p.X - _sheet.X) / _scale, (p.Y - _sheet.Y) / _scale);
    private Cell? Hit(Point p, bool allowClean = false, bool frame = false)
    {
        if (State is null || _scale <= 0 || View.MultiPage || View.Clean && !allowClean) return null;
        var q = Mm(p);
        return HitLayer(new(q.X, q.Y), frame);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (State is null) return;
        Focus();
        var point = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Right && !View.Clean && !View.MultiPage && !InspectingEdges &&
            Hit(point) is { } target && !State.Cells.Contains(target.Id))
        {
            State.Cells.Clear();
            State.Cells.UnionWith(Geometry.GroupMembers(State.Page, target));
            SelectionChanged?.Invoke();
            return;
        }
        if (e.ChangedButton == MouseButton.Middle)
        {
            _panning = true;
            _start = point;
            _panStart = Pan;
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        _lastSnap = null;
        if (View.MultiPage)
        {
            foreach (var (box, page) in _overview)
                if (box.Contains(point.X, point.Y)) { State.SelectPage(page); View = View with { MultiPage = false }; ViewChanged?.Invoke(); break; }
            return;
        }
        if (View.Clean)
        {
            if (e.ClickCount == 2 && Hit(point, allowClean: true) is { } visible &&
                State.Page.Placements.GetValueOrDefault(visible.Id)?.PhotoId.HasValue == true)
            {
                State.Cells.Clear();
                State.Cells.Add(visible.Id);
                EditPlacement?.Invoke();
            }
            return;
        }
        if (InspectingEdges && _scale > 0)
        {
            var p = Mm(point);
            SelectEdge(new(p.X, p.Y));
            e.Handled = true;
            return;
        }
        var hit = Hit(point);
        var multi = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (!multi && (hit is null || !State.Cells.Contains(hit.Id))) State.Cells.Clear();
        if (hit is not null)
        {
            var ids = Geometry.GroupMembers(State.Page, hit);
            if (multi && State.Cells.Contains(hit.Id)) State.Cells.ExceptWith(ids);
            else State.Cells.UnionWith(ids);
        }
        SelectionChanged?.Invoke();
        if (hit is null) return;
        if (e.ClickCount == 2) { EditPlacement?.Invoke(); return; }
        if (!State.Cells.Contains(hit.Id) || hit.Region.Locked || State.Page.Placements.GetValueOrDefault(hit.Id)?.Locked == true) return;
        _start = point;
        _dragAnchor = hit.Id;
        var mm = Mm(point);
        _resizing = Math.Abs(mm.X - hit.Bounds.Right) * _scale < 11 &&
            Math.Abs(mm.Y - hit.Bounds.Bottom) * _scale < 11;
        _cropping = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        _swapFrom = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? hit.Id : null;
        _startCells = Geometry.Cells(State.Page).Where(c => !c.Region.Locked && State.Page.Placements.GetValueOrDefault(c.Id)?.Locked != true && State.Cells.Contains(c.Id) &&
            (!_resizing || c.Id == hit.Id)).ToDictionary(c => c.Id, c => c.Bounds);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_start is not { } origin) { HoverEdge(e.GetPosition(this)); return; }
        var delta = e.GetPosition(this) - origin;
        if (_panning) { Pan = _panStart + delta; InvalidateVisual(); return; }
        if ((delta.Length < 4 && _drag is null) || _startCells is null || _cropping || _swapFrom.HasValue) return;
        double Snap(double n) => View.Snap ? Math.Round(n / View.GridStep) * View.GridStep : n;
        if (!_resizing)
            _drag = DragLayers(new(delta.X / _scale, delta.Y / _scale), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        else
        {
            _drag = _startCells.ToDictionary(pair => pair.Key, pair =>
            {
                var b = pair.Value;
                return b with { W = Math.Max(1, Snap(b.Right + delta.X / _scale) - b.X), H = Math.Max(1, Snap(b.Bottom + delta.Y / _scale) - b.Y) };
            });
            var page = State!.Page;
            var limit = page.Paper.Bounds.Inset(Insets.All(-page.Bleed));
            var layout = Scene();
            _dragBlocked = layout.Where(c => _drag.ContainsKey(c.Id)).Any(cell =>
            {
                var size = cell with { Bounds = _drag[cell.Id] };
                return !limit.Contains(size.Bounds) || !size.Outer.Contains(size.Inner) ||
                    size.Style.Border * 2 > Math.Min(size.Outer.W, size.Outer.H) ||
                    !page.AllowOverlap && layout.Any(c => c.Id != cell.Id && c.Bounds.Overlaps(size.Bounds));
            });
        }
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_start is not { } origin) return;
        var here = e.GetPosition(this);
        var delta = here - origin;
        var change = _drag;
        var swap = _swapFrom;
        var cropping = _cropping;
        var resizing = _resizing;
        var possible = !_dragBlocked;
        var prior = State?.Page;
        var guides = (Edge: _contact, X: _axisX, Y: _axisY);
        ClearGesture();
        ReleaseMouseCapture();
        if (change is not null && possible)
        {
            MoveCells?.Invoke(change);
            if (State is { } vm && !ReferenceEquals(prior, vm.Page) && guides != (null, null, null))
                _lastSnap = new(vm.Page, guides.Edge, guides.X, guides.Y);
        }
        else if (change is not null) CompositionNotice?.Invoke(resizing ? "Les dimensions dépassent le cadre ou la surface disponible."
            : "Déplacement impossible ici. Activez Superposition pour recouvrir une autre zone.");
        else if (swap is { } from && Hit(here) is { } target && from != target.Id) Exchange?.Invoke(from, target.Id);
        else if (cropping && delta.Length > 4) MoveCrop?.Invoke(delta.X / _scale, delta.Y / _scale);
        InvalidateVisual();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { ClearGesture(); InvalidateVisual(); }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hover = null;
        InvalidateVisual();
    }

    private void ClearGesture()
    {
        _start = null;
        _panning = false;
        _resizing = false;
        _swapFrom = null;
        _startCells = null;
        _drag = null;
        _cropping = false;
        _dragAnchor = null;
        _dragBlocked = false;
        _contact = null;
        _axisX = _axisY = null;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (View.MultiPage) State?.SelectPage((State?.Index ?? 0) - Math.Sign(e.Delta));
        else { Zoom = Math.Clamp(Zoom * (e.Delta > 0 ? 1.18 : 1 / 1.18), .25, 8); ViewChanged?.Invoke(); }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("CADRA.Photos")) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        if (e.Data.GetData("CADRA.Photos") is not Guid[] ids) return;
        var point = e.GetPosition(this);
        var target = Hit(point, frame: true);
        var overlap = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey);
        if (State is not null && _scale > 0 && !View.MultiPage && !View.Clean && (overlap || target is null))
        {
            var mm = Mm(point);
            if (State.Page.Paper.Bounds.Contains(mm.X, mm.Y)) DropLayers?.Invoke(ids, new(mm.X, mm.Y), overlap);
        }
        else DropPhotos?.Invoke(target?.Id, ids);
        e.Handled = true;
    }
}
