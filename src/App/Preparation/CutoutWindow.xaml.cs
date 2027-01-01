using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Preparation;

public sealed partial class CutoutWindow : Window
{
    private sealed record Choice<T>(string Label, T Value) { public override string ToString() => Label; }
    private readonly record struct Piece(string Name, PhotoCutout Cutout);
    private static readonly Choice<CutoutShape>[] ShapeChoices =
    [
        new("Rectangle", CutoutShape.Rectangle), new("Carré", CutoutShape.Rectangle), new("Rectangle arrondi", CutoutShape.Rounded),
        new("Ellipse", CutoutShape.Ellipse), new("Cercle", CutoutShape.Ellipse), new("Étoile", CutoutShape.Star),
        new("Nuage", CutoutShape.Cloud), new("Grains", CutoutShape.Grains), new("Cœur", CutoutShape.Heart),
        new("Losange", CutoutShape.Diamond), new("Hexagone", CutoutShape.Hexagon), new("Tracé libre", CutoutShape.FreePath)
    ];
    private static readonly Choice<double>[] Ratios =
        [new("Libre", 0), new("1:1 · Carré", 1), new("4:5", .8), new("3:2", 1.5), new("4:3", 4d / 3), new("16:9", 16d / 9), new("A‑série", Math.Sqrt(2))];
    private const int MaxMasks = 48;
    private readonly CutoutCanvas _canvas;
    private readonly SKBitmap _source;
    private readonly Photo _photo;
    private readonly string _presetPath;
    private readonly double _width, _height;
    private readonly DispatcherTimer _preview;
    private bool _sync;
    private PhotoCutout Draft => _canvas.Cutout;
    private int Selected => _canvas.MaskIndex;
    public bool UpdateExisting { get; private set; }
    public IReadOnlyList<(string Name, PhotoCutout Cutout)> Results { get; private set; } = [];

    public CutoutWindow(Window owner, SKBitmap source, Photo photo, string presetPath, double width, double height, bool canUpdate)
    {
        Owner = owner;
        _source = source;
        _photo = photo;
        _presetPath = presetPath;
        _width = width;
        _height = height;
        _canvas = new CutoutCanvas { Source = Imaging.Wpf(source), Turns = photo.Turns,
            Cutout = photo.Cutout ?? PhotoCutout.Full, Focusable = true };
        System.Windows.Automation.AutomationProperties.SetName(_canvas, "Image et poignées de recadrage");
        _canvas.Changed += _ => RefreshControls();
        _preview = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _preview.Tick += (_, _) => { _preview.Stop(); Guard(RenderResult); };
        InitializeComponent();
        Chrome.SetDark(this);
        CanvasHost.Child = _canvas;
        PhotoTitle.Text = photo.Name;
        EntryName.Text = canUpdate ? photo.Name : photo.Name.Length > 108 ? photo.Name[..108] + " · découpe" : photo.Name + " · découpe";
        UpdateButton.Visibility = canUpdate ? Visibility.Visible : Visibility.Collapsed;
        Shapes.ItemsSource = ShapeChoices;
        Shapes.SelectedIndex = 0;
        Operation.ItemsSource = new[] { "Ajouter à la silhouette", "Soustraire de la silhouette", "Garder l’intersection" };
        RatioChoice.ItemsSource = Ratios;
        RatioChoice.SelectedIndex = 0;
        RefreshControls();
        Status.Text = "Glisse les poignées pour recadrer ou trace un nouveau rectangle.";
        Closed += (_, _) => _preview.Stop();
    }

    private void Change(PhotoCutout value, int mask = -1)
    {
        value.Check();
        _canvas.Cutout = value;
        _canvas.MaskIndex = mask;
        _canvas.Trace = false;
        RefreshControls();
    }

    private void RefreshControls()
    {
        _sync = true;
        try
        {
            var masks = Draft.Masks;
            Masks.ItemsSource = masks.Select((m, i) => $"{i + 1} · {ShapeChoices.First(c => c.Value == m.Shape).Label}").ToArray();
            Masks.SelectedIndex = Selected;
            var mask = Selected < 0 ? null : masks[Selected];
            Operation.IsEnabled = Selected > 0;
            Operation.SelectedIndex = mask is null ? -1 : (int)mask.Operation;
            var box = mask?.Bounds ?? Draft.Crop;
            X.Text = Format(box.X * 100); Y.Text = Format(box.Y * 100); W.Text = Format(box.W * 100); H.Text = Format(box.H * 100);
            ShapeFields.Visibility = mask is null ? Visibility.Collapsed : Visibility.Visible;
            Angle.Text = Format(mask?.Angle ?? 0);
            Detail.Text = Format(mask?.Detail ?? 5);
            Roundness.Text = Format((mask?.Roundness ?? .4) * 100);
            var w = Math.Max(1, Math.Round(_width * Draft.Crop.W));
            var h = Math.Max(1, Math.Round(_height * Draft.Crop.H));
            if (_photo.Turns % 2 != 0) (w, h) = (h, w);
            Dimensions.Text = $"{w:0} × {h:0} px";
            ClearTiles.Visibility = Draft.Tiles is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            _canvas.InvalidateVisual();
        }
        finally { _sync = false; }
        _preview.Stop();
        _preview.Start();
    }

