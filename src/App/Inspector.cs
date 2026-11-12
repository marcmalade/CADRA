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
        using var form = new Form(this, "Préférences");
        var seconds = form.Number("Sauvegarde automatique (s, 0 = désactivée)", _prefs.AutosaveSeconds);
        var depth = form.Number("Profondeur de l’historique", _prefs.HistoryDepth);
        var step = form.Number("Pas de grille et magnétisme (mm)", Sheet.View.GridStep);
        if (!form.Show()) return;
        var delay = seconds.Int(0, 3600);
        if (delay is > 0 and < 5) throw new InvalidOperationException("Choisissez au moins cinq secondes.");
        _prefs = _prefs with { AutosaveSeconds = delay, HistoryDepth = depth.Int(1, 500) };
        _vm.History.Limit = _prefs.HistoryDepth;
        ChangeView(v => v with { GridStep = step.Value(.5, 100) });
        ConfigureTimer();
        PersistSettings();
    }

    private void Help()
    {
        using var form = new Form(this, "Démarrage et raccourcis", 570, "Fermer");
        form.Text("Importez des photos avec Ctrl+I ou déposez vos fichiers. Sélectionnez-les dans la bande ou l’onglet Photos.");
        form.Text("Choisissez une grille ou un modèle puis cliquez sur Paginer. Glissez une ou plusieurs photos vers une zone. La première remplace le contenu de la zone, les suivantes occupent les zones libres.");
        form.Text("Cliquez sur une zone pour l’inspecter. Ctrl+clic ajoute une zone à la sélection. Glissez le cadre ou sa poignée pour le déplacer ou le redimensionner. Alt+glisser déplace le cadrage. Maj+glisser échange deux photos. Double-cliquez pour les réglages du placement.");
        form.Text("Subdiviser crée des bandes imbriquées. Enregistrez la géométrie comme modèle pour la réutiliser. Ctrl+Z annule et Ctrl+Y rétablit.");
        form.Text("Dans Ajuster, choisissez la portée, modifiez la lumière ou la couleur et comparez avec l’original. AUTO propose des paramètres éditables.");
        form.Text("La molette zoome, le bouton du milieu déplace le canevas. Page précédente/suivante change de feuille. Ctrl+S enregistre et F11 bascule en plein écran.");
        form.Show();
    }

    private void Credits()
    {
        using var form = new Form(this, "À propos de CADRA", action: "Fermer");
        var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));
        form.Add(new Image { Source = logo, Stretch = Stretch.Uniform, MaxWidth = 245, MaxHeight = 130,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 13) });
        form.Text("CADRA 0.2 · Seventh Moon Labs");
        form.Text("Composition photographique pour Windows. WPF et .NET, CommunityToolkit.Mvvm, SkiaSharp et MetadataExtractor.");
        form.Show();
    }
}
