using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cadra.Core;
using Geometry = Cadra.Core.Geometry;
using Page = Cadra.Core.Page;

namespace Cadra;

internal sealed class ZoneInspector : StackPanel
{
    private sealed class Field(string name, TextBox box, double? initial, bool metric)
    {
        public string Name { get; } = name;
        public TextBox Box { get; } = box;
        public double? Initial { get; set; } = initial;
        public bool Metric { get; } = metric;
        public string Baseline { get; set; } = "";
        public bool Changed => Box.Text.Trim() != Baseline;
    }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(75) };
    private readonly List<Field> _metricFields = [];
    private readonly List<Action> _accept = [];
    private PlanUnits _units;
    private bool _ready, _synchronizing, _invalid;
    private Action? _apply;
    private object? _editControl;
    private object _gesture = new();

    internal Page Page { get; private set; }
    internal HashSet<Guid> Selection { get; }
    internal IReadOnlyDictionary<Guid, Photo> Photos { get; }
    internal int Dpi => _units.Dpi;

    public ZoneInspector(Page page, Cell[] selected, IReadOnlyDictionary<Guid, Photo> photos, PlanUnits units,
        Action<ZoneInspector, Page, object> commit, Action<bool> changeUnits)
    {
        Page = page;
        Selection = selected.Select(c => c.Id).ToHashSet();
        Photos = photos;
        _units = units;
        var editable = selected.Where(c => !c.Region.Locked && page.Placements.GetValueOrDefault(c.Id)?.Locked != true).ToArray();
        var names = selected.Select(c => PhotoFor(PlacementFor(c))?.Name ?? "Forme").ToArray();
        var heading = Label(names.Length == 1 ? names[0] : $"{names.Length} calques sélectionnés");
        heading.FontSize = 15;
        heading.FontWeight = FontWeights.SemiBold;
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.ToolTip = string.Join("\n", names);
        Children.Add(heading);

        string Info()
        {
            if (selected.Length > 1)
                return $"{editable.Length} modifiable(s)" + (editable.Length < selected.Length ? $" · {selected.Length - editable.Length} verrouillé(s)" : "");
            var cell = selected[0];
            var place = PlacementFor(cell);
            var photo = PhotoFor(place);
            var order = PageRenderer.LayerOrder(page).Where(c => page.Placements.GetValueOrDefault(c.Id) is { } p &&
                (p.PhotoId.HasValue || p.Layer is not null)).ToArray();
            var index = Array.FindIndex(order, c => c.Id == cell.Id);
            var rank = index >= 0 ? $"Z {index + 1}/{order.Length}" : "Zone";
            var dimensions = photo is null ? "" : $" · {photo.CutoutWidth:0} × {photo.CutoutHeight:0} px" +
                $" · {PageRenderer.FitPhoto(photo, place, cell.Inner, null).Dpi:0} DPI";
            return rank + dimensions + (editable.Length == 0 ? " · Verrouillé" : "");
        }
        var info = Label(Info());
        info.TextWrapping = TextWrapping.Wrap;
        info.Margin = new(0, 4, 0, 7);
        Children.Add(info);
        if (editable.Length == 0) return;

        var body = new StackPanel();
        var status = Label("");
        status.TextWrapping = TextWrapping.Wrap;
        status.Visibility = Visibility.Collapsed;
        Children.Add(status);
        Children.Add(body);

        var editableIds = editable.Select(c => c.Id).ToHashSet();
        Box[] Boxes() => Geometry.Cells(Page).Where(c => editableIds.Contains(c.Id)).Select(c => c.Bounds).ToArray();
        var box = ZoneBounds.Envelope(Boxes());
        var placementHeader = new DockPanel { Margin = new(0, 5, 0, 0) };
        var format = new ComboBox { ItemsSource = new[] { "mm", "px" }, SelectedIndex = units.Pixels ? 1 : 0,
            Width = 59, MinHeight = 26, ToolTip = $"Pixels de planche au DPI par défaut ({units.Dpi} DPI)." };
        AutomationProperties.SetName(format, "Unité du placement");
        DockPanel.SetDock(format, Dock.Right);
        placementHeader.Children.Add(format);
        placementHeader.Children.Add(Heading("Placement"));
        body.Children.Add(placementHeader);
        var x = Number("X", box.X, true);
        var y = Number("Y", box.Y, true);
        var width = Number("Largeur", box.W, true);
        var height = Number("Hauteur", box.H, true);
        body.Children.Add(Pair(x, y));
        body.Children.Add(Pair(width, height));
        var keep = new CheckBox { Content = "Conserver les proportions", Margin = new(0, 5, 0, 2) };
        keep.ToolTip = "Si les deux dimensions sont modifiées, la largeur définit l’échelle.";
        body.Children.Add(keep);
        var individual = new CheckBox { Content = "Même taille par calque", Margin = new(0, 0, 0, 3),
            ToolTip = "Applique largeur et hauteur à chaque calque. X et Y déplacent l’ensemble." };
        if (editable.Length > 1)
        {
            individual.Click += (_, _) =>
            {
                var byLayer = individual.IsChecked == true;
                var boxes = Boxes();
                var envelope = ZoneBounds.Envelope(boxes);
                Rebase(width, byLayer ? Common(boxes.Select(b => b.W)) : envelope.W);
                Rebase(height, byLayer ? Common(boxes.Select(b => b.H)) : envelope.H);
            };
            body.Children.Add(individual);
        }
        var exact = new CheckBox { Content = "Dimensions physiques fixes", IsChecked = true, Margin = new(0, 0, 0, 4),
            ToolTip = "Pour les changements de placement à venir. Décochez pour adapter la zone au format de la page." };

        var layers = editable.Select(c =>
        {
            var p = PlacementFor(c);
            return PageRenderer.EffectiveLayer(p, PhotoFor(p)) ?? LayerStyle.Framed;
        }).ToArray();
        var rotation = Number("Rotation (°)", Common(layers.Select(l => l.Rotation)));
        rotation.Box.ToolTip = "Fait pivoter chaque calque autour de son cadre.";
        body.Children.Add(SliderField(rotation, -180, 180, 0, 1));
        body.Children.Add(Heading("Aspect"));
        var opacity = Number("Opacité (%)", Common(layers.Select(l => l.Opacity * 100)));
        body.Children.Add(SliderField(opacity, 0, 100, 100, 1));
        var blend = Choices(body, "Fusion", new[] { "Normal", "Produit", "Écran", "Incrustation", "Obscurcir", "Éclaircir", "Différence" },
            Common(layers.Select(l => (int)l.Blend)));
        var edge = Choices(body, "Contour", new[] { "Net", "Fondu doux", "Spray" }, Common(layers.Select(l => (int)l.Edge)));
        var edgeWidth = Number("Transition", Common(layers.Select(l => l.EdgeWidth)), true);
        body.Children.Add(SliderField(edgeWidth, 0, 25, 2, .1));
        var backdrop = Flag(body, "Afficher le cadre", Common(layers.Select(l => l.Backdrop)));
        var fill = ColorField(body, "Fond", editable.Select(c => c.Style.Background));
        var stroke = ColorField(body, "Trait", editable.Select(c => c.Style.Stroke));
        var border = Number("Épaisseur du trait", Common(editable.Select(c => c.Style.Border)), true);
        body.Children.Add(Inline(border.Name, border.Box));

        var photoBody = new StackPanel();
        var placements = editable.Select(PlacementFor).Where(p => p.PhotoId.HasValue).ToArray();
        var fits = Enum.GetValues<FitMode>();
        var anchors = Enum.GetValues<Anchor>();
        var fit = Choices(photoBody, "Ajustement", ["Ajuster", "Remplir", "Recadrer", "Taille originale"], Common(placements.Select(p => (int)p.Fit)));
        var flip = Flag(photoBody, "Miroir horizontal", Common(placements.Select(p => p.Flip)));
        var zoom = Number("Zoom image (%)", Common(placements.Select(p => p.Zoom * 100)));
        photoBody.Children.Add(SliderField(zoom, 5, 400, 100, 1));
        var px = Number("Décalage X", Common(placements.Select(p => p.OffsetX)), true);
        var py = Number("Décalage Y", Common(placements.Select(p => p.OffsetY)), true);
        photoBody.Children.Add(Pair(px, py));
        var anchor = Choices(photoBody, "Ancrage", ["Centre", "Haut gauche", "Haut", "Haut droite", "Gauche", "Droite", "Bas gauche", "Bas", "Bas droite"],
            Common(placements.Select(p => (int)p.Anchor)));
        if (placements.Length > 0)
            body.Children.Add(new Expander { Header = "Image dans le cadre", Content = photoBody, Margin = new(0, 9, 0, 3) });
        body.Children.Add(exact);

        ZoneEdits Read() => new(new(Value(x, -page.Bleed), Value(y, -page.Bleed), Value(width, .01), Value(height, .01),
            keep.IsChecked == true, individual.IsChecked == true, exact.IsChecked == true),
            new(Value(rotation, -3600, 3600), Value(opacity, 0, 100) / 100, (LayerBlend?)blend(), (LayerEdge?)edge(),
                Value(edgeWidth, 0, 25), backdrop()), fill(), stroke(), Value(border, 0),
            fit() is { } f ? fits[f] : null, flip(), Value(zoom, 5, 10000) / 100, Value(px, -3600, 3600), Value(py, -3600, 3600),
            anchor() is { } a ? anchors[a] : null);

        void Apply()
        {
            _timer.Stop();
            try
            {
                var edits = Read();
                var next = edits.Apply(Page, Selection, photos);
                _invalid = false;
                status.Visibility = Visibility.Collapsed;
                if (ReferenceEquals(next, Page)) return;
                commit(this, next, _gesture);
                _synchronizing = true;
                try
                {
                    foreach (var accept in _accept) accept();
                    if (edits.Bounds.HasChanges)
                    {
                        var boxes = Boxes();
                        var result = ZoneBounds.Envelope(boxes);
                        Rebase(x, result.X);
                        Rebase(y, result.Y);
                        Rebase(width, individual.IsChecked == true ? Common(boxes.Select(b => b.W)) : result.W);
                        Rebase(height, individual.IsChecked == true ? Common(boxes.Select(b => b.H)) : result.H);
                    }
                }
                finally { _synchronizing = false; }
            }
            catch (InvalidDataException ex)
            {
                _invalid = true;
                status.Text = ex.Message;
                status.Foreground = new SolidColorBrush(Color.FromRgb(255, 180, 143));
                status.Visibility = Visibility.Visible;
            }
        }

        _apply = Apply;
        _timer.Tick += (_, _) => Apply();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.OriginalSource is not TextBox) return;
            e.Handled = true;
            Flush(endGesture: true);
        };
        format.SelectionChanged += (_, _) =>
        {
            if (!_ready) return;
            Flush(endGesture: true);
            var previous = _units;
            _units = _units with { Pixels = format.SelectedIndex == 1 };
            _synchronizing = true;
            foreach (var field in _metricFields)
            {
                var native = field.Box.Text;
                var dirty = field.Changed;
                field.Baseline = Format(field.Initial, true);
                field.Box.Text = !dirty ? field.Baseline : Parse(native, out var value)
                    ? Format(previous.Millimetres(value), true) : native;
                field.Box.ToolTip = FieldHelp(field);
            }
            _synchronizing = false;
            changeUnits(_units.Pixels);
        };
        Unloaded += (_, _) => _timer.Stop();
        _ready = true;

        Placement PlacementFor(Cell cell) => page.Placements.GetValueOrDefault(cell.Id) ?? new();
        Photo? PhotoFor(Placement p) => p.PhotoId is { } id ? photos.GetValueOrDefault(id) : null;
    }

    internal void Accept(Page page) => Page = page;

    internal void Flush(bool endGesture = false)
    {
        if (_timer.IsEnabled) _apply?.Invoke();
        if (endGesture)
        {
            _editControl = null;
            _gesture = new();
        }
    }

    private void Changed(object control)
    {
        if (!_ready || _synchronizing) return;
        if (!ReferenceEquals(control, _editControl))
        {
            _editControl = control;
            _gesture = new();
        }
        _timer.Stop();
        _timer.Start();
    }

    private Field Number(string name, double? initial, bool metric = false)
    {
        var input = new TextBox { MinWidth = 47, Padding = new(5, 2, 5, 2), MinHeight = 25, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        AutomationProperties.SetName(input, name);
        var field = new Field(name, input, initial, metric) { Baseline = Format(initial, metric) };
        input.Text = field.Baseline;
        input.ToolTip = FieldHelp(field);
        input.TextChanged += (_, _) => Changed(field);
        input.LostKeyboardFocus += (_, _) => RestoreInvalid(input, field.Baseline);
        _accept.Add(() =>
        {
            if (!field.Changed || !Parse(input.Text, out var n)) return;
            field.Initial = metric ? _units.Millimetres(n) : n;
            field.Baseline = input.Text.Trim();
        });
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down)) return;
            e.Handled = true;
            var step = field.Metric && !_units.Pixels ? .1 : 1;
            var n = Parse(input.Text, out var current) ? current : 0;
            input.Text = (n + (e.Key == Key.Up ? step : -step)).ToString("0.###", CultureInfo.CurrentCulture);
            input.SelectAll();
        };
        if (metric) _metricFields.Add(field);
        return field;
    }

    private void Rebase(Field field, double? newValue)
    {
        var dirty = field.Changed;
        field.Initial = newValue;
        field.Baseline = Format(newValue, field.Metric);
        if (!dirty && !NumericallySame(field.Box.Text, field.Baseline)) field.Box.Text = field.Baseline;
        if (!dirty) field.Baseline = field.Box.Text.Trim();
    }

    private static bool NumericallySame(string a, string b) => a.Trim() == b || Parse(a, out var x) && Parse(b, out var y) && x == y;

    private void RestoreInvalid(TextBox box, string accepted)
    {
        Flush(endGesture: true);
        if (!_invalid || box.Text.Trim() == accepted) return;
        _synchronizing = true;
        try { box.Text = accepted; }
        finally { _synchronizing = false; }
    }

    private string FieldHelp(Field field) => field.Metric
        ? $"{field.Name} · {(_units.Pixels ? $"pixels à {_units.Dpi} DPI" : "millimètres")} · ↑ et ↓ pour ajuster"
        : $"{field.Name} · ↑ et ↓ pour ajuster";

    private string Format(double? n, bool metric)
    {
        if (n is not { } value) return "—";
        var number = Math.Round(metric ? _units.Display(value) : value, 3);
        return number == 0 ? "0" : number.ToString("0.###", CultureInfo.CurrentCulture);
    }

    private static bool Parse(string value, out double result) => double.TryParse(value.Trim().Replace(',', '.'),
        NumberStyles.Float, CultureInfo.InvariantCulture, out result) && double.IsFinite(result);

    private double? Value(Field field, double min, double max = 3600)
    {
        if (!field.Changed) return null;
        if (!Parse(field.Box.Text, out var n) || field.Metric && _units.Pixels && n != Math.Truncate(n))
            throw new InvalidDataException($"{field.Name} · {(field.Metric && _units.Pixels ? "saisissez un pixel entier" : "saisissez un nombre")}.");
        var value = field.Metric ? _units.Millimetres(n) : n;
        if (value < min - 1e-8 || value > max + 1e-8)
            throw new InvalidDataException($"{field.Name} · valeur hors limites.");
        return value;
    }

    private UIElement Pair(Field left, Field right)
    {
        var row = new UniformGrid { Columns = 2 };
        var a = Inline(left.Name, left.Box);
        a.Margin = new(0, 2, 4, 2);
        row.Children.Add(a);
        row.Children.Add(Inline(right.Name, right.Box));
        return row;
    }

    private UIElement SliderField(Field field, double minimum, double maximum, double fallback, double step)
    {
        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = Math.Clamp(field.Initial ?? fallback, minimum, maximum),
            TickFrequency = step, SmallChange = step, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true,
            MinHeight = 19, Margin = new(0, 1, 0, 3), ToolTip = field.Name };
        AutomationProperties.SetName(slider, field.Name + " · curseur");
        var updating = false;
        slider.ValueChanged += (_, _) =>
        {
            if (updating) return;
            field.Box.Text = Format(slider.Value, field.Metric);
        };
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Flush(endGesture: true)));
        slider.LostKeyboardFocus += (_, _) => Flush(endGesture: true);
        field.Box.TextChanged += (_, _) =>
        {
            if (!Parse(field.Box.Text, out var n)) return;
            updating = true;
            slider.Value = field.Metric ? _units.Millimetres(n) : n;
            updating = false;
        };
        var stack = new StackPanel();
        stack.Children.Add(Inline(field.Name, field.Box, 63));
        stack.Children.Add(slider);
        return stack;
    }

    private Func<int?> Choices(Panel parent, string label, string[] entries, int? value)
    {
        var box = new ComboBox { ItemsSource = new[] { "—" }.Concat(entries), SelectedIndex = (value ?? -1) + 1, MinHeight = 26 };
        AutomationProperties.SetName(box, label);
        box.SelectionChanged += (_, _) => { Changed(box); Flush(endGesture: true); };
        parent.Children.Add(Inline(label, box, 120));
        int? Read() => box.SelectedIndex <= 0 || box.SelectedIndex - 1 == value ? null : box.SelectedIndex - 1;
        _accept.Add(() => value = Read() ?? value);
        return Read;
    }

    private Func<bool?> Flag(Panel parent, string label, bool? value)
    {
        var box = new CheckBox { Content = label, IsChecked = value, IsThreeState = value is null, Margin = new(0, 3, 0, 4) };
        box.Click += (_, _) => { Changed(box); Flush(endGesture: true); };
        parent.Children.Add(box);
        bool? Read() => box.IsChecked == value ? null : box.IsChecked;
        _accept.Add(() => { value = Read() ?? value; box.IsThreeState = value is null; });
        return Read;
    }

    private Func<string?> ColorField(Panel parent, string name, IEnumerable<string> colors)
    {
        var options = colors.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var start = options.Length == 1 ? options[0] : "—";
        var field = new TextBox { Text = start, MinHeight = 25, Padding = new(5, 2, 5, 2), ToolTip = "Couleur #RRGGBB ou #AARRGGBB" };
        AutomationProperties.SetName(field, name + " du cadre");
        var palette = new Button { Width = 23, Margin = new(3, 0, 0, 0), Padding = new(4) };
        AutomationProperties.SetName(palette, "Palette · " + name);
        var swatch = new Border { BorderThickness = new(1), BorderBrush = Brushes.Gray, Width = 13, Height = 13,
            Background = ParseColor(start) };
        palette.Content = swatch;
        palette.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = palette, Placement = PlacementMode.Bottom };
            foreach (var (title, color) in new[] { ("Blanc", "#FFFFFF"), ("Noir", "#111111"), ("Gris", "#808080"),
                ("Crème", "#F5F0E8"), ("Corail", "#EF5B63"), ("Lagon", "#239C9C"), ("Lavande", "#AC85D8") })
            {
                var item = new MenuItem { Header = title, Icon = new Border { Width = 12, Height = 12, Background = ParseColor(color) } };
                item.Click += (_, _) => field.Text = color;
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        field.TextChanged += (_, _) => { swatch.Background = ParseColor(field.Text); Changed(field); };
        field.LostKeyboardFocus += (_, _) => RestoreInvalid(field, start);
        var row = new DockPanel();
        DockPanel.SetDock(palette, Dock.Right);
        row.Children.Add(palette);
        row.Children.Add(field);
        parent.Children.Add(Inline(name, row, 120));
        string? Read() => field.Text.Trim() is var value && string.Equals(value, start, StringComparison.OrdinalIgnoreCase) ? null :
            ParseColor(value) is not null ? value.ToUpperInvariant() : throw new InvalidDataException($"{name} · indiquez une couleur #RRGGBB.");
        _accept.Add(() => start = Read() ?? start);
        return Read;
    }

    private static Brush? ParseColor(string hex)
    {
        if (hex.Length is not (7 or 9) || hex[0] != '#' || !hex[1..].All(Uri.IsHexDigit)) return null;
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    private DockPanel Inline(string text, UIElement content, double width = 69)
    {
        var row = new DockPanel { Margin = new(0, 2, 0, 2) };
        if (content is FrameworkElement element) element.MinWidth = element.MinWidth > 0 ? element.MinWidth : width;
        var label = Label(text);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new(0, 0, 4, 0);
        label.FontSize = 11;
        DockPanel.SetDock(label, Dock.Left);
        row.Children.Add(label);
        row.Children.Add(content);
        return row;
    }

    private TextBlock Label(string text) => new() { Text = text, Foreground = Brush("Muted"), FontSize = 12 };
    private TextBlock Heading(string text) => new() { Text = text, Foreground = Brush("Text"), FontSize = 13,
        FontWeight = FontWeights.SemiBold, Margin = new(0, 6, 0, 3) };
    private static Brush Brush(string resource) => (Brush)Application.Current.FindResource(resource);

    private static T? Common<T>(IEnumerable<T> values) where T : struct
    {
        var distinct = values.Distinct().Take(2).ToArray();
        return distinct.Length == 1 ? distinct[0] : null;
    }
}