    private void RenderResult()
    {
        using var cut = CutoutRenderer.Apply(_source, Draft);
        ResultImage.Source = Display(cut, _photo.Turns);
    }

    internal static System.Windows.Media.Imaging.BitmapSource Display(SKBitmap bitmap, int turns)
    {
        var source = Imaging.Wpf(bitmap);
        if (turns == 0) return source;
        var result = new System.Windows.Media.Imaging.TransformedBitmap(source, new System.Windows.Media.RotateTransform(turns * 90d));
        result.Freeze();
        return result;
    }

    private void AutoClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var crop = AutoCrop.Detect(_source, sender is Button { Tag: "screen" });
        if (crop == PhotoCutout.Unit) { Status.Text = "Aucune bordure nette détectée. Ajuste les poignées si nécessaire."; return; }
        Change(Draft with { Crop = FitRatio(crop) });
        Status.Text = "Zone détectée. Ajuste les poignées avant de l’ajouter si nécessaire.";
    });

    private void CropClick(object sender, RoutedEventArgs e) => Change(Draft);
    private void ResetCropClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        RatioChoice.SelectedIndex = 0;
        Change(Draft with { Crop = PhotoCutout.Unit });
    });

    private void RatioChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sync || RatioChoice.SelectedItem is not Choice<double> choice) return;
        _canvas.Ratio = _photo.Turns % 2 != 0 && choice.Value > 0 ? 1 / choice.Value : choice.Value;
        Guard(() => Change(Draft with { Crop = FitRatio(Draft.Crop) }));
    }

    private Box FitRatio(Box box)
    {
        if (_canvas.Ratio <= 0) return box;
        var fitted = box.Fit(_canvas.Ratio / (_width / _height));
        if (fitted.W < .001 || fitted.H < .001) throw new FormatException("Ces proportions donnent un cadrage trop petit.");
        return fitted;
    }

    private void MaskChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync) Change(Draft, Masks.SelectedIndex);
    }

    private void AddMaskClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (Draft.Masks.Length >= MaxMasks) throw new FormatException("La découpe accepte jusqu’à 48 masques.");
        if (Shapes.SelectedItem is not Choice<CutoutShape> shape) return;
        if (shape.Value == CutoutShape.FreePath)
        {
            Change(Draft);
            _canvas.Trace = true;
            _canvas.InvalidateVisual();
            Status.Text = "Trace un contour fermé sur l’image, puis relâche le bouton.";
            return;
        }
        var bounds = new Box(.06, .06, .88, .88);
        if (shape.Label is "Carré" or "Cercle")
            bounds = bounds.Fit(_height * Draft.Crop.H / (_width * Draft.Crop.W));
        if (bounds.W < .01 || bounds.H < .01) throw new FormatException("Élargis le recadrage pour y inscrire cette forme.");
        Change(Draft with { Masks = Draft.Masks.Add(new CutoutMask(shape.Value, bounds)) }, Draft.Masks.Length);
        Status.Text = "Déplace ou redimensionne le masque dans l’image.";
    });

    private void RemoveMaskClick(object sender, RoutedEventArgs e)
    {
        if (Selected < 0) return;
        ApplyMasks(Draft.Masks.RemoveAt(Selected), Math.Min(Selected, Draft.Masks.Length - 2));
    }

    private void DuplicateMaskClick(object sender, RoutedEventArgs e)
    {
        if (Selected < 0 || Draft.Masks.Length >= MaxMasks) return;
        var original = Draft.Masks[Selected];
        var b = original.Bounds;
        var there = b with { X = Math.Clamp(b.X + .035, 0, 1 - b.W), Y = Math.Clamp(b.Y + .035, 0, 1 - b.H) };
        ApplyMasks(Draft.Masks.Insert(Selected + 1, original with { Bounds = there }), Selected + 1);
    }

    private void MoveMaskClick(object sender, RoutedEventArgs e)
    {
        if (Selected < 0 || sender is not Button { Tag: string step }) return;
        var index = Selected + int.Parse(step, CultureInfo.InvariantCulture);
        if (index < 0 || index >= Draft.Masks.Length) return;
        var mask = Draft.Masks[Selected];
        ApplyMasks(Draft.Masks.RemoveAt(Selected).Insert(index, mask), index);
    }

    private void ApplyMasks(ImmutableArray<CutoutMask> masks, int index)
    {
        if (!masks.IsEmpty && masks[0].Operation != CutoutOperation.Add)
            masks = masks.SetItem(0, masks[0] with { Operation = CutoutOperation.Add });
        Change(Draft with { Masks = masks }, index);
    }

    private void OperationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sync || Selected <= 0 || Operation.SelectedIndex < 0) return;
        ApplyMasks(Draft.Masks.SetItem(Selected, Draft.Masks[Selected] with { Operation = (CutoutOperation)Operation.SelectedIndex }), Selected);
    }

    private void ApplyValuesClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var bounds = new Box(Read(X, 0, 100) / 100, Read(Y, 0, 100) / 100, Read(W, .1, 100) / 100, Read(H, .1, 100) / 100);
        if (!PhotoCutout.Unit.Contains(bounds)) throw new FormatException("Le cadre doit tenir entre 0 et 100 %.");
        if (Selected < 0) Change(Draft with { Crop = FitRatio(bounds) });
        else
        {
            var detail = Read(Detail, 3, 12);
            if (detail != Math.Truncate(detail)) throw new FormatException("Le nombre de branches ou de grains doit être entier.");
            ApplyMasks(Draft.Masks.SetItem(Selected, Draft.Masks[Selected] with
            {
                Bounds = bounds, Angle = Read(Angle, -180, 180), Detail = (int)detail, Roundness = Read(Roundness, 15, 85) / 100
            }), Selected);
        }
    });

    private void ClearTilesClick(object sender, RoutedEventArgs e) => Change(Draft with { Tiles = null, Pattern = null });

    private void SplitMasksClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var masks = Draft.Masks.Where(m => m.Operation == CutoutOperation.Add).ToArray();
        if (masks.Length == 0) throw new FormatException("Ajoute au moins un masque à détacher.");
        var title = NameValue();
        if (title.Length > 112) title = title[..112];
        Finish(masks.Select((mask, i) =>
        {
            var cutout = mask.Angle == 0
                ? new PhotoCutout(mask.Bounds.In(Draft.Crop), [mask with { Bounds = PhotoCutout.Unit }])
                : Draft with { Masks = [mask] };
            return new Piece($"{i + 1:00} · {title}", cutout);
        }).ToArray(), false);
    });

    private void AddClick(object sender, RoutedEventArgs e) => Guard(() => Finish([new(NameValue(), Draft)], false));
    private void UpdateClick(object sender, RoutedEventArgs e) => Guard(() => Finish([new(NameValue(), Draft)], true));
    private void Finish(IReadOnlyList<Piece> pieces, bool update)
    {
        foreach (var item in pieces)
        {
            item.Cutout.Check();
            using var area = CutoutRenderer.Combine(item.Cutout.Masks, new Box(0, 0, 1000, 1000));
            if (area is { IsEmpty: true }) throw new FormatException("Les masques ne laissent aucune zone visible.");
        }
        Results = pieces.Select(p => (p.Name, p.Cutout)).ToArray();
        UpdateExisting = update;
        DialogResult = true;
    }

    private void PatternClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var seed = Selected >= 0 ? Draft.Masks[Selected] : Draft.Masks.FirstOrDefault() ??
            new CutoutMask(CutoutShape.Rectangle, new Box(.08, .08, .84, .84));
        var pattern = new PatternWindow(this, _source, Draft, seed, _presetPath, _width / _height, _photo.Turns,
            Selected < 0 ? Draft.Pattern : null);
        if (pattern.ShowDialog() != true || pattern.Recipe is not { } recipe) return;
        if (!pattern.Separate)
        {
            Change(recipe.Combine(Draft, pattern.Pieces) with { Pattern = new(recipe, pattern.Seed) });
            Status.Text = $"{pattern.Pieces.Length} zones générées. Ajoute la découpe pour la retrouver dans Photos.";
            return;
        }
        var title = NameValue();
        if (title.Length > 112) title = title[..112];
        var parts = pattern.Pieces.Select((piece, i) => new Piece($"{i + 1:00} · {title}",
            new PhotoCutout(piece.Source.In(Draft.Crop), [piece.Mask!]))).ToArray();
        Finish(parts, false);
    });

    private string NameValue() => EntryName.Text.Trim() is { Length: > 0 } name ? name : throw new FormatException("Donne un nom à la découpe.");
    private static string Format(double value) => value.ToString("0.###", CultureInfo.CurrentCulture);
    private static double Read(TextBox field, double min, double max) =>
        new NumberField(field, System.Windows.Automation.AutomationProperties.GetName(field)).Value(min, max);

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or IOException or InvalidDataException)
        {
            Status.Text = ex.Message;
        }
    }
}
