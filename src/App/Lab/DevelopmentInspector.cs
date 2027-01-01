using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Cadra.Core;
using Cadra.Lab;

namespace Cadra;

public partial class MainWindow
{
    private readonly HashSet<DevelopmentSection> _openDevSections = [DevelopmentSection.Light];
    private bool _advancedDevelopment;
    private static readonly Dictionary<DevelopmentSection, Parameter[]> EssentialSettings = new()
    {
        [DevelopmentSection.Light] = [Parameter.Exposure, Parameter.Contrast, Parameter.Highlights, Parameter.Shadows],
        [DevelopmentSection.Color] = [Parameter.Temperature, Parameter.Tint, Parameter.Saturation],
        [DevelopmentSection.Detail] = [Parameter.Sharpness, Parameter.Clarity, Parameter.LumaDenoise]
    };
    private static readonly DevelopmentSection[] SectionOrder =
    [DevelopmentSection.Light, DevelopmentSection.Color, DevelopmentSection.Detail, DevelopmentSection.Effects,
        DevelopmentSection.Film, DevelopmentSection.Lut, DevelopmentSection.Geometry, DevelopmentSection.Hsl,
        DevelopmentSection.Mixer, DevelopmentSection.Mask];
    private (DevelopSettings Settings, DevelopmentSection? Section, LutSource? Lut)? _copiedDevelopment;

