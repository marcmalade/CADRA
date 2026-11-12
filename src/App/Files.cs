using System.ComponentModel;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Geometry = Cadra.Core.Geometry;
using Page = Cadra.Core.Page;
using Microsoft.Win32;

namespace Cadra;

public partial class MainWindow
{
    private Task? _checkpointTask;

    private async Task OpenPath(string path)
    {
        if (!await CanLeave()) return;
        var project = await Work("Ouverture du projet…", () => _store.Load(path));
        await WaitForCheckpoint();
        ClearRecovery();
        _vm.Open(project, path, _prefs.HistoryDepth);
        AddRecent(path);
        var missing = project.Photos.Count(p => !File.Exists(p.Path));
        Notice(missing == 0 ? "Projet ouvert" : $"{missing} photo(s) manquante(s) · Fichier → Relocaliser les photos");
    }

    private async Task<bool> Save(bool choose, bool copy, bool portable)
    {
        var path = !choose ? _vm.Path : null;
        path ??= SaveFile("Projet CADRA|*.cadra", AppTitle);
        if (path is null) return false;
        var snapshot = _vm.Project;
        await Work(portable ? "Écriture de l’archive portable…" : "Enregistrement…", () =>
        {
            _store.Save(snapshot, path, portable);
            return true;
        });
        if (!copy)
        {
            await WaitForCheckpoint();
            ClearRecovery();
            _vm.SavedAt(snapshot, path, portable);
            AddRecent(path);
        }
        Notice(copy ? "Copie enregistrée" : "Projet enregistré");
        return true;
    }

    private async Task<bool> CanLeave()
    {
        CommitDraft();
        await WaitForCheckpoint();
        if (!_vm.Dirty) return true;
        var answer = MessageBox.Show(this, "Enregistrer les modifications du projet ?", "CADRA",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && await Save(false, false, _vm.Portable);
    }

    private void AddRecent(string path)
    {
        _prefs = _prefs with { Recent = [path, .. (_prefs.Recent ?? []).Where(x =>
            !path.Equals(x, StringComparison.OrdinalIgnoreCase)).Take(11)] };
        PersistSettings();
        UpdateRecent();
    }

    private void UpdateRecent()
    {
        if (_recentMenu is null) return;
        _recentMenu.Items.Clear();
        var paths = _prefs.Recent ?? [];
        _recentMenu.IsEnabled = paths.Length > 0;
        foreach (var path in paths)
        {
            var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(path).Replace("_", "__"),
                ToolTip = path, Foreground = (Brush)FindResource("Text") };
            item.Click += async (_, _) => await RunAsync(() => OpenPath(path));
            _recentMenu.Items.Add(item);
        }
    }

    private void PersistSettings()
    {
        try { ProjectStore.WriteJson(SettingsPath, _prefs); }
        catch (Exception e) { Notice("Préférences non enregistrées · " + e.Message); }
    }

