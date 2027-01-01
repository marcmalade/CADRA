using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Geometry = Cadra.Core.Geometry;

namespace Cadra;

public partial class MainWindow
{
    private ZoneInspector? _zoneInspector;

    private void FlushZoneEdits() => _zoneInspector?.Flush(endGesture: true);

    private void OpenZoneInspector()
    {
        CompositionWorkspace();
        Sheet.InspectingEdges = false;
        _panel = "Zone";
        SetInspector(true);
        Refresh();
    }

    private void RefreshInspector()
    {
        if (_panel == "Zone" && !Sheet.InspectingEdges && _zoneInspector is { } active &&
            ReferenceEquals(active.Page, _vm.Page) && ReferenceEquals(active.Photos, _vm.Photos) &&
            active.Dpi == _prefs.PrintDpi && active.Selection.SetEquals(_vm.Cells)) return;
        if (_zoneInspector is not null)
        {
            _zoneInspector = null;
        }
        Inspector.Children.Clear();
        if (_panel == "Dev") { BuildDevelopmentInspector(); return; }
        void Text(string content, bool heading = false) => Inspector.Children.Add(new TextBlock
        {
            Text = content, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, heading ? 6 : 11),
            FontSize = heading ? 15 : 12, FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = (Brush)FindResource(heading ? "Text" : "Muted")
        });
        void Button(string content, string action)
        {
            var button = new Button { Content = content, Tag = action, Margin = new Thickness(0, 0, 0, 5),
                HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += ActionClick;
            Inspector.Children.Add(button);
        }
        var page = _vm.Page;
        if (_panel == "Photo")
        {
            var selected = SelectedPhotos();
            if (selected.Length == 0) { Text("Sélectionnez une photo"); return; }
            Text(selected.Length == 1 ? selected[0].Name : $"{selected.Length} photos", true);
            if (selected.Length == 1)
            {
                var p = selected[0];
                Text($"{p.DisplayWidth:0} × {p.DisplayHeight:0} px\n{p.DpiX:0.#} × {p.DpiY:0.#} DPI" +
                    (p.Camera is { Length: > 0 } ? "\n" + p.Camera : "") +
                    (p.Lens is { Length: > 0 } ? "\n" + p.Lens : ""));
            }
            var turns = new UniformGrid { Columns = 2, Margin = new(0, 0, 0, 4) };
            turns.Children.Add(DevButton("↶ 90°", "turnLeft"));
            turns.Children.Add(DevButton("↷ 90°", "turnRight"));
            Inspector.Children.Add(turns);
            Button("Découpe…", "cutout");
            Button("Développer…", "lab");
            Button("Placer sur la page", "place");
            Button(selected.All(p => p.Favorite) ? "Retirer des favoris" : "Basculer les favoris", "favorite");
            Button("Informations et répétitions…", "photoInfo");
            Button("Dupliquer", "dupPhoto");
            Button("Monter dans l’ordre", "photoUp");
            Button("Descendre dans l’ordre", "photoDown");
            Button("Retirer de la bibliothèque", "removePhoto");
            return;
        }
        if (_panel == "Zone")
        {
            if (Sheet.InspectingEdges)
            {
                var order = PageRenderer.LayerOrder(page);
                void EdgeInfo(string label, SelectedEdge selection)
                {
                    var edge = selection.Pick;
                    var a = edge.Edge.A;
                    var b = edge.Edge.B;
                    var angle = Math.IEEERemainder(edge.Tangent.Along.Angle + 360, 360);
                    var z = Array.FindIndex(order, c => c.Id == selection.Cell) + 1;
                    Text($"{label} · {LayerName(selection.Cell)}", true);
                    Text($"X {edge.Point.X:0.###} · Y {edge.Point.Y:0.###} mm  ·  Z {z}\n" +
                        (edge.Edge.Curved ? $"Tangente {angle:0.###}° au point cliqué" :
                            $"A  {a.X:0.###} / {a.Y:0.###} mm\nB  {b.X:0.###} / {b.Y:0.###} mm\nAngle {angle:0.###}°  ·  Longueur {edge.Edge.Length:0.###} mm"));
                }
                Text(JoinDirections[(int)_prefs.JoinDirection], true);
                var reverse = Sheet.ReverseJoin;
                if (Sheet.FirstEdge is { } first) EdgeInfo(reverse ? "Zone 1 · Référence" : "Zone 1 · Mobile", first);
                else Text("Cliquez sur la première arête.");
                if (Sheet.SecondEdge is { } second)
                {
                    EdgeInfo(reverse ? "Zone 2 · Mobile" : "Zone 2 · Référence", second);
                    Button("Coller ces deux arêtes…", "joinEdges");
                }
                else if (Sheet.FirstEdge.HasValue) Text("Cliquez sur une arête d’un autre calque.");
                Button("Sens et aimants…", "magnets");
                Button("Quitter l’inspection", "inspectEdges");
                return;
            }
            var selected = Selection();
            if (selected.Length == 0) { Text("Sélectionnez une zone"); Button("Ajouter une zone libre…", "addCell"); return; }
            var control = new ZoneInspector(page, selected, _vm.Photos, new(_prefs.InspectorPixels, _prefs.PrintDpi), (owner, next, gesture) =>
            {
                if (!ReferenceEquals(_zoneInspector, owner) || !ReferenceEquals(_vm.Page, owner.Page)) return;
                owner.Accept(next);
                try { _vm.Update(next, gesture); }
                catch { owner.Accept(_vm.Page); throw; }
            }, pixels =>
            {
                _prefs = _prefs with { InspectorPixels = pixels };
                PersistSettings();
            });
            _zoneInspector = control;
            Inspector.Children.Add(control);

            if (selected.Any(c => HasLayer(page, c) && !Locked(page, c)) && PageRenderer.LayerOrder(page).Count(c => HasLayer(page, c)) > 1)
            {
                Text("Ordre des calques", true);
                var stack = new UniformGrid { Columns = 2, Rows = 2, Margin = new Thickness(0, 0, 0, 7) };
                foreach (var (caption, action) in new[] { ("Monter", "frontCell"), ("Descendre", "backCell"), ("Au premier plan", "layerTop"), ("À l’arrière-plan", "layerBottom") })
                {
                    var button = new Button { Content = caption, Tag = action, Margin = new Thickness(1), Padding = new Thickness(3) };
                    button.Click += ActionClick;
                    stack.Children.Add(button);
                }
                Inspector.Children.Add(stack);
            }
            Button(selected.All(c => Locked(page, c)) ? "Déverrouiller la sélection" : "Verrouiller la sélection", "lockCell");
            Button("Cadre et masque avancés…", "frame");
            var hasPhoto = selected.Any(c => page.Placements.GetValueOrDefault(c.Id)?.PhotoId.HasValue == true);
            if (hasPhoto) Button("Placement de la photo…", "placement");
            if (selected.Length == 1 && hasPhoto) Button("Développer…", "lab");
            if (selected.Length == 1) Button("Subdiviser…", "split");
            if (selected.Length > 1) { Button("Fusionner", "merge"); Button("Aligner / distribuer…", "align"); }
            if (selected.Any(c => c.Region.Group is not null)) Button("Dégrouper", "ungroup");
            else if (selected.Length > 1) Button("Grouper", "group");
            Button("Ajouter une zone libre…", "addCell");
            if (hasPhoto) Button(selected.Length == 1 ? "Retirer la photo" : "Retirer les photos", "clearPhoto");
            Button(selected.Length == 1 ? "Supprimer la zone" : "Supprimer la sélection", "deleteCell");
            return;
        }
        Text(page.Paper.Name, true);
        var layout = Geometry.Cells(page);
        Text($"{page.Paper.Width:0.##} × {page.Paper.Height:0.##} mm\n{layout.Length} zones · " +
            $"{page.Placements.Values.Count(p => p.PhotoId.HasValue)} photos\n" +
            $"Gouttières  {page.GutterX:0.##} × {page.GutterY:0.##} mm");
        Button("Format, marges et repères…", "paper");
        Button("Grille intelligente…", "grid");
        Button("Ajouter une zone libre…", "addCell");
        Button("Bibliothèque de modèles…", "templates");
        Button("Enregistrer comme modèle…", "saveTemplate");
        Button($"Pagination · {_vm.Project.Flow switch { Flow.Auto => "Auto", Flow.Manual => "Manuelle", _ => "Hybride" }}…", "flow");
        Button("Vue multipage", "overview");
    }