    private void BuildDevelopmentInspector()
    {
        _buildingDev = true;
        try
        {
            if (!TryAnchor(out var photo, out var page, out var cell))
            {
                Inspector.Children.Add(Label("Sélectionnez une photo"));
                return;
            }

            var target = Target();
            var settings = Settings(target);
            var editable = target.Scope != DevelopScope.Occurrence || cell is null || page is null || !Locked(page, cell);
            var recipe = Development.Resolve(_vm.Project, photo, page, cell, _draftTarget, _draft);
            if (!_inLab) Inspector.Children.Add(Label(photo.Name, true));
            var choices = new List<(DevelopScope Scope, string Name, bool Version)>();
            if (cell is not null) choices.Add((DevelopScope.Occurrence, "Cette occurrence", false));
            else if (_inLab) choices.Add((DevelopScope.Source, "Nouvelle version · bibliothèque", true));
            choices.Add((DevelopScope.Source, "Source partagée", false));
            if (cell?.Region.Group is not null) choices.Add((DevelopScope.Group, "Groupe", false));
            choices.Add((DevelopScope.Document, "Document", false));
            var versionMode = _inLab && _photoEdition.HasValue;
            var scope = new ComboBox { ItemsSource = choices.Select(c => c.Name),
                SelectedIndex = choices.FindIndex(c => c.Scope == target.Scope && c.Version == versionMode),
                Margin = new Thickness(0, 0, 0, 5), ToolTip = "Portée des modifications" };
            System.Windows.Automation.AutomationProperties.SetName(scope, "Portée des réglages");
            scope.SelectionChanged += (_, _) =>
            {
                if (_buildingDev || scope.SelectedIndex < 0) return;
                var choice = choices[scope.SelectedIndex];
                Safely(CommitDraft);
                if (TryAnchor(out var viewed, out _, out var occurrence))
                {
                    if (choice.Version && !_photoEdition.HasValue) _photoEdition = (viewed.Id, null);
                    else if (!choice.Version && _photoEdition.HasValue)
                    {
                        if (occurrence is null) _labAnchor = new(DevelopScope.Source, viewed.Id);
                        _photoEdition = null;
                    }
                }
                _developScope = choice.Scope;
                RefreshInspector();
                RefreshLabPreview();
            };
            Inspector.Children.Add(scope);
            if (!editable) Inspector.Children.Add(Label("Occurrence verrouillée"));
            var content = new StackPanel { IsEnabled = editable };
            Inspector.Children.Add(content);
            var active = new CheckBox { Content = "Développement actif", IsChecked = !settings.Bypass,
                Margin = new Thickness(0, 4, 0, 7) };
            active.Click += (_, _) => Safely(() => SetDevelopment(s => s with { Bypass = active.IsChecked != true }, "Activation du développement"));
            content.Children.Add(active);

            if (!_inLab)
            {
                var quick = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
                quick.Children.Add(DevButton("Agrandir", "lab"));
                quick.Children.Add(DevButton("AUTO", "autoNatural"));
                quick.Children.Add(DevButton("LUTs…", "lutLibrary"));
                content.Children.Add(quick);
            }
            else
            {
                _histogram = new LabHistogram { Height = 54, Margin = new Thickness(0, 2, 0, 8) };
                _histogram.Set(_lastAnalysis);
                content.Children.Add(_histogram);
            }

            if (settings.AutoLabel is { Length: > 0 })
                content.Children.Add(SliderRow($"AUTO {settings.AutoLabel.ToUpperInvariant()} (%)", 0, 100, 1, 100, settings.AutoAmount * 100,
                    value => QueueDraft(target, s => s with { AutoAmount = value / 100 }, "Intensité AUTO")));

            if (recipe.Lut is { Id: not null } lut)
            {
                content.Children.Add(Label(recipe.LutAsset?.Name ?? "LUT du projet"));
                content.Children.Add(SliderRow("Intensité LUT (%)", 0, 100, 1, 100, lut.Strength * 100,
                    value => QueueDraft(target, s => s with { Lut = (s.Lut ?? lut) with { Strength = value / 100 } }, "Intensité de la LUT")));
                var enabled = new CheckBox { Content = "LUT active", IsChecked = lut.Enabled, Margin = new Thickness(0, 3, 0, 6) };
                enabled.Click += (_, _) => Safely(() => SetDevelopment(s => s with
                    { Lut = (s.Lut ?? lut) with { Enabled = enabled.IsChecked == true } }, "Activation de la LUT"));
                content.Children.Add(enabled);
            }
            if (settings.Film is { Length: > 0 } film) content.Children.Add(Label(film));
            if (!_inLab)
            {
                foreach (var id in new[] { Parameter.Exposure, Parameter.Temperature, Parameter.Shadows, Parameter.Sharpness })
                    content.Children.Add(ParameterRow(Parameters.ById[id], target, settings, recipe));
                return;
            }

            var advanced = new CheckBox { Content = "Réglages avancés", IsChecked = _advancedDevelopment, Margin = new Thickness(0, 3, 0, 10),
                ToolTip = "Affiche aussi toutes les catégories et les réglages fins, sans changer la recette." };
            advanced.Click += (_, _) =>
            {
                _advancedDevelopment = advanced.IsChecked == true;
                Safely(CommitDraft);
                RefreshInspector();
            };
            content.Children.Add(advanced);

            foreach (var section in SectionOrder.Where(s => _advancedDevelopment || EssentialSettings.ContainsKey(s)))
            {
                var expander = new Expander
                {
                    Header = SectionLabel(section), IsExpanded = _openDevSections.Contains(section),
                    Foreground = (Brush)FindResource("Text"), Margin = new Thickness(0, 0, 0, 4),
                    BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(1, 3, 0, 3)
                };
                void Populate()
                {
                    if (expander.Content is not null) return;
                    var list = new StackPanel();
                    if (_advancedDevelopment && section == DevelopmentSection.Light) list.Children.Add(DevButton("Courbes et niveaux…", "curves"));
                    if (section == DevelopmentSection.Film) list.Children.Add(DevButton("Choisir un profil…", "films"));
                    if (section == DevelopmentSection.Lut)
                    {
                        list.Children.Add(DevButton("Bibliothèque…", "lutLibrary"));
                        var order = new ComboBox { ItemsSource = new[] { "LUT après correction", "LUT avant correction" },
                            SelectedIndex = recipe.Lut?.Order == LutOrder.BeforeCorrection ? 1 : 0,
                            IsEnabled = recipe.Lut is not null, Margin = new Thickness(0, 3, 0, 5) };
                        order.SelectionChanged += (_, _) =>
                        {
                            if (recipe.Lut is { } activeLut && !_buildingDev)
                                Safely(() => SetDevelopment(s => s with { Lut = (s.Lut ?? activeLut) with { Order = (LutOrder)order.SelectedIndex } }, "Ordre de la LUT"));
                        };
                        list.Children.Add(order);
                    }
                    if (section == DevelopmentSection.Mask)
                    {
                        var mask = new ComboBox { ItemsSource = new[] { "Aucun masque", "Radial", "Dégradé linéaire", "Luminance" },
                            SelectedIndex = (int)recipe.Mask, Margin = new Thickness(0, 3, 0, 5) };
                        mask.SelectionChanged += (_, _) =>
                        {
                            if (!_buildingDev) Safely(() => SetDevelopment(s => s with { Mask = (MaskKind)mask.SelectedIndex }, "Masque de développement"));
                        };
                        list.Children.Add(mask);
                    }
                    var essential = EssentialSettings.GetValueOrDefault(section) ?? [];
                    var specs = essential.Select(p => Parameters.ById[p]);
                    if (_advancedDevelopment) specs = specs.Concat(Parameters.All.Where(p => p.Section == section && !essential.Contains(p.Id)));
                    foreach (var spec in specs)
                        list.Children.Add(ParameterRow(spec, target, settings, recipe));
                    var reset = new Button { Content = "Réinitialiser la section", Margin = new Thickness(0, 4, 0, 5) };
                    reset.Click += (_, _) => Safely(() => SetDevelopment(s => s.Reset(section), SectionLabel(section) + " · réinitialisé"));
                    list.Children.Add(reset);
                    expander.Content = list;
                }
                if (expander.IsExpanded) Populate();
                expander.Expanded += (_, _) => { _openDevSections.Add(section); Populate(); };
                expander.Collapsed += (_, _) => _openDevSections.Remove(section);
                content.Children.Add(expander);
            }

            if (_advancedDevelopment)
            {
                var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                actions.Children.Add(DevButton("Copier…", "copyDev"));
                actions.Children.Add(DevButton("Coller…", "pasteDev"));
                actions.Children.Add(DevButton("Variantes…", "variants"));
                actions.Children.Add(DevButton("Tout réinitialiser", "resetDev"));
                content.Children.Add(actions);
            }
        }
        finally { _buildingDev = false; }
    }

