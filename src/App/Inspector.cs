using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Geometry = Cadra.Core.Geometry;

namespace Cadra;

public partial class MainWindow
{
    private void RefreshInspector()
    {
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
                Text($"{p.Width} × {p.Height} px\n{p.DpiX:0.#} × {p.DpiY:0.#} DPI" +
                    (p.Camera is { Length: > 0 } ? "\n" + p.Camera : "") +
                    (p.Lens is { Length: > 0 } ? "\n" + p.Lens : ""));
            }
            Button("Placer sur la page", "place");
            Button("Développer…", "lab");
            Button("Informations et répétitions…", "photoInfo");
            Button("Pivoter de 90°", "rotatePhoto");
            Button(selected.All(p => p.Favorite) ? "Retirer des favoris" : "Basculer les favoris", "favorite");
            Button("Dupliquer", "dupPhoto");
            Button("Monter dans l’ordre", "photoUp");
            Button("Descendre dans l’ordre", "photoDown");
            Button("Retirer de la bibliothèque", "removePhoto");
            return;
        }
        if (_panel == "Zone")
        {
            var selected = Selection();
            if (selected.Length == 0) { Text("Sélectionnez une zone"); Button("Ajouter une zone libre…", "addCell"); return; }
            var cell = selected[0];
            var current = page.Placements.GetValueOrDefault(cell.Id);
            Text(selected.Length == 1 ? current?.PhotoId is { } photo && _vm.Photos.TryGetValue(photo, out var p) ? p.Name : "Zone"
                : $"{selected.Length} zones", true);
            if (selected.Length == 1)
                Text($"Cadre  {cell.Outer.W:0.##} × {cell.Outer.H:0.##} mm\nFenêtre  {cell.Inner.W:0.##} × {cell.Inner.H:0.##} mm" +
                    (current?.PhotoId is { } pid && _vm.Photos.TryGetValue(pid, out var ph) ?
                        $"\n{Math.Min(ph.Width / cell.Inner.W, ph.Height / cell.Inner.H) * 25.4:0} DPI indicatifs" : ""));
            Button("Dimensions et position…", "bounds");
            Button("Cadre et masque…", "frame");
            if (current?.PhotoId.HasValue == true) Button("Développer…", "lab");
            Button("Placement de la photo…", "placement");
            Button("Subdiviser…", "split");
            if (selected.Length > 1) { Button("Fusionner", "merge"); Button("Aligner / distribuer…", "align"); Button("Grouper", "group"); }
            Button(cell.Region.Locked ? "Déverrouiller la zone" : "Verrouiller la zone", "lockCell");
            Button("Ajouter une zone libre…", "addCell");
            Button("Retirer la photo", "clearPhoto");
            Button("Supprimer la zone", "deleteCell");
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
        form.Text("Les profils ICC, les extensions et les paramètres du pilote se règlent dans leurs menus respectifs.");
        if (!form.Show()) return;
        var delay = seconds.Int(0, 3600);
        if (delay is > 0 and < 5) throw new InvalidOperationException("Choisissez au moins cinq secondes.");
        var directory = folder.Text.Trim();
        if (directory.Length > 0 && !Directory.Exists(directory)) throw new DirectoryNotFoundException("Le dossier initial est introuvable.");
        var limit = recent.Int(1, 30);
        _prefs = _prefs with
        {
            AutosaveSeconds = delay, HistoryDepth = depth.Int(1, 500), InitialFolder = directory.Length == 0 ? null : Path.GetFullPath(directory),
            ReopenRecent = reopen.IsChecked == true, RecentLimit = limit, Recent = [.. (_prefs.Recent ?? []).Take(limit)],
            InterfaceScale = scale.Value(75, 130) / 100, ScreenScale = screen.Value(60, 160) / 100,
            PrintDpi = dpi.Int(72, 600)
        };
        _vm.History.Limit = _prefs.HistoryDepth;
        ChangeView(v => v with { GridStep = step.Value(.5, 100) });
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

    private void Help()
    {
        using var form = new Form(this, "Démarrage et raccourcis", 570, "Fermer");
        form.Text("Importez des photos avec Ctrl+I ou déposez vos fichiers. Sélectionnez-les dans la bande ou l’onglet Photos.");
        form.Text("Choisissez une grille ou un modèle puis cliquez sur Paginer. Glissez une ou plusieurs photos vers une zone. La première remplace le contenu de la zone, les suivantes occupent les zones libres.");
        form.Text("Cliquez sur une zone pour l’inspecter. Ctrl+clic ajoute une zone à la sélection. Glissez le cadre ou sa poignée pour le déplacer ou le redimensionner. Alt+glisser déplace le cadrage. Maj+glisser échange deux photos. Double-cliquez pour ouvrir Ajuster.");
        form.Text("Subdiviser crée des bandes imbriquées. Enregistrez la géométrie comme modèle pour la réutiliser. Ctrl+Z annule et Ctrl+Y rétablit.");
        form.Text("Dans Ajuster, choisissez la portée, modifiez la lumière ou la couleur et comparez avec l’original. AUTO propose des paramètres éditables.");
        form.Text("Glissez la poignée directement sur la photo en mode Séparateur. Effets et Dessin enregistrent des recettes réversibles.");
        form.Text("Ctrl+P ouvre l’aperçu d’impression. Choisissez le papier du pilote, la plage et l’échelle. Double-cliquez sur une photo pour la corriger. Fichier → Exporter les planches crée un PDF multipage ou un lot d’images.");
        form.Text("La molette zoome, le bouton du milieu déplace le canevas. Page précédente/suivante change de feuille. Ctrl+S enregistre et F11 bascule en plein écran.");
        form.Show();
    }

    private void Credits()
    {
        using var form = new Form(this, "À propos de CADRA", action: "Fermer");
        var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
        form.Add(new Image { Source = logo, Stretch = Stretch.Uniform, MaxWidth = 245, MaxHeight = 130,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 13) });
        form.Text("CADRA 0.3 · Seventh Moon Labs");
        form.Text("Composition photographique pour Windows. WPF et .NET, CommunityToolkit.Mvvm, SkiaSharp et MetadataExtractor.");
        form.Show();
    }
}
