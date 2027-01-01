using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cadra.Core;
using Cadra.Lab;
using Microsoft.Win32;

namespace Cadra;

public partial class MainWindow
{
    private async Task ShowLutLibrary()
    {
        var library = LutLibrary;
        var hiddenPath = Path.Combine(_data, "lut-hidden.json");
        var hidden = File.Exists(hiddenPath) ? ProjectStore.ReadJson<HashSet<string>>(hiddenPath) : [];
        if (!_labSeeded)
        {
            var seeded = await Work("Lecture de la sélection et de vos LUTs…", library.Seed);
            library.Save(seeded.Entries.Where(e => !hidden.Contains(e.Source.Id)));
            _labSeeded = true;
            if (seeded.Errors.Length > 0) Notice(string.Join(" · ", seeded.Errors.Take(3)));
        }
        var entries = library.Entries().ToDictionary(e => e.Source.Id, StringComparer.Ordinal);
        TryAnchor(out var photo, out _, out _);
        var sample = await Task.Run(() => photo is not null && File.Exists(photo.Path) ? LinearCodec.Decode(photo, 144) : LutSample());
        using var form = new Form(this, "Bibliothèque de LUTs", 720);
        using var previewCancel = new CancellationTokenSource();
        var previewToken = previewCancel.Token;
        using var watcherLifetime = new WatcherLifetime();
        var search = form.Field("Rechercher par nom ou tag", "");
        var categories = form.Choice("Catégorie", new[] { "Toutes" }, "Toutes");
        var sort = form.Choice("Tri", new[] { "Nom", "Catégorie", "Taille de grille" }, "Nom");
        var favorites = form.Flag("Favoris uniquement", false);
        var tools = new WrapPanel { Margin = new Thickness(0, 4, 0, 5) };
        form.Add(tools);
        var info = Label("");
        form.Add(info);
        var list = new ListBox { Height = 300 };
        form.Add(list);
        var intensity = form.Number("Intensité (%)", 100);
        var applyTo = form.Choice("Appliquer à", new[] { "Photo active", "Sélection", "Page active", "Tout le document" }, "Photo active");
        var combine = form.Flag("AUTO NATURAL avant la LUT", false);
        var order = form.Choice("Ordre", new[] { "Après la correction", "Avant la correction" }, "Après la correction");
        order.ToolTip = "Application sur les valeurs RVB encodées sRGB, dans le domaine déclaré par la table.";
        var previews = new Dictionary<string, BitmapSource>();
        var semaphore = new SemaphoreSlim(2);
        var updating = false;
        var importing = false;
        bool open = true;
        var lutJobs = new List<Task>();
        LutEntry? Selected() => (list.SelectedItem as ListBoxItem)?.Tag as LutEntry;

        async Task Thumbnail(Image img, LutEntry item)
        {
            try
            {
                await semaphore.WaitAsync(previewToken);
                try
                {
                    if (!open) return;
                    if (!previews.TryGetValue(item.Source.Id, out var bmp))
                    {
                        bmp = await Task.Run(() =>
                        {
                            var render = DevelopEngine.Apply(sample, SampleRecipe(item.Source), previewToken);
                            using var image = LinearCodec.Encode(render, previewToken);
                            return Imaging.Wpf(image);
                        }, previewToken);
                        previews[item.Source.Id] = bmp;
                    }
                    if (open) img.Source = bmp;
                }
                finally { semaphore.Release(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is not OutOfMemoryException) { img.ToolTip = error.Message; }
        }

        void RefreshList(string? preserve = null)
        {
            if (updating || !open) return;
            updating = true;
            try
            {
                var chosen = preserve ?? Selected()?.Source.Id;
                var current = categories.SelectedItem as string ?? "Toutes";
                var cats = entries.Values.Select(e => e.Category).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
                categories.ItemsSource = new[] { "Toutes" }.Concat(cats);
                categories.SelectedItem = cats.Contains(current) ? current : "Toutes";
                var term = search.Text.Trim();
                var filtered = entries.Values.Where(e => (favorites.IsChecked != true || e.Favorite) &&
                    (categories.SelectedIndex == 0 || e.Category == (string?)categories.SelectedItem) &&
                    (term.Length == 0 || (e.Source.Name + " " + e.Title + " " + string.Join(' ', e.Tags))
                        .Contains(term, StringComparison.CurrentCultureIgnoreCase)));
                filtered = sort.SelectedIndex switch
                {
                    1 => filtered.OrderBy(e => e.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Source.Name),
                    2 => filtered.OrderByDescending(e => e.Size3D).ThenByDescending(e => e.Size1D).ThenBy(e => e.Source.Name),
                    _ => filtered.OrderBy(e => e.Source.Name, StringComparer.CurrentCultureIgnoreCase)
                };
                list.Items.Clear();
                foreach (var e in filtered)
                {
                    var row = new DockPanel();
                    var image = new Image { Width = 75, Height = 45, Margin = new Thickness(2, 0, 9, 0) };
                    image.Loaded += (_, _) =>
                    {
                        if (image.Source is null && open) lutJobs.Add(Thumbnail(image, e));
                    };
                    DockPanel.SetDock(image, Dock.Left);
                    row.Children.Add(image);
                    var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    text.Children.Add(Label(e.Label, true));
                    text.Children.Add(Label(e.Detail));
                    row.Children.Add(text);
                    var item = new ListBoxItem { Tag = e, Content = row,
                        ToolTip = string.Join("\n", new[] { e.Title, e.Origin }.Where(x => !string.IsNullOrWhiteSpace(x))) };
                    list.Items.Add(item);
                    if (chosen == e.Source.Id) list.SelectedItem = item;
                }
                if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
                if (Selected() is { } selected) intensity.Box.Text = (selected.Intensity * 100).ToString("0.#");
                info.Text = $"{list.Items.Count} / {entries.Count} LUTs";
            }
            finally { updating = false; }
        }

        async Task ImportFiles(IEnumerable<string> paths, string? category = null, bool incremental = false)
        {
            if (importing || !open) return;
            importing = true;
            info.Text = "Validation des LUTs…";
            try
            {
                var originals = entries.Values.Where(e => e.Origin is not null)
                    .Select(e => e.Origin!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var result = await Task.Run(() =>
                {
                    var found = new List<LutEntry>();
                    var failures = new List<string>();
                    foreach (var file in paths.Take(1000))
                    {
                        if (previewToken.IsCancellationRequested) break;
                        try
                        {
                            if (incremental && originals.Contains(file)) continue;
                            if (Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                                found.AddRange(library.ImportZip(file));
                            else found.Add(library.Import(file, category ?? "Personnel"));
                        }
                        catch (Exception e) when (e is not OutOfMemoryException)
                        { failures.Add(Path.GetFileName(file) + " · " + e.Message); }
                    }
                    return (found, failures);
                }, previewToken);
                if (!open) return;
                foreach (var e in result.found)
                {
                    hidden.Remove(e.Source.Id);
                    entries.TryAdd(e.Source.Id, e);
                }
                library.Save(entries.Values);
                ProjectStore.WriteJson(hiddenPath, hidden);
                RefreshList(result.found.LastOrDefault()?.Source.Id);
                if (result.failures.Count > 0) info.Text = $"{result.failures.Count} fichier(s) ignoré(s) · {result.failures[0]}";
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is not OutOfMemoryException) { info.Text = e.Message; }
            finally { importing = false; }
        }

        void Tool(string name, Func<Task> action)
        {
            var button = new Button { Content = name, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(7, 4, 7, 4) };
            button.Click += async (_, _) =>
            {
                try { await action(); } catch (Exception e) when (e is not OutOfMemoryException) { info.Text = e.Message; }
            };
            tools.Children.Add(button);
        }
        Tool("Importer…", async () =>
        {
            var picker = new OpenFileDialog { Multiselect = true, Filter = "LUTs et packs|*.cube;*.3dl;*.png;*.tif;*.tiff;*.zip" };
            if (picker.ShowDialog(form.Window) == true) await ImportFiles(picker.FileNames);
        });
        Tool("Dossier…", async () =>
        {
            var picker = new OpenFolderDialog { Title = "Dossier de LUTs" };
            if (picker.ShowDialog(form.Window) == true) await ImportFiles(LutLibrary.Folder(picker.FolderName), Path.GetFileName(picker.FolderName));
        });
        Tool("Surveiller…", async () =>
        {
            var picker = new OpenFolderDialog { Title = "Surveiller ce dossier pendant l’ouverture de la bibliothèque" };
            if (picker.ShowDialog(form.Window) != true) return;
            watcherLifetime.Set(picker.FolderName, async () =>
                await ImportFiles(LutLibrary.Folder(picker.FolderName), Path.GetFileName(picker.FolderName), incremental: true));
            await ImportFiles(LutLibrary.Folder(picker.FolderName), Path.GetFileName(picker.FolderName));
            info.Text += " · Surveillance active";
        });
        Tool("Propriétés…", () =>
        {
            if (Selected() is not { } e) return Task.CompletedTask;
            using var properties = new Form(form.Window, "Propriétés de la LUT");
            var name = properties.Field("Nom", e.Source.Name);
            var group = properties.Field("Catégorie", e.Category);
            var tags = properties.Field("Tags séparés par virgule", string.Join(", ", e.Tags));
            var star = properties.Flag("Favori", e.Favorite);
            var strength = properties.Number("Intensité par défaut (%)", e.Intensity * 100);
            if (e.Title is { Length: > 0 }) properties.Text(e.Title);
            if (properties.Show())
            {
                var title = name.Text.Trim();
                if (title.Length is < 1 or > 150) throw new InvalidDataException("Indiquez un nom de LUT.");
                entries[e.Source.Id] = e with { Source = e.Source with { Name = title },
                    Category = string.IsNullOrWhiteSpace(group.Text) ? "Personnel" : group.Text.Trim(),
                    Tags = tags.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                    Favorite = star.IsChecked == true, Intensity = strength.Value(0, 100) / 100 };
                library.Save(entries.Values);
                RefreshList(e.Source.Id);
            }
            return Task.CompletedTask;
        });
        Tool("Retirer", () =>
        {
            if (Selected() is { } e)
            {
                entries.Remove(e.Source.Id);
                hidden.Add(e.Source.Id);
                library.Save(entries.Values);
                ProjectStore.WriteJson(hiddenPath, hidden);
                RefreshList();
            }
            return Task.CompletedTask;
        });
        search.TextChanged += (_, _) => RefreshList();
        categories.SelectionChanged += (_, _) => RefreshList();
        sort.SelectionChanged += (_, _) => RefreshList();
        favorites.Click += (_, _) => RefreshList();
        list.SelectionChanged += (_, _) =>
        {
            if (!updating && Selected() is { } e) intensity.Box.Text = (e.Intensity * 100).ToString("0.#");
        };
        form.Window.AllowDrop = true;
        form.Window.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
        };
        form.Window.Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                await ImportFiles(files.SelectMany(f => Directory.Exists(f) ? LutLibrary.Folder(f) : [f]));
        };
        RefreshList();
        var apply = form.Show();
        open = false;
        previewCancel.Cancel();
        watcherLifetime.Dispose();
        await Task.WhenAll(lutJobs);
        semaphore.Dispose();
        if (!apply || Selected() is not { } chosen) return;

        var active = EnsureTarget();
        var targets = Targets(active, applyTo.SelectedIndex);
        if (targets.Length == 0) return;
        var amount = intensity.Value(0, 100) / 100;
        var state = _vm.Project;
        if (combine.IsChecked == true)
        {
            if (targets.Any(t => t.Scope is DevelopScope.Document or DevelopScope.Group))
                throw new InvalidOperationException("AUTO avec LUT requiert des sources ou des occurrences.");
            state = await AutoProject(state, AutoMode.Natural, true, targets);
        }
        state = state with { Luts = (state.Luts ?? ImmutableDictionary<string, LutSource>.Empty).SetItem(chosen.Source.Id, chosen.Source) };
        foreach (var t in targets.Distinct())
        {
            var prior = Development.Get(state, t) ?? DevelopState.New;
            state = Development.Set(state, t, prior.Change(prior.Settings.WithActive() with
            {
                Lut = new(chosen.Source.Id, amount, true,
                    combine.IsChecked == true ? LutOrder.AfterCorrection : (LutOrder)order.SelectedIndex)
            }, "LUT · " + chosen.Source.Name));
        }
        ChangePhotoEdits(state, targets);
        Notice("LUT appliquée · " + chosen.Source.Name);
    }

    private static ResolvedDevelopment SampleRecipe(LutSource source)
    {
        var photo = new Photo(Guid.Empty, "", "", 1, 1, 0, 0);
        var project = Project.New() with
        {
            Development = new(new(Lut: new(source.Id))),
            Luts = ImmutableDictionary<string, LutSource>.Empty.Add(source.Id, source)
        };
        return Development.Resolve(project, photo);
    }

    private static LinearImage LutSample()
    {
        const int w = 128, h = 72;
        var pixels = new System.Numerics.Vector4[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var v = (float)x / (w - 1);
                var color = (y / 12) switch
                {
                    0 => new System.Numerics.Vector3(v), 1 => new(v, v * .68f, v * .46f), 2 => new(v * .43f, v * .66f, v),
                    3 => new(v * .42f, v, v * .52f), 4 => new(v, v * .42f, v * .52f), _ => new(v * .74f, v * .58f, v)
                };
                pixels[y * w + x] = new(Transfer.Decode(color), 1);
            }
        return new(w, h, pixels);
    }

    private sealed class WatcherLifetime : IDisposable
    {
        private FileSystemWatcher? _watcher;
        private DispatcherTimer? _timer;
        public void Set(string path, Func<Task> callback)
        {
            Dispose();
            var dispatcher = Dispatcher.CurrentDispatcher;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            timer.Tick += async (_, _) => { timer.Stop(); await callback(); };
            var watcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName,
                EnableRaisingEvents = true };
            void Changed(object _, FileSystemEventArgs __) => dispatcher.InvokeAsync(() =>
            {
                if (_timer != timer) return;
                timer.Stop();
                timer.Start();
            });
            watcher.Created += Changed;
            watcher.Renamed += Changed;
            _timer = timer;
            _watcher = watcher;
        }
        public void Dispose() { _watcher?.Dispose(); _watcher = null; _timer?.Stop(); _timer = null; }
    }
}