    private TextBlock Label(string text, bool heading = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
        FontSize = heading ? 14 : 12, Margin = new Thickness(0, 0, 0, 5),
        Foreground = (Brush)FindResource(heading ? "Text" : "Muted")
    };

    private Button DevButton(string label, string action)
    {
        var b = new Button { Content = label, Tag = action, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(7, 4, 7, 4) };
        b.Click += ActionClick;
        return b;
    }

    private FrameworkElement ParameterRow(ParameterSpec spec, DevelopTarget target, DevelopSettings settings, ResolvedDevelopment recipe) =>
        SliderRow(spec.Label, spec.Min, spec.Max, spec.Step, spec.Neutral, recipe[spec.Id],
            value => QueueDraft(target, s => s.Set(spec.Id, value).Enable(spec.Id, true).WithActive(), spec.Label),
            settings.Disabled?.Contains(spec.Id) != true,
            on => Safely(() => SetDevelopment(s => s.Enable(spec.Id, on), spec.Label + (on ? " · actif" : " · désactivé"))));

    private FrameworkElement SliderRow(string name, double min, double max, double step, double neutral, double initial,
        Action<double> changed, bool? active = null, Action<bool>? enable = null)
    {
        var outer = new DockPanel { Margin = new Thickness(0, 1, 0, 5), LastChildFill = true };
        var caption = new TextBlock { Text = name, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 1) };
        DockPanel.SetDock(caption, Dock.Top);
        outer.Children.Add(caption);
        if (active.HasValue)
        {
            var on = new CheckBox { IsChecked = active.Value, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Activer {name}", Margin = new Thickness(1, 0, 4, 0) };
            System.Windows.Automation.AutomationProperties.SetName(on, "Activer " + name);
            on.Click += (_, _) => enable?.Invoke(on.IsChecked == true);
            DockPanel.SetDock(on, Dock.Left);
            outer.Children.Add(on);
        }
        var number = new TextBox { Text = FormatValue(initial, step), Width = 52, MinHeight = 22, Padding = new Thickness(4, 2, 4, 2),
            HorizontalContentAlignment = HorizontalAlignment.Right, FontSize = 11, Margin = new Thickness(5, 0, 0, 0),
            IsEnabled = active != false };
        System.Windows.Automation.AutomationProperties.SetName(number, name + " · valeur");
        DockPanel.SetDock(number, Dock.Right);
        outer.Children.Add(number);
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 8,
            Value = Math.Clamp(initial, min, max), IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Double-clic pour réinitialiser", IsEnabled = active != false, Focusable = true };
        System.Windows.Automation.AutomationProperties.SetName(slider, name);
        outer.Children.Add(slider);
        var loading = false;
        slider.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { e.Handled = true; slider.Value = neutral; return; }
            _sliderHeld = true;
        };
        slider.PreviewMouseLeftButtonUp += (_, _) => { _sliderHeld = false; };
        slider.LostMouseCapture += (_, _) => { _sliderHeld = false; };
        slider.ValueChanged += (_, e) =>
        {
            if (loading || _buildingDev) return;
            var value = Math.Clamp(Math.Round(e.NewValue / step) * step, min, max);
            number.Text = FormatValue(value, step);
            Safely(() => changed(value));
        };
        void Accept()
        {
            if (_buildingDev || loading) return;
            if (double.TryParse(number.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                double.IsFinite(value))
            {
                value = Math.Clamp(value, min, max);
                loading = true;
                var original = slider.Value;
                slider.Value = value;
                loading = false;
                number.Text = FormatValue(value, step);
                if (Math.Abs(original - value) > 1e-6) Safely(() => changed(value));
            }
            else number.Text = FormatValue(slider.Value, step);
        }
        number.LostKeyboardFocus += (_, _) => Accept();
        number.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Accept(); } };
        return outer;
    }

    private static string FormatValue(double value, double step) =>
        value.ToString(step >= 1 ? "0" : step >= .1 ? "0.#" : "0.##", CultureInfo.CurrentCulture);

    private static string SectionLabel(DevelopmentSection section) => section switch
    {
        DevelopmentSection.Light => "Lumière", DevelopmentSection.Color => "Couleur", DevelopmentSection.Hsl => "HSL par couleur",
        DevelopmentSection.Mixer => "Mélangeur RVB et N&B", DevelopmentSection.Detail => "Détail", DevelopmentSection.Geometry => "Optique et géométrie",
        DevelopmentSection.Effects => "Effets", DevelopmentSection.Film => "Argentique", DevelopmentSection.Lut => "LUT et corrections finales",
        _ => "Masque"
    };

    private void CurveDialog()
    {
        var target = EnsureTarget();
        var settings = Settings(target);
        using var form = new Form(this, "Courbes et niveaux", 460);
        var channels = new[] { "Luminance", "Rouge", "Vert", "Bleu" };
        var channel = form.Choice("Courbe", channels, channels[0]);
        var graph = new CurveGraph { Height = 134, Margin = new Thickness(0, 6, 0, 4) };
        form.Add(graph);
        form.Text("Une paire X ; Y en pourcentage par ligne.");
        var field = new TextBox { AcceptsReturn = true, MinHeight = 93, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        form.Add(field);
        var black = form.Number("Point noir (%)", settings.Values?.GetValueOrDefault(Parameter.BlackPoint) ?? 0);
        var white = form.Number("Point blanc (%)", settings.Values?.GetValueOrDefault(Parameter.WhitePoint, 100) ?? 100);
        var automatic = form.Flag("Niveaux automatiques sur les percentiles 5 et 95", false);
        var reset = form.Flag("Réinitialiser cette courbe", false);
        var original = settings.Curves ?? ImmutableDictionary<CurveChannel, ImmutableArray<CurvePoint>>.Empty;
        var edits = new Dictionary<CurveChannel, string>();
        var selected = CurveChannel.Luminance;
        string TextFor(CurveChannel c)
        {
            var points = original.GetValueOrDefault(c);
            if (points.IsDefaultOrEmpty) points = [new(0, 0), new(.25, .25), new(.5, .5), new(.75, .75), new(1, 1)];
            return string.Join('\n', points.Select(x => $"{x.X * 100:0.###}; {x.Y * 100:0.###}"));
        }
        field.Text = TextFor(selected);
        void Draw()
        {
            try { graph.Set(ParseCurve(field.Text)); }
            catch (InvalidDataException) { }
        }
        Draw();
        field.TextChanged += (_, _) => Draw();
        channel.SelectionChanged += (_, _) =>
        {
            edits[selected] = field.Text;
            selected = (CurveChannel)channel.SelectedIndex;
            field.Text = edits.GetValueOrDefault(selected) ?? TextFor(selected);
        };
        if (!form.Show()) return;
        edits[selected] = field.Text;
        var updated = original;
        foreach (var (curve, text) in edits)
            updated = updated.SetItem(curve, reset.IsChecked == true && curve == selected ? [] : ParseCurve(text));
        var b = black.Value(0, 35);
        var w = white.Value(55, 100);
        if (automatic.IsChecked == true)
        {
            var photo = _vm.Photos[target.PhotoId];
            var stats = AutoEnhance.Analyze(LinearCodec.Decode(photo, 480));
            b = Math.Clamp(stats.P05 * 100 - 2, 0, 20);
            w = Math.Clamp(stats.P95 * 100 + 3, 70, 100);
        }
        SetDevelopment(s => (s with { Curves = updated }).Set(Parameter.BlackPoint, b).Set(Parameter.WhitePoint, w), "Courbes et niveaux");
    }

    private static ImmutableArray<CurvePoint> ParseCurve(string text)
    {
        var items = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (items.Length is < 2 or > 32) throw new InvalidDataException("Une courbe contient 2 à 32 points.");
        double Number(string x)
        {
            if (!double.TryParse(x.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ||
                !double.IsFinite(v) || v is < 0 or > 100)
                throw new InvalidDataException("Une valeur de courbe doit être comprise entre 0 et 100.");
            return v / 100;
        }
        var points = items.Select(line =>
        {
            var parts = line.Split(';');
            if (parts.Length != 2) throw new InvalidDataException("Utilisez une ligne X ; Y par point.");
            return new CurvePoint(Number(parts[0]), Number(parts[1]));
        }).ToImmutableArray();
        if (points.Zip(points.Skip(1)).Any(p => p.First.X >= p.Second.X))
            throw new InvalidDataException("Les X doivent être strictement croissants.");
        return points;
    }

    private void VariantDialog()
    {
        var target = EnsureTarget();
        var state = CurrentState(target);
        var variants = state.Variants ?? [];
        var history = state.History ?? [];
        using var form = new Form(this, "Variantes et historique", 510);
        var label = form.Field("Nom de la nouvelle variante", $"Variante {variants.Length + 1}");
        var action = form.Choice("Action", new[] { "Créer une variante", "Appliquer une variante", "Comparer avec une variante",
            "Revenir à l’original dans le comparateur", "Restaurer une révision", "Supprimer une variante" }, "Créer une variante");
        var choices = variants.Select(v => v.Name).ToArray();
        var select = form.Choice("Variante", choices, choices.FirstOrDefault() ?? "");
        var revisions = history.Select(r => $"{r.Date:HH:mm:ss} · {r.Label}").ToArray();
        var revision = form.Choice("Révision", revisions, revisions.LastOrDefault() ?? "");
        if (!form.Show()) return;
        var chosen = select.SelectedIndex >= 0 ? variants[select.SelectedIndex] : null;
        switch (action.SelectedIndex)
        {
            case 0:
                if (variants.Length >= 32 || string.IsNullOrWhiteSpace(label.Text)) throw new InvalidDataException("Nom requis ou limite de 32 variantes atteinte.");
                _vm.Change(Development.Set(_vm.Project, target, state with
                    { Variants = variants.Add(new(Guid.NewGuid(), label.Text.Trim(), state.Settings)) }));
                Notice("Variante enregistrée");
                break;
            case 1 when chosen is not null: SetDevelopment(_ => chosen.Settings, "Variante · " + chosen.Name); break;
            case 2 when chosen is not null:
                _compareVariant = chosen.Settings;
                _inLab = true;
                SetCompareMode(1);
                Refresh();
                break;
            case 3: _compareVariant = null; RefreshLabPreview(); break;
            case 4 when revision.SelectedIndex >= 0:
                SetDevelopment(_ => history[revision.SelectedIndex].Settings, "Révision restaurée");
                break;
            case 5 when chosen is not null:
                _vm.Change(Development.Set(_vm.Project, target, state with { Variants = variants.Remove(chosen) }));
                break;
        }
    }

    private void CopyDevelopment()
    {
        var target = EnsureTarget();
        using var form = new Form(this, "Copier les réglages");
        var choices = new[] { "Tous les réglages" }.Concat(Enum.GetValues<DevelopmentSection>().Select(SectionLabel)).ToArray();
        var select = form.Choice("Contenu", choices, choices[0]);
        if (form.Show())
        {
            var settings = Settings(target);
            var lut = settings.Lut?.Id is { } id ? _vm.Project.Luts?.GetValueOrDefault(id) : null;
            _copiedDevelopment = (settings, select.SelectedIndex == 0 ? null : (DevelopmentSection)(select.SelectedIndex - 1), lut);
            Notice("Réglages copiés");
        }
    }

    private void PasteDevelopment()
    {
        if (_copiedDevelopment is not { } copy) { Notice("Aucun réglage copié"); return; }
        var target = EnsureTarget();
        using var form = new Form(this, "Coller les réglages");
        var choices = new[] { "Photo active", "Sélection", "Page active", "Tout le document" };
        var range = form.Choice("Appliquer à", choices, choices[0]);
        if (!form.Show()) return;
        var project = _vm.Project;
        if ((copy.Section is null or DevelopmentSection.Lut) && copy.Lut is { } lut)
            project = project with { Luts = (project.Luts ?? ImmutableDictionary<string, LutSource>.Empty).SetItem(lut.Id, lut) };
        var targets = Targets(target, range.SelectedIndex).Distinct().ToArray();
        foreach (var t in targets)
        {
            var prior = Development.Get(project, t) ?? DevelopState.New;
            var next = copy.Section is { } section ? MergeSection(prior.Settings, copy.Settings, section) : copy.Settings;
            project = Development.Set(project, t, prior.Change(next, "Réglages collés"));
        }
        ChangePhotoEdits(project, targets);
        Notice("Réglages collés");
    }

    private static DevelopSettings MergeSection(DevelopSettings destination, DevelopSettings source, DevelopmentSection section)
    {
        var ids = Parameters.All.Where(p => p.Section == section).Select(p => p.Id).ToHashSet();
        var result = destination.Reset(section);
        var values = result.Values ?? ImmutableDictionary<Parameter, double>.Empty;
        foreach (var (key, value) in source.Values ?? [])
            if (ids.Contains(key))
            {
                var neutral = Parameters.ById[key].Neutral;
                values = values.SetItem(key, source.AutoKeys?.Contains(key) == true ? neutral + (value - neutral) * source.AutoAmount : value);
            }
        return result with
        {
            Values = values,
            Disabled = (result.Disabled ?? ImmutableHashSet<Parameter>.Empty).Union((source.Disabled ?? []).Where(ids.Contains)),
            Curves = section == DevelopmentSection.Light ? source.Curves : result.Curves,
            Lut = section == DevelopmentSection.Lut ? source.Lut : result.Lut,
            Film = section == DevelopmentSection.Film ? source.Film : result.Film,
            Mask = section == DevelopmentSection.Mask ? source.Mask : result.Mask,
            Creative = section == DevelopmentSection.Effects ? source.Creative : result.Creative,
            Artwork = section == DevelopmentSection.Effects ? source.Artwork : result.Artwork
        };
    }
}

internal static class DevSettingsExtensions
{
    public static DevelopSettings WithActive(this DevelopSettings s) => s with { Bypass = false };
}

public sealed class LabHistogram : FrameworkElement
{
    private ImageAnalysis? _analysis;
    public void Set(ImageAnalysis? analysis) { _analysis = analysis; InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        d.DrawRectangle(new SolidColorBrush(Color.FromRgb(31, 31, 31)), null, new Rect(0, 0, w, h));
        if (_analysis is null || w <= 0 || h <= 0) return;
        var top = Math.Max(1, _analysis.Luminance.Order().ElementAt(249));
        void Draw(int[] bins, byte intensity, double line)
        {
            var shape = new StreamGeometry();
            using (var c = shape.Open())
            {
                c.BeginFigure(new(0, h), false, false);
                for (var i = 0; i < bins.Length; i++)
                    c.LineTo(new(w * i / (bins.Length - 1), h - Math.Min(h - 2, (h - 2) * Math.Sqrt((double)bins[i] / top))), true, false);
            }
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(intensity, intensity, intensity)), line);
            d.DrawGeometry(null, pen, shape);
        }
        Draw(_analysis.Red, 97, .7); Draw(_analysis.Green, 133, .7); Draw(_analysis.Blue, 166, .7);
        Draw(_analysis.Luminance, 237, 1.15);
    }
}

internal sealed class CurveGraph : FrameworkElement
{
    private ImmutableArray<CurvePoint> _points = [];
    public void Set(ImmutableArray<CurvePoint> points) { _points = points; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        d.DrawRectangle(new SolidColorBrush(Color.FromRgb(32, 32, 32)), new Pen(Brushes.DimGray, 1), new Rect(0, 0, w, h));
        for (var i = 1; i < 4; i++)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(70, 70, 70)), .7);
            d.DrawLine(pen, new(w * i / 4, 0), new(w * i / 4, h));
            d.DrawLine(pen, new(0, h * i / 4), new(w, h * i / 4));
        }
        var line = new Pen(Brushes.WhiteSmoke, 1);
        for (var i = 0; i < _points.Length; i++)
        {
            var p = _points[i];
            var a = new Point(p.X * w, (1 - p.Y) * h);
            d.DrawEllipse(Brushes.WhiteSmoke, null, a, 2.3, 2.3);
            if (i > 0) d.DrawLine(line, new(_points[i - 1].X * w, (1 - _points[i - 1].Y) * h), a);
        }
    }
}
