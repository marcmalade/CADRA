using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cadra.Core;
using Cadra.Lab;

namespace Cadra;

public partial class MainWindow
{
    private static readonly (CreativeEffect Effect, string Label)[] CreativeChoices =
    [
        (CreativeEffect.None, "Aucun"), (CreativeEffect.Negative, "Négatif / Inverser"), (CreativeEffect.Gradient, "Dégradé avec opacité"),
        (CreativeEffect.Duotone, "Deux tons"), (CreativeEffect.Posterize, "Postérisation"), (CreativeEffect.Halftone, "Trame d’impression"),
        (CreativeEffect.Tritone, "Trois tons"), (CreativeEffect.FourTone, "Quatre tons"), (CreativeEffect.Pearl, "Nacre"),
        (CreativeEffect.Iridescent, "Irisé"), (CreativeEffect.Diamond, "Diamant holographique"), (CreativeEffect.Sparkles, "Paillettes et éclats"),
        (CreativeEffect.Prism, "Prisme chromatique")
    ];

    private async Task CreativeDialog()
    {
        var target = EnsureTarget();
        if (!TryAnchor(out var photo, out var page, out var cell)) return;
        var project = _vm.Project;
        var settings = Settings(target);
        var resolved = Development.Resolve(project, photo, page, cell);
        var prior = settings.Creative ?? resolved.Creative ?? new();
        var input = await Work("Préparation de l’aperçu des effets…", () => LinearCodec.Decode(photo, 450));
        using var form = new Form(this, "Effets créatifs", 710);
        var options = new ListBox { ItemsSource = CreativeChoices.Select(e => e.Label).ToArray(), MinWidth = 180,
            MaxHeight = 245, SelectedIndex = Array.FindIndex(CreativeChoices, e => e.Effect == prior.Effect),
            Margin = new Thickness(0, 0, 10, 0) };
        var image = new Image { Height = 244, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Stretch };
        options.Loaded += (_, _) => { if (options.SelectedItem is { } selection) options.ScrollIntoView(selection); };
        var preview = new DockPanel();
        DockPanel.SetDock(options, Dock.Left);
        preview.Children.Add(options);
        preview.Children.Add(image);
        form.Add(preview);
        var amount = form.Number("Intensité (%)", prior.Amount * 100);
        var hue = form.Number("Décalage global de teinte (°)", resolved[Parameter.Hue]);
        var scale = form.Number("Échelle du motif", prior.Scale);
        var angle = form.Number("Angle du motif ou dégradé (°)", prior.Angle);
        var dark = form.Field("Ombres / Début du dégradé", $"#{prior.Dark:X8}");
        var mid = form.Field("Tons moyens", $"#{prior.Mid:X8}");
        var light = form.Field("Tons clairs / Fin du dégradé", $"#{prior.Light:X8}");
        var highlight = form.Field("Quatrième ton", $"#{prior.Highlight:X8}");
        var paletteHelp = new TextBlock { Text = "Couleurs #RRGGBB ou #AARRGGBB. AA règle l’opacité du dégradé.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
        form.Add(paletteHelp);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        form.Add(error);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(125) };
        timer.Tick += (_, _) => { timer.Stop(); UpdatePreview(); };
        options.SelectionChanged += (_, _) => { RefreshFields(); Queue(); };
        foreach (var field in new[] { amount.Box, hue.Box, scale.Box, angle.Box, dark, mid, light, highlight })
            field.TextChanged += (_, _) => Queue();
        RefreshFields();
        UpdatePreview();
        var confirmed = form.Show();
        timer.Stop();
        if (!confirmed) return;
        var next = Read();
        SetDevelopment(_ => next, "Effet créatif · " + CreativeChoices[Math.Max(0, options.SelectedIndex)].Label);

        void RefreshFields()
        {
            var effect = CreativeChoices[Math.Max(0, options.SelectedIndex)].Effect;
            var palette = effect is CreativeEffect.Gradient or CreativeEffect.Duotone or CreativeEffect.Tritone or CreativeEffect.FourTone or CreativeEffect.Halftone;
            var spatial = effect is CreativeEffect.Gradient or CreativeEffect.Halftone or CreativeEffect.Pearl or CreativeEffect.Iridescent or
                CreativeEffect.Diamond or CreativeEffect.Sparkles or CreativeEffect.Prism;
            Show(amount.Box, effect != CreativeEffect.None);
            Show(scale.Box, spatial || effect == CreativeEffect.Posterize);
            Show(angle.Box, spatial);
            Show(dark, palette);
            Show(mid, effect is CreativeEffect.Tritone or CreativeEffect.FourTone);
            Show(light, palette || effect == CreativeEffect.Sparkles);
            Show(highlight, effect == CreativeEffect.FourTone);
            paletteHelp.Visibility = palette || effect == CreativeEffect.Sparkles ? Visibility.Visible : Visibility.Collapsed;
        }

        static void Show(Control field, bool visible)
        {
            if (field.Parent is UIElement row) row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        static bool Visible(Control field) => field.Parent is not UIElement { Visibility: Visibility.Collapsed };

        DevelopSettings Read()
        {
            var effect = CreativeChoices[Math.Max(0, options.SelectedIndex)].Effect;
            var look = new CreativeLook(effect, Visible(amount.Box) ? amount.Value(0, 100) / 100 : prior.Amount,
                Visible(dark) ? ArtColor(dark.Text) : prior.Dark, Visible(mid) ? ArtColor(mid.Text) : prior.Mid,
                Visible(light) ? ArtColor(light.Text) : prior.Light, Visible(highlight) ? ArtColor(highlight.Text) : prior.Highlight,
                Visible(scale.Box) ? scale.Value(.2, 5) : prior.Scale, Visible(angle.Box) ? angle.Value(-180, 180) : prior.Angle);
            return settings.Set(Parameter.Hue, hue.Value(-180, 180)) with { Creative = look, Bypass = false };
        }
        void Queue() { timer.Stop(); timer.Start(); }
        void UpdatePreview()
        {
            try
            {
                var recipe = Development.Resolve(project, photo, page, cell, target, Read());
                using var bitmap = DevelopEngine.Encode(DevelopEngine.Apply(input, recipe), recipe);
                image.Source = LabBitmap(bitmap, photo.Turns);
                error.Text = "";
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or System.IO.IOException)
            {
                error.Text = ex.Message;
            }
        }
    }

    private async Task ArtworkDialog()
    {
        var target = EnsureTarget();
        if (!TryAnchor(out var photo, out var page, out var cell)) return;
        var copyLocked = target.Scope == DevelopScope.Occurrence && page is not null && cell is not null && Locked(page, cell);
        if (copyLocked)
        {
            target = new(DevelopScope.Source, photo.Id);
            page = null;
            cell = null;
        }
        var settings = Settings(target);
        var recipe = Development.Resolve(_vm.Project, photo, page, cell);
        var angle = target.Scope == DevelopScope.Occurrence && page is not null && cell is not null &&
            page.Placements.GetValueOrDefault(cell.Id) is { } placement
            ? PageRenderer.FitPhoto(photo, placement, cell.Inner, recipe).Angle : 90d * photo.Turns;
        using var source = await Work("Préparation de l’atelier…", () =>
        {
            var linear = LinearCodec.Decode(photo, 960);
            return LinearCodec.Encode(DevelopEngine.Apply(linear, recipe));
        });
        using var form = new Form(this, "Atelier de dessin", 880, copyLocked ? "Ajouter le dessin à la bibliothèque" : "Appliquer le dessin");
        if (copyLocked) form.Text("Ce placement est verrouillé. Le dessin sera appliqué à une nouvelle version de la photo source, en fin de bibliothèque.");
        var cutout = photo.Cutout;
        if (cutout?.Tiles is { Length: > 0 })
        {
            cutout = null;
            form.Text("Pour une mosaïque, dessinez sur l’image source. Les traits suivront les tuiles qui reprennent ces parties de l’image.");
        }
        var tools = new[] { "Sélection rectangulaire", "Pinceau / marqueur", "Aérosol", "Tampon de forme", "Gomme", "Remplissage", "Dégradé", "Texte", "Tampon de clonage" };
        var tool = form.Choice("Outil", tools, tools[1]);
        var tips = new[] { "Rond", "Carré", "Feutre biseauté", "Crayon", "Brosse sèche", "Pastel", "Étoile", "Diamant", "Cœur", "Feuille" };
        var tip = form.Choice("Forme", tips, tips[0]);
        var initial = settings.Artwork ?? recipe.Artwork;
        using var canvas = new ArtworkSurface(source, initial, angle, cutout) { Height = 360, Focusable = true,
            Cursor = Cursors.Cross, Margin = new Thickness(0, 7, 0, 5) };
        System.Windows.Automation.AutomationProperties.SetName(canvas, "Surface de dessin sur la photo");
        var controls = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        AddButton("Annuler le trait", canvas.Undo);
        AddButton("Rétablir le trait", canvas.Redo);
        AddButton("Désélectionner", canvas.ClearSelection);
        AddButton("Effacer le dessin", canvas.Clear);
        form.Add(controls);
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 18, Margin = new Thickness(0, 4, 0, 0) };
        form.Add(info);
        form.Add(canvas);
        var size = form.Number("Taille (% du petit côté)", 4);
        var opacity = form.Number("Opacité (%)", 85);
        var color = form.Field("Couleur", "#FFE7CE");
        var end = form.Field("Fin du dégradé", "#006F8BFF");
        var text = form.Field("Texte à placer", "");
        text.MaxLength = 500;
        text.ToolTip = "Choisissez Texte, saisissez le texte puis cliquez sur la photo pour le placer.";
        var palettes = new Dictionary<string, string[]>
        {
            ["Vives"] = ["#F72B42", "#FF8E21", "#F8ED37", "#3ACD59", "#12B8FF", "#A94EFF"],
            ["Pastel"] = ["#F3B2C4", "#F3C8A0", "#F0E7A7", "#AEDBC3", "#A9C9EC", "#C8B8EC"],
            ["Tons directs simulés RVB"] = ["#142331", "#1F6D70", "#6E2E5B", "#A13D38", "#C78032", "#D7BC77"],
            ["Neutres"] = ["#141414", "#444444", "#838383", "#B5B5B5", "#E9E9E9", "#FFFFFF"]
        };
        var palette = form.Choice("Nuancier", palettes.Keys, "Vives");
        var swatches = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        form.Add(swatches);
        canvas.Error = ex => info.Text = ex.Message;
        tool.SelectionChanged += (_, _) => RefreshToolFields();
        palette.SelectionChanged += (_, _) => ShowSwatches();
        ShowSwatches();
        RefreshToolFields();
        canvas.Tool = () =>
        {
            info.Text = "";
            if (tool.SelectedIndex <= 0) return null;
            var kind = (ArtTool)(tool.SelectedIndex - 1);
            if (kind == ArtTool.Text && string.IsNullOrWhiteSpace(text.Text)) throw new FormatException("Saisissez le texte à placer.");
            return new ArtMark(kind, (BrushTip)Math.Max(0, tip.SelectedIndex),
                kind is ArtTool.Eraser or ArtTool.Clone ? 0xFF000000 : ArtColor(color.Text),
                kind == ArtTool.Gradient ? ArtColor(end.Text) : 0,
                kind is ArtTool.Fill or ArtTool.Gradient ? .04 : size.Value(.1, 40) / 100, opacity.Value(0, 100) / 100, [],
                Text: kind == ArtTool.Text ? text.Text : null, Seed: Random.Shared.Next());
        };
        canvas.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) canvas.ClearSelection();
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key == Key.Z) canvas.Undo();
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key == Key.Y) canvas.Redo();
            else return;
            e.Handled = true;
        };
        if (!form.Show() || canvas.Marks == initial) return;
        if (copyLocked)
        {
            var before = _vm.Project;
            var state = CurrentState(target).Change(settings with { Artwork = canvas.Marks, Bypass = false }, "Atelier · dessin");
            var copy = PhotoVersions.AppendEdit(before, Development.Set(before, target, state), photo.Id, out var version);
            if (version is null) return;
            ProjectStore.Check(copy);
            SelectNewLibraryEntries([version.Id]);
            _vm.Change(copy);
            await Act("photos");
            Notice("Dessin ajouté à la bibliothèque · " + version.Name);
        }
        else SetDevelopment(s => s with { Artwork = canvas.Marks, Bypass = false }, "Atelier · dessin");

        void AddButton(string label, Action action)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 0, 4, 0) };
            button.Click += (_, _) => action();
            controls.Children.Add(button);
        }
        void ShowSwatches()
        {
            swatches.Children.Clear();
            if (palette.SelectedItem is not string family) return;
            foreach (var sample in palettes[family])
            {
                var argb = ArtColor(sample);
                var brush = new SolidColorBrush(Color.FromArgb(255, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
                var button = new Button { Content = new System.Windows.Shapes.Rectangle { Fill = brush, Width = 24, Height = 17 },
                    ToolTip = sample, Padding = new Thickness(4), Margin = new Thickness(3, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(button, "Couleur " + sample);
                button.Click += (_, _) => color.Text = sample;
                swatches.Children.Add(button);
            }
        }
        void RefreshToolFields()
        {
            var active = tool.SelectedIndex > 0;
            var kind = (ArtTool)(tool.SelectedIndex - 1);
            var colors = active && kind is not (ArtTool.Eraser or ArtTool.Clone);
            ShowRow(tip, kind is ArtTool.Brush or ArtTool.Stamp);
            ShowRow(color, colors);
            ShowRow(palette, colors);
            ShowRow(size.Box, active && kind is not (ArtTool.Fill or ArtTool.Gradient));
            ShowRow(opacity.Box, active);
            ShowRow(end, kind == ArtTool.Gradient);
            ShowRow(text, kind == ArtTool.Text);
            swatches.Visibility = colors ? Visibility.Visible : Visibility.Collapsed;
            info.Text = kind switch
            {
                ArtTool.Clone => "Alt+clic fixe la source du clonage. Tracez ensuite sur la zone à retoucher.",
                ArtTool.Text => "Saisissez le texte sous la photo, puis cliquez pour le placer.",
                _ => ""
            };
        }
        static void ShowRow(Control field, bool visible)
        {
            if (field.Parent is UIElement row) row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static uint ArtColor(string value)
    {
        var hex = value.Trim().TrimStart('#');
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color))
            throw new FormatException("Utilisez une couleur #RRGGBB ou #AARRGGBB.");
        return hex.Length == 6 ? color | 0xFF000000 : color;
    }
}