    private void SettingsDialog()
    {
        using var form = new Form(this, "Préférences CADRA", 540);
        form.Text("Général");
        var folder = form.Field("Dossier initial", _prefs.InitialFolder ?? "");
        var recent = form.Number("Projets récents", _prefs.RecentLimit);
        var reopen = form.Flag("Rouvrir le dernier projet au démarrage", _prefs.ReopenRecent);
        var seconds = form.Number("Sauvegarde automatique (s, 0 = désactivée)", _prefs.AutosaveSeconds);
        var depth = form.Number("Profondeur de l’historique", _prefs.HistoryDepth);
        form.Text("Interface et impression");
        var scale = form.Number("Échelle de l’interface (%)", _prefs.InterfaceScale * 100);
        var screen = form.Number("Étalonnage 1:1 de l’écran (%)", _prefs.ScreenScale * 100);
        var dpi = form.Number("Résolution d’impression par défaut (DPI)", _prefs.PrintDpi);
        var step = form.Number("Pas de grille et magnétisme (mm)", Sheet.View.GridStep);
        var direction = form.Choice("Sens du raccord des arêtes", JoinDirections, JoinDirections[(int)_prefs.JoinDirection]);
        form.Text("Les profils ICC, les extensions et les paramètres du pilote se règlent dans leurs menus respectifs.");
        if (!form.Show()) return;
        var delay = seconds.Int(0, 3600);
        if (delay is > 0 and < 5) throw new InvalidOperationException("Choisissez au moins cinq secondes.");
        var directory = folder.Text.Trim();
        if (directory.Length > 0 && !Directory.Exists(directory)) throw new DirectoryNotFoundException("Le dossier initial est introuvable.");
        var limit = recent.Int(1, 30);
        var gridStep = step.Value(.5, 100);
        _prefs = _prefs with
        {
            AutosaveSeconds = delay, HistoryDepth = depth.Int(1, 500), InitialFolder = directory.Length == 0 ? null : Path.GetFullPath(directory),
            ReopenRecent = reopen.IsChecked == true, RecentLimit = limit, Recent = [.. (_prefs.Recent ?? []).Take(limit)],
            InterfaceScale = scale.Value(75, 130) / 100, ScreenScale = screen.Value(60, 160) / 100,
            PrintDpi = dpi.Int(72, 600)
        };
        _vm.History.Limit = _prefs.HistoryDepth;
        SetJoinDirection(direction.SelectedIndex);
        ChangeView(v => v with { GridStep = gridStep });
        ConfigureTimer();
        ApplyInterfaceScale();
        ResizePrintPreview();
        PersistSettings();
    }