    private void ConfigureTimer()
    {
        _timer.Stop();
        if (_prefs.AutosaveSeconds <= 0) return;
        _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(_prefs.AutosaveSeconds, 5, 3600));
        _timer.Start();
    }

    private async Task Checkpoint()
    {
        if (_busy || _closing || _checkpointTask is { IsCompleted: false } || !_vm.Dirty ||
            ReferenceEquals(_checkpoint, _vm.Project)) return;
        var snapshot = _vm.Project;
        _checkpointTask = Task.Run(() =>
        {
            if (File.Exists(RecoveryPath))
                ProjectStore.Atomic(PreviousPath, output => { using var input = File.OpenRead(RecoveryPath); input.CopyTo(output); });
            _store.Save(snapshot, RecoveryPath, false, relative: false);
        });
        try { await _checkpointTask; _checkpoint = snapshot; }
        catch (Exception e) { Notice("Sauvegarde automatique · " + e.Message); }
    }

    private async Task WaitForCheckpoint()
    {
        if (_checkpointTask is not { } job) return;
        try { await job; } catch (Exception e) { Notice("Sauvegarde automatique · " + e.Message); }
    }

    private async Task Recover()
    {
        var args = Environment.GetCommandLineArgs();
        var requested = args.Skip(1).FirstOrDefault(arg => arg.EndsWith(".cadra", StringComparison.OrdinalIgnoreCase));
        if (File.Exists(RecoveryPath) || File.Exists(PreviousPath))
        {
            if (Confirm("Une sauvegarde de récupération est disponible. L’ouvrir ?"))
            {
                foreach (var path in new[] { RecoveryPath, PreviousPath }.Where(File.Exists))
                {
                    try
                    {
                        var recovered = await Work("Récupération…", () => _store.Load(path));
                        _vm.Open(recovered, null, _prefs.HistoryDepth, recovered: true);
                        _checkpoint = recovered;
                        Notice("Projet récupéré · Enregistrez-le pour conserver cette version");
                        return;
                    }
                    catch (Exception e) { Notice("Sauvegarde illisible · " + e.Message); }
                }
            }
            else ClearRecovery();
        }
        if (requested is not null) await RunAsync(() => OpenPath(requested));
    }

    private void ClearRecovery()
    {
        _checkpoint = null;
        foreach (var path in new[] { RecoveryPath, PreviousPath })
            if (File.Exists(path)) File.Delete(path);
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closing) return;
        e.Cancel = true;
        if (_busy) return;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        try
        {
            if (!await CanLeave()) return;
            _closing = true;
            _timer.Stop();
            await WaitForCheckpoint();
            ClearRecovery();
            _prefs = _prefs with
            {
                InspectorWidth = _prefs.Inspector ? InspectorColumn.ActualWidth : _prefs.InspectorWidth,
                FilmHeight = _prefs.Film ? FilmRow.ActualHeight : _prefs.FilmHeight,
                View = Sheet.View
            };
            PersistSettings();
            Close();
        }
        catch (Exception error) { _closing = false; Error(error); }
    }

    private static string[] Expand(IEnumerable<string> inputs)
    {
        var files = new List<string>();
        foreach (var path in inputs)
            if (Directory.Exists(path))
                files.AddRange(Directory.EnumerateFiles(path, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
                }).Where(f => Imaging.Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase));
            else if (File.Exists(path)) files.Add(path);
        return [.. files.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private async Task Import(IEnumerable<string> input, bool embedded = false)
    {
        var files = input.ToArray();
        if (files.Length == 0) { Notice("Aucune photo reconnue"); return; }
        var baseProject = _vm.Project;
        var errors = new List<(string Path, string Error)>();
        var photos = new List<Photo>();
        using var cancel = new CancellationTokenSource();
        CancelImport.Visibility = Visibility.Visible;
        CancelImport.Click += Cancel;
        _busy = true;
        try
        {
            // Inspect in small batches. The UI receives progress while a single undo entry
            // commits the successfully decoded photos in the original order.
            var completed = 0;
            foreach (var batch in files.Chunk(12))
            {
                if (cancel.IsCancellationRequested) break;
                var results = await Task.Run(() => batch.AsParallel().AsOrdered().WithDegreeOfParallelism(4)
                    .Select(file =>
                    {
                        try { return (file, photo: (Photo?)(Imaging.Inspect(file) with { Embedded = embedded }), error: ""); }
                        catch (Exception ex) when (ex is not OutOfMemoryException) { return (file, photo: (Photo?)null, error: ex.Message); }
                    }).ToArray());
                foreach (var result in results)
                    if (result.photo is { } photo) photos.Add(photo);
                    else errors.Add((result.file, result.error));
                completed += batch.Length;
                Notice($"Importation {completed} / {files.Length} · {photos.Count} photo(s)");
            }
            if (photos.Count > 0)
            {
                _selected.Clear();
                _selected.UnionWith(photos.Select(x => x.Id));
                _vm.Change(baseProject with { Photos = baseProject.Photos.AddRange(photos) });
            }
            Notice($"{photos.Count} photo(s) importée(s)" + (cancel.IsCancellationRequested ? " · Annulé" : "") +
                (errors.Count > 0 ? $" · {errors.Count} fichier(s) ignoré(s)" : ""));
            if (errors.Count > 0)
                MessageBox.Show(this, string.Join("\n\n", errors.Take(8).Select(p => Path.GetFileName(p.Path) + "\n" + p.Error)) +
                    (errors.Count > 8 ? $"\n\n{errors.Count - 8} autres fichiers." : ""), "Importation CADRA",
                    MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            _busy = false;
            CancelImport.Click -= Cancel;
            CancelImport.Visibility = Visibility.Collapsed;
        }
        void Cancel(object _, RoutedEventArgs __) => cancel.Cancel();
    }

    private async Task Paste()
    {
        if (Clipboard.ContainsImage())
        {
            var picture = Clipboard.GetImage() ?? throw new InvalidDataException("Image du presse-papiers illisible.");
            var path = Path.Combine(_data, "clipboard", Guid.NewGuid().ToString("N") + ".png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            ProjectStore.Atomic(path, encoder.Save);
            await Import([path], embedded: true);
        }
        else if (Clipboard.ContainsFileDropList()) await Import(Expand(Clipboard.GetFileDropList().Cast<string>()));
        else if (_cellClipboard is { } cell)
        {
            var region = cell.Region with { Id = Guid.NewGuid(), Locked = false, Group = null };
            var placed = _cellPhotoClipboard?.PhotoId is { } id && _vm.Photos.ContainsKey(id)
                ? _cellPhotoClipboard with { Locked = false, Manual = true } : null;
            AddFloating(region, FindSpace(cell.Bounds.W, cell.Bounds.H), placed);
        }
    }

    private async Task Relink()
    {
        var missing = _vm.Project.Photos.Where(p => !File.Exists(p.Path)).ToArray();
        if (missing.Length == 0) { Notice("Toutes les photos sont disponibles"); return; }
        var picker = new OpenFolderDialog { Title = "Dossier contenant les photos déplacées" };
        if (picker.ShowDialog(this) != true) return;
        var replacements = await Work("Recherche des originaux…", () =>
        {
            var search = Expand([picker.FolderName]).GroupBy(x => Path.GetFileName(x)!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
            var map = new Dictionary<Guid, Photo>();
            foreach (var photo in missing)
            {
                if (!search.TryGetValue(Path.GetFileName(photo.Path), out var candidates)) continue;
                var matching = new List<Photo>();
                foreach (var match in candidates)
                    try
                    {
                        var info = Imaging.Inspect(match);
                        if (photo.Width == info.Width && photo.Height == info.Height) matching.Add(info);
                    }
                    catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or FileFormatException) { }
                if (matching.Count == 1) map[photo.Id] = matching[0] with
                    { Id = photo.Id, Name = photo.Name, Favorite = photo.Favorite, Repeat = photo.Repeat, Turns = photo.Turns, Embedded = photo.Embedded };
            }
            return map;
        });
        if (replacements.Count > 0)
            _vm.Change(_vm.Project with { Photos = [.. _vm.Project.Photos.Select(p => replacements.GetValueOrDefault(p.Id, p))] });
        Notice($"{replacements.Count} photo(s) relocalisée(s) · {missing.Length - replacements.Count} introuvable(s) ou ambiguë(s)");
    }

    private async Task Export()
    {
        using var form = new Form(this, "Exporter la page");
        var resolution = form.Number("Résolution (DPI)", 300);
        if (!form.Show()) return;
        var dpi = resolution.Int(72, 1200);
        var file = SaveFile("Image PNG|*.png", $"{AppTitle} — Page {_vm.Index + 1}");
        if (file is null) return;
        var page = _vm.Page;
        var photos = _vm.Photos;
        var project = _vm.Project;
        await Work("Rendu de la page…", () =>
        {
            using var raster = PageRenderer.Raster(page, photos, dpi, project);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Imaging.Wpf(raster, dpi)));
            ProjectStore.Atomic(file, encoder.Save);
            return true;
        });
        Notice("Page exportée");
    }

    private async Task Print()
    {
        var page = _vm.Page;
        var photos = _vm.Photos;
        var project = _vm.Project;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        var ticket = dialog.PrintTicket;
        var margins = PrinterGeometry.Margins(dialog.PrintQueue, ticket, page.Paper);
        const double dip = 96 / 25.4;
        var mediaW = page.Paper.Width * dip;
        var mediaH = page.Paper.Height * dip;
        var area = page.Paper.Bounds.Inset(margins);
        if (Geometry.Cells(page).Any(c => !area.Contains(c.Outer)) &&
            !Confirm("Des cadres dépassent la surface déclarée par le pilote. Imprimer à taille réelle avec rognage ?")) return;
        if (!Confirm($"Imprimer la page {_vm.Index + 1} à 100 % sur {dialog.PrintQueue.Name} ?")) return;
        var rendered = await Work("Préparation du tirage…", () =>
        {
            using var raster = PageRenderer.Raster(page, photos, 300, project);
            return Imaging.Wpf(raster, 300);
        });
        var printPage = new FixedPage { Width = mediaW, Height = mediaH };
        printPage.Children.Add(new Image { Source = rendered, Width = page.Paper.Width * dip, Height = page.Paper.Height * dip });
        var content = new PageContent { Child = printPage };
        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = new(mediaW, mediaH);
        document.Pages.Add(content);
        dialog.PrintDocument(document.DocumentPaginator, "CADRA — " + AppTitle);
        Notice("Page transmise à Windows");
    }
}
