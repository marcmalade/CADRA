using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cadra.Core;
using Cadra.Lab;
using SkiaSharp;
using Page = Cadra.Core.Page;
using Geometry = Cadra.Core.Geometry;
using Grid = System.Windows.Controls.Grid;

namespace Cadra;

public partial class MainWindow
{
    private bool _inLab;
    private int _compareMode;
    private double _comparePosition = .5;
    private bool _compareSwapped;
    private DevelopTarget? _labAnchor;
    private DevelopScope _developScope;
    private (Guid Origin, Guid? Version)? _photoEdition;
    private DevelopSettings? _draft;
    private DevelopTarget? _draftTarget;
    private string _draftLabel = "";
    private bool _sliderHeld, _buildingDev, _holdOriginal;
    private readonly DispatcherTimer _draftTimer = new() { Interval = TimeSpan.FromMilliseconds(170) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private readonly Dictionary<(Guid Page, Guid Cell, Guid Photo), ResolvedDevelopment> _resolvedCells = [];
    private CancellationTokenSource? _previewCancel;
    private (string Path, int Orientation, LinearImage Input)? _previewSource;
    private (string Path, int Orientation, double Angle, PhotoCutout? Cutout, string Key, string? Proof, DevelopSettings? Compared)? _lastPreview;
    private DevelopSettings? _compareVariant;
    private BitmapSource? _originalPixels, _comparisonPixels;
    private ImageAnalysis? _lastAnalysis;
    private LabHistogram? _histogram;
    private bool _labSeeded;
    private LutLibrary LutLibrary => new(_data);

    private void InitLab()
    {
        CompareChanged(this, new RoutedEventArgs());
        _draftTimer.Tick += (_, _) => { if (!_sliderHeld) Safely(CommitDraft); };
        _previewTimer.Tick += async (_, _) =>
        {
            _previewTimer.Stop();
            await RenderLabPreview();
        };
    }

    private ResolvedDevelopment ResolveCell(Page page, Cell cell, Photo photo)
    {
        var key = (page.Id, cell.Id, photo.Id);
        if (_resolvedCells.TryGetValue(key, out var value)) return value;
        return _resolvedCells[key] = Development.Resolve(_vm.Project, photo, page, cell, _draftTarget, _draft);
    }

    private void OpenDevelopment(bool enlarged, Guid? source = null)
    {
        CommitDraft();
        if (enlarged && _inLab && source is null && TryAnchor(out _, out _, out _))
        {
            _panel = "Dev";
            if (!_prefs.Inspector) SetInspector(true);
            Refresh();
            return;
        }
        var wasInLab = _inLab;
        var page = _vm.Page;
        var chosen = !_showPhotos && source is null ? Selection().FirstOrDefault(c =>
            page.Placements.GetValueOrDefault(c.Id)?.PhotoId.HasValue == true) : null;
        if (chosen is not null && page.Placements[chosen.Id].PhotoId is { } placed)
            _labAnchor = new(DevelopScope.Occurrence, placed, page.Id, chosen.Id, chosen.Region.Group);
        else if ((source.HasValue ? _vm.Photos.GetValueOrDefault(source.Value) : SelectedPhotos().FirstOrDefault()) is { } photo)
            _labAnchor = new(DevelopScope.Source, photo.Id);
        else if (!TryAnchor(out _, out _, out _) && _vm.Project.Photos.FirstOrDefault() is { } first)
            _labAnchor = new(DevelopScope.Source, first.Id);

        if (!enlarged && _labAnchor is null)
        {
            if (_vm.Cells.Count > 0) PlacementDialog();
            else Notice("Sélectionnez une photo à développer");
            return;
        }
        _developScope = _labAnchor?.Scope ?? DevelopScope.Source;
        if (!wasInLab || source.HasValue)
            _photoEdition = enlarged && _labAnchor is { Scope: DevelopScope.Source } anchor ? (anchor.PhotoId, null) : null;
        _compareVariant = null;
        _panel = "Dev";
        _inLab = enlarged || _inLab;
        if (_inLab && _inPrint) { _fromPrint = true; _inPrint = false; }
        if (!_prefs.Inspector) SetInspector(true);
        Refresh();
    }

    private bool TryAnchor(out Photo photo, out Page? page, out Cell? cell)
    {
        page = null;
        cell = null;
        photo = null!;
        if (_labAnchor is not { } a) return false;
        if (_inLab && _photoEdition is { Version: { } id } && _vm.Photos.TryGetValue(id, out var version))
        {
            photo = version;
            return true;
        }
        if (!_vm.Photos.TryGetValue(a.PhotoId, out var found)) return false;
        photo = found;
        if (a.PageId != Guid.Empty)
        {
            page = _vm.Project.Pages.FirstOrDefault(x => x.Id == a.PageId);
            if (page is not null && page.Placements.GetValueOrDefault(a.CellId)?.PhotoId == a.PhotoId)
                cell = Geometry.Cells(page).FirstOrDefault(c => c.Id == a.CellId);
        }
        return true;
    }

    private DevelopTarget Target()
    {
        if (!TryAnchor(out var photo, out var page, out var cell))
            throw new InvalidOperationException("Sélectionnez une photo à développer.");
        if ((_developScope == DevelopScope.Occurrence && cell is null) || (_developScope == DevelopScope.Group && cell?.Region.Group is null))
            _developScope = DevelopScope.Source;
        return new(_developScope, photo.Id, page?.Id ?? Guid.Empty, cell?.Id ?? Guid.Empty, cell?.Region.Group);
    }

    private DevelopTarget EnsureTarget()
    {
        if (_panel != "Dev" || !TryAnchor(out _, out _, out _)) OpenDevelopment(false);
        return Target();
    }

    private DevelopState CurrentState(DevelopTarget target) => Development.Get(_vm.Project, target) ?? DevelopState.New;
    private DevelopSettings Settings(DevelopTarget target) => _draftTarget == target && _draft is not null ? _draft : CurrentState(target).Settings;

    private void SetDevelopment(Func<DevelopSettings, DevelopSettings> edit, string label)
    {
        CommitDraft();
        var target = EnsureTarget();
        var state = CurrentState(target);
        var next = state.Change(edit(state.Settings), label);
        if (ReferenceEquals(next, state)) return;
        ChangePhotoEdits(Development.Set(_vm.Project, target, next));
        Notice(label);
    }

    private void QueueDraft(DevelopTarget t, Func<DevelopSettings, DevelopSettings> edit, string label)
    {
        if (_buildingDev) return;
        if (_draftTarget is { } prior && prior != t) CommitDraft();
        var next = edit(Settings(t));
        next.Check();
        _draft = next;
        _draftTarget = t;
        _draftLabel = label;
        UndoButton.IsEnabled = true;
        RedoButton.IsEnabled = false;
        _resolvedCells.Clear();
        Sheet.InvalidateVisual();
        RefreshLabPreview();
        _draftTimer.Stop();
        _draftTimer.Start();
    }

    private void CommitDraft()
    {
        if (_draft is not { } settings || _draftTarget is not { } target) return;
        _draftTimer.Stop();
        _sliderHeld = false;
        _draft = null;
        _draftTarget = null;
        _resolvedCells.Clear();
        var state = CurrentState(target);
        var next = state.Change(settings, _draftLabel);
        if (!ReferenceEquals(state, next)) ChangePhotoEdits(Development.Set(_vm.Project, target, next));
    }

    private async Task<bool> LabAction(string action)
    {
        switch (action)
        {
            case "lab": OpenDevelopment(true); break;
            case "compareAfter": SetCompareMode(0); break;
            case "compareSide": SetCompareMode(1); break;
            case "compareSplit": SetCompareMode(2); break;
            case "compareSwap": _compareSwapped = !_compareSwapped; CompareChanged(this, new RoutedEventArgs()); break;
            case "developHere": OpenDevelopment(false); break;
            case "autoNatural": await ApplyAuto(AutoMode.Natural, true, [EnsureTarget()]); break;
            case "autoOptions": await AutoDialog(); break;
            case "lutLibrary": await ShowLutLibrary(); break;
            case "films": FilmDialog(); break;
            case "creativeEffects": await CreativeDialog(); break;
            case "artwork": await ArtworkDialog(); break;
            case "presets": await PresetDialog(); break;
            case "curves": CurveDialog(); break;
            case "variants": VariantDialog(); break;
            case "copyDev": CopyDevelopment(); break;
            case "pasteDev": PasteDevelopment(); break;
            case "resetDev": SetDevelopment(_ => DevelopSettings.Empty, "Développement réinitialisé"); break;
            case "proof": ProofDialog(); break;
            case "plugins": await PluginsDialog(); break;
            case "externalEditor": await OpenExternal(); break;
            case "externalReturn": await ReturnExternal(); break;
            case "xmp": ImportXmp(); break;
            default: return false;
        }
        return true;
    }

    private void RefreshLabPreview()
    {
        if (!_inLab)
        {
            _previewTimer.Stop();
            _previewCancel?.Cancel();
            return;
        }
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private async Task RenderLabPreview()
    {
        if (!_inLab) return;
        if (!TryAnchor(out var photo, out var page, out var cell))
        {
            LabEmpty.Visibility = Visibility.Visible;
            LabTitle.Text = "";
            _originalPixels = _comparisonPixels = null;
            _lastPreview = null;
            LabOriginal.Source = LabResult.Source = null;
            return;
        }
        LabTitle.Text = photo.Name;
        var recipe = Development.Resolve(_vm.Project, photo, page, cell, _draftTarget, _draft);
        var profile = _proofProfile;
        var display = _displayProfile;
        var compare = _compareVariant;
        var angle = _developScope == DevelopScope.Occurrence && page is not null && cell is not null &&
            page.Placements.GetValueOrDefault(cell.Id) is { } placement
            ? PageRenderer.FitPhoto(photo, placement, cell.Inner, recipe).Angle : 90d * photo.Turns;
        var signature = (photo.Path, photo.Orientation, angle, photo.Cutout, recipe.Key, profile, compare);
        if (_lastPreview == signature) return;
        _previewCancel?.Cancel();
        using var control = new CancellationTokenSource();
        _previewCancel = control;
        var cancel = control.Token;
        var cached = _previewSource;
        var beforeRecipe = compare is null ? Development.Identity :
            Development.Resolve(_vm.Project, photo, page, cell, Target(), compare);
        LabEmpty.Visibility = Visibility.Collapsed;
        LabStatus.Text = "Rendu…";
        try
        {
            var rendered = await Task.Run(() =>
            {
                var input = cached is { } c && c.Path == photo.Path && c.Orientation == photo.Orientation ? c.Input :
                    LinearCodec.Decode(photo, 1440, cancel);
                var result = DevelopEngine.Apply(input, recipe, cancel);
                using var original = DevelopEngine.EncodePhoto(input, Development.Identity, photo.Cutout, cancel);
                using var variant = compare is null ? null : DevelopEngine.EncodePhoto(DevelopEngine.Apply(input, beforeRecipe, cancel), beforeRecipe, photo.Cutout, cancel);
                using var after = DevelopEngine.EncodePhoto(result, recipe, photo.Cutout, cancel);
                var unchanged = UncroppedRotationPreview(original, angle);
                var old = variant is null ? unchanged : UncroppedRotationPreview(variant, angle);
                var adjusted = UncroppedRotationPreview(after, angle);
                string? proofError = null;
                if (profile is not null)
                {
                    try { adjusted = Profiles.Proof(adjusted, profile); }
                    catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
                    { proofError = ex.Message; }
                }
                if (display is not null)
                {
                    try { unchanged = Profiles.Display(unchanged, display); old = Profiles.Display(old, display); adjusted = Profiles.Display(adjusted, display); }
                    catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
                    { proofError ??= ex.Message; }
                }
                return (input, unchanged, old, adjusted, stats: AutoEnhance.Analyze(result), proofError);
            }, cancel);
            if (cancel.IsCancellationRequested || !_inLab) return;
            _previewSource = (photo.Path, photo.Orientation, rendered.input);
            _lastPreview = signature;
            _originalPixels = rendered.unchanged;
            _comparisonPixels = rendered.old;
            LabResult.Source = rendered.adjusted;
            _lastAnalysis = rendered.stats;
            if (_histogram is not null) _histogram.Set(rendered.stats);
            var (sin, cos) = Math.SinCos(angle * Math.PI / 180);
            var width = Math.Abs(photo.CutoutWidth * cos) + Math.Abs(photo.CutoutHeight * sin);
            var height = Math.Abs(photo.CutoutWidth * sin) + Math.Abs(photo.CutoutHeight * cos);
            LabStatus.Text = rendered.proofError is { } error ? "Épreuve ICC · " + error :
                $"{width:0} × {height:0} px · noirs {rendered.stats.ClippedBlack:P1} · blancs {rendered.stats.ClippedWhite:P1}" +
                (profile is null ? "" : " · épreuve ICC");
            CompareChanged(this, new RoutedEventArgs());
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!cancel.IsCancellationRequested) LabStatus.Text = e.Message;
        }
        finally
        {
            if (_previewCancel == control) _previewCancel = null;
        }
    }

    private static BitmapSource LabBitmap(SkiaSharp.SKBitmap bitmap, int turns)
    {
        var source = Imaging.Wpf(bitmap);
        if (turns == 0) return source;
        var rotated = new TransformedBitmap(source, new RotateTransform(turns * 90));
        rotated.Freeze();
        return rotated;
    }

    public static BitmapSource UncroppedRotationPreview(SKBitmap bitmap, double degrees)
    {
        var quarter = (int)Math.Round(degrees / 90);
        if (Math.Abs(degrees - 90d * quarter) < 1e-6) return LabBitmap(bitmap, (quarter % 4 + 4) % 4);
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var w = (int)Math.Ceiling(Math.Abs(bitmap.Width * cos) + Math.Abs(bitmap.Height * sin));
        var h = (int)Math.Ceiling(Math.Abs(bitmap.Width * sin) + Math.Abs(bitmap.Height * cos));
        using var result = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        using var image = SKImage.FromBitmap(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees((float)degrees);
        canvas.DrawImage(image, -bitmap.Width / 2f, -bitmap.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear));
        return Imaging.Wpf(result);
    }

    private void SetCompareMode(int mode)
    {
        _compareMode = mode;
        CompareChanged(this, new RoutedEventArgs());
        if (mode == 2) Dispatcher.InvokeAsync(() => CompareChanged(this, new RoutedEventArgs()), DispatcherPriority.Loaded);
    }

    private void CompareChanged(object sender, RoutedEventArgs e)
    {
        if (LabResult is null || CompareHandle is null || CompareAfter is null) return;
        var mode = _compareMode;
        var buttons = new[] { CompareAfter, CompareSide, CompareSeparator };
        for (var i = 0; i < buttons.Length; i++) buttons[i].BorderBrush = (Brush)FindResource(mode == i ? "Muted" : "Line");
        var side = mode == 1 && !_holdOriginal;
        var split = mode == 2 && !_holdOriginal;
        Grid.SetColumn(LabResult, side ? 1 : 0);
        Grid.SetColumnSpan(LabOriginal, side ? 1 : 2);
        Grid.SetColumnSpan(LabResult, side ? 1 : 2);
        LabOriginal.Source = _holdOriginal ? _originalPixels : _comparisonPixels;
        LabOriginal.Visibility = side || split || _holdOriginal ? Visibility.Visible : Visibility.Collapsed;
        LabResult.Visibility = _holdOriginal ? Visibility.Collapsed : Visibility.Visible;
        split &= LabResult.Source is not null && LabOriginal.Source is not null && LabResult.IsLoaded;
        CompareSwap.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        LabDivider.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        if (!split)
        {
            LabOriginal.Clip = LabResult.Clip = null;
            return;
        }

        var origin = LabResult.TranslatePoint(new Point(), LabImages);
        var boundary = origin.X + LabResult.ActualWidth * _comparePosition;
        Canvas.SetLeft(CompareHandle, boundary - CompareHandle.Width / 2);
        Canvas.SetTop(CompareHandle, origin.Y);
        CompareHandle.Height = LabResult.ActualHeight;
        CompareHandle.ToolTip = _compareSwapped ? "Après à gauche · Avant à droite" : "Avant à gauche · Après à droite";
        ClipSide(LabOriginal, !_compareSwapped);
        ClipSide(LabResult, _compareSwapped);

        void ClipSide(Image image, bool showLeft)
        {
            var x = image.TranslatePoint(new Point(), LabImages).X;
            var edge = Math.Clamp(boundary - x, 0, image.ActualWidth);
            image.Clip = new RectangleGeometry(new Rect(showLeft ? 0 : edge, 0,
                showLeft ? edge : image.ActualWidth - edge, image.ActualHeight));
        }
    }

    private void MoveComparison(object sender, DragDeltaEventArgs e)
    {
        if (LabResult.ActualWidth <= 0) return;
        _comparePosition = Math.Clamp(Mouse.GetPosition(LabResult).X / LabResult.ActualWidth, 0, 1);
        CompareChanged(sender, e);
    }

    private void ComparisonKey(object sender, KeyEventArgs e)
    {
        var delta = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? .1 : .02;
        var position = e.Key switch
        {
            Key.Left => _comparePosition - delta,
            Key.Right => _comparePosition + delta,
            Key.Home => 0,
            Key.End => 1,
            _ => (double?)null
        };
        if (position is null) return;
        _comparePosition = Math.Clamp(position.Value, 0, 1);
        CompareChanged(sender, e);
        e.Handled = true;
    }

    private void HoldOriginal(object sender, MouseButtonEventArgs e)
    {
        _holdOriginal = true;
        OriginalHold.CaptureMouse();
        CompareChanged(this, e);
        e.Handled = true;
    }

    private void ReleaseOriginal(object sender, RoutedEventArgs e)
    {
        if (!_holdOriginal) return;
        _holdOriginal = false;
        OriginalHold.ReleaseMouseCapture();
        CompareChanged(this, e);
        if (_compareMode == 2) Dispatcher.InvokeAsync(() => CompareChanged(this, new RoutedEventArgs()), DispatcherPriority.Loaded);
    }

    private async Task AutoDialog()
    {
        var target = EnsureTarget();
        using var form = new Form(this, "Amélioration automatique");
        var mode = form.Choice("Mode", Enum.GetValues<AutoMode>(), AutoMode.Natural);
        var batch = form.Choice("Appliquer à", new[] { "Photo active", "Sélection", "Page active", "Tout le document" }, "Photo active");
        var balance = form.Flag("Corriger la balance des blancs si fiable", true);
        if (form.Show()) await ApplyAuto((AutoMode)mode.SelectedItem, balance.IsChecked == true, Targets(target, batch.SelectedIndex));
    }

    private DevelopTarget[] Targets(DevelopTarget current, int range)
    {
        if (range == 0) return [current];
        IEnumerable<DevelopTarget> PageTargets(Page p, bool selected) => Geometry.Cells(p)
            .Where(c => !selected || _vm.Cells.Contains(c.Id))
            .Select(c => (c, placement: p.Placements.GetValueOrDefault(c.Id)))
            .Where(x => x.placement?.PhotoId.HasValue == true && !Locked(p, x.c))
            .Select(x => new DevelopTarget(DevelopScope.Occurrence, x.placement!.PhotoId!.Value, p.Id, x.c.Id, x.c.Region.Group));
        if (range == 1)
        {
            if (current.Scope == DevelopScope.Occurrence && _vm.Cells.Count > 0) return [.. PageTargets(_vm.Page, true)];
            var selected = SelectedPhotos();
            return selected.Length > 0 ? [.. selected.Select(p => new DevelopTarget(DevelopScope.Source, p.Id))] : [current];
        }
        if (range == 2) return [.. PageTargets(_vm.Page, false)];
        var all = _vm.Project.Pages.SelectMany(p => PageTargets(p, false)).ToArray();
        var used = _vm.Project.Pages.SelectMany(p => p.Placements.Values).Select(p => p.PhotoId).OfType<Guid>().ToHashSet();
        return [.. all, .. _vm.Project.Photos.Where(p => !used.Contains(p.Id)).Select(p => new DevelopTarget(DevelopScope.Source, p.Id))];
    }

    private async Task ApplyAuto(AutoMode mode, bool balanceWhite, DevelopTarget[] targets)
    {
        if (targets.Length == 0) { Notice("Aucune photo disponible dans cette sélection"); return; }
        if (targets.Length == 1 && targets[0].Scope is DevelopScope.Group or DevelopScope.Document)
        {
            Notice("Choisissez Source ou Occurrence pour analyser chaque photo individuellement");
            return;
        }
        ChangePhotoEdits(await AutoProject(_vm.Project, mode, balanceWhite, targets), targets);
        Notice($"AUTO {mode.ToString().ToUpperInvariant()} · {targets.Length} réglage(s) appliqué(s)");
    }

    private async Task<Project> AutoProject(Project snapshot, AutoMode mode, bool balanceWhite, DevelopTarget[] targets)
    {
        var photos = snapshot.Photos.ToDictionary(p => p.Id);
        var proposals = await Work($"AUTO {mode.ToString().ToUpperInvariant()} · analyse de {targets.Select(t => t.PhotoId).Distinct().Count()} photo(s)…", () =>
        {
            var plans = new Dictionary<Guid, ImmutableDictionary<Parameter, double>>();
            foreach (var id in targets.Select(t => t.PhotoId).Distinct())
            {
                var input = LinearCodec.Decode(photos[id], 600);
                plans.Add(id, AutoEnhance.Propose(AutoEnhance.Analyze(input), mode, balanceWhite));
            }
            return plans;
        });
        foreach (var t in targets.Distinct())
        {
            var old = Development.Get(snapshot, t) ?? DevelopState.New;
            snapshot = Development.Set(snapshot, t, old.Change(old.Settings.Auto(proposals[t.PhotoId], mode), $"AUTO {mode.ToString().ToUpperInvariant()}"));
        }
        return snapshot;
    }

    private void FilmDialog()
    {
        var target = EnsureTarget();
        var current = Settings(target);
        using var form = new Form(this, "Simulations argentiques");
        var profiles = new ListBox { Height = 300 };
        foreach (var p in FilmLibrary.Profiles)
        {
            var item = new ListBoxItem { Content = p.Name + "  ·  " + p.Category, Tag = p };
            profiles.Items.Add(item);
            if (p.Name == current.Film) profiles.SelectedItem = item;
        }
        if (profiles.SelectedIndex < 0) profiles.SelectedIndex = 0;
        form.Add(profiles);
        var intensity = form.Number("Intensité (%)", current.Values?.GetValueOrDefault(Parameter.FilmAmount, 100) ?? 100);
        if (form.Show() && profiles.SelectedItem is ListBoxItem { Tag: FilmRecipe profile })
        {
            SetDevelopment(s => profile.Apply(s).Set(Parameter.FilmAmount, intensity.Value(0, 100)), profile.Name);
        }
    }

    private void ChangePhotoEdits(Project edited, IEnumerable<DevelopTarget>? targets = null)
    {
        if (_inLab && _developScope == DevelopScope.Source && _photoEdition is { } edition)
        {
            var existingVersion = edition.Version is { } versionId && _vm.Photos.ContainsKey(versionId);
            var ids = targets?.Where(t => t.Scope == DevelopScope.Source).Select(t => t.PhotoId).Distinct().ToArray()
                ?? (existingVersion ? [] : [edition.Origin]);
            var added = new List<Guid>();
            Guid? currentVersion = null;
            foreach (var id in ids)
            {
                if (existingVersion && id == edition.Version) continue;
                edited = PhotoVersions.AppendEdit(_vm.Project, edited, id, out var version);
                if (version is null) continue;
                added.Add(version.Id);
                if (!existingVersion && id == edition.Origin) currentVersion = version.Id;
            }
            if (added.Count > 0)
            {
                ProjectStore.Check(edited);
                if (currentVersion.HasValue) _photoEdition = (edition.Origin, currentVersion);
                SelectNewLibraryEntries(added);
            }
        }
        _vm.Change(edited);
    }

    private void QuarterTurn(int direction)
    {
        if (!_inLab)
        {
            EditPhotos(p => p.Turn(direction));
            return;
        }
        if (!TryAnchor(out var photo, out var page, out var cell)) return;
        if (_developScope == DevelopScope.Occurrence && page is not null && cell is not null)
        {
            if (Locked(page, cell)) throw new InvalidOperationException("Cette occurrence est verrouillée.");
            var placement = page.Placements[cell.Id];
            if (placement.AutoRotate)
            {
                var layout = PageRenderer.FitPhoto(photo, placement, cell.Inner, ResolveCell(page, cell, photo));
                placement = placement with { Degrees = layout.Angle - 90 * photo.Turns };
            }
            var pages = _vm.Project.Pages;
            var changed = page with { Placements = page.Placements.SetItem(cell.Id, placement.Turn(direction)), Edited = true };
            _vm.Change(_vm.Project with { Pages = pages.SetItem(pages.IndexOf(page), changed) });
        }
        else
        {
            var entries = _vm.Project.Photos;
            ChangePhotoEdits(_vm.Project with { Photos = entries.SetItem(entries.IndexOf(photo), photo.Turn(direction)) });
        }
        Notice(direction < 0 ? "Image tournée de −90°" : "Image tournée de +90°");
    }
}