    private string InitialFolder => Directory.Exists(_prefs.InitialFolder) ? _prefs.InitialFolder! : "";
    private void ApplyInterfaceScale()
    {
        var scale = Math.Clamp(_prefs.InterfaceScale, .75, 1.3);
        WorkspaceChrome.LayoutTransform = new ScaleTransform(scale, scale);
    }

    private void WorkspaceProfiles()
    {
        using var form = new Form(this, "Espaces de travail");
        var profiles = new Dictionary<string, WorkspacePreset>(_prefs.Workspaces ?? new(), StringComparer.CurrentCultureIgnoreCase);
        var choices = new[] { "Enregistrer la disposition courante", "Appliquer une disposition", "Supprimer une disposition" };
        var action = form.Choice("Action", choices, choices[0]);
        var existing = form.Choice("Disposition enregistrée", profiles.Keys.Order(StringComparer.CurrentCultureIgnoreCase), profiles.Keys.FirstOrDefault());
        var name = form.Field("Nom de la disposition", "");
        if (!form.Show()) return;
        if (action.SelectedIndex == 0)
        {
            var label = name.Text.Trim();
            if (label.Length is < 1 or > 80) throw new FormatException("Donnez un nom de 1 à 80 caractères à la disposition.");
            profiles[label] = new WorkspacePreset(Sheet.View, _prefs.Inspector, _prefs.Film,
                _prefs.Inspector ? InspectorColumn.ActualWidth : _prefs.InspectorWidth, _prefs.Film ? FilmRow.ActualHeight : _prefs.FilmHeight);
        }
        else if (existing.SelectedItem is string key && profiles.TryGetValue(key, out var profile))
        {
            if (action.SelectedIndex == 2) profiles.Remove(key);
            else
            {
                SetInspector(profile.Inspector);
                SetFilm(profile.Film);
                _prefs = _prefs with { InspectorWidth = profile.InspectorWidth, FilmHeight = profile.FilmHeight };
                if (profile.Inspector) InspectorColumn.Width = new(Math.Clamp(profile.InspectorWidth, 210, 430));
                if (profile.Film) FilmRow.Height = new(Math.Clamp(profile.FilmHeight, 70, 260));
                ChangeView(_ => profile.View);
            }
        }
        _prefs = _prefs with { Workspaces = profiles };
        PersistSettings();
    }

    private string LogPath => Path.Combine(_data, "cadra.log");
    private void WriteDiagnostic(Exception error)
    {
        try
        {
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 2_000_000)
                File.Move(LogPath, LogPath + ".1", overwrite: true);
            File.AppendAllText(LogPath, $"{DateTimeOffset.Now:O} {error}\n\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void Diagnostic()
    {
        using var form = new Form(this, "Diagnostic CADRA", 680, "Fermer");
        form.Text($"CADRA {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} · .NET {Environment.Version}\n" +
            $"{_vm.Project.Photos.Length} photo(s), {_vm.Project.Pages.Length} page(s)\nProfil local · {_data}");
        if (_printing?.Queue is { } queue) form.Text("File d’impression · " + queue);
        var journal = new TextBox { Text = File.Exists(LogPath) ? string.Join("\n", File.ReadLines(LogPath).TakeLast(120)) : "Aucune erreur enregistrée.",
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 285 };
        form.Add(journal);
        form.Show();
    }

    private void Credits()
    {
        using var form = new Form(this, "À propos de CADRA", action: "Fermer");
        var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
        form.Add(new Image { Source = logo, Stretch = Stretch.Uniform, MaxWidth = 245, MaxHeight = 130,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 13) });
        form.Text($"CADRA {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} · Seventh Moon Labs");
        form.Text("Composition photographique pour Windows. WPF et .NET, CommunityToolkit.Mvvm, SkiaSharp et MetadataExtractor.");
        form.Show();
    }
}
