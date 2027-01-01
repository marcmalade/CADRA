using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Cadra.Core;
using Microsoft.Win32;
using SkiaSharp;

namespace Cadra.Preparation;

public sealed partial class PatternWindow : Window
{
    private sealed record ExamplePlan(string Name, PatternRecipe Recipe) { public override string ToString() => Name; }
    private sealed record SavedItem(CutoutPatternPreset Model) { public string Label => (Model.Favorite ? "★ " : "") + Model.Name; }
    private static readonly string[] Modes =
        ["Bandes horizontales", "Bandes verticales", "Mosaïque", "Formes imbriquées", "Spirale", "Rosace"];
    private static readonly ExamplePlan[] Examples =
    [
        new("Bandes Fibonacci", new(PatternGeometry.Horizontal, 6, 3, "fib(i)", Gap: .8)),
        new("Bandes exponentielles", new(PatternGeometry.Vertical, 9, 3, "exp(2*t)", Gap: .8)),
        new("Trame à racine carrée", new(PatternGeometry.Mosaic, 4, 6, "sqrt(i)", Gap: .7, ColumnFormula: "1+sqrt(i)/3")),
        new("Mosaïque · permutation d’or", new(PatternGeometry.Mosaic, 4, 5, "1+.65*abs(sin(pi*i/3))",
            "fract(i*phi)", Gap: 1, ColumnFormula: "1+.8*triangle(i/3)")),
        new("Mosaïque · modulo et miroir", new(PatternGeometry.Mosaic, 4, 6, "1+mod(i,3)/3",
            "mod(i*7,n)", Gap: .7)),
        new("Découpes imbriquées · rapport d’or", new(PatternGeometry.Nest, 6, 3, "phi^(1-i)", Alternate: true)),
        new("Spirale · angle d’or", new(PatternGeometry.Spiral, 12, 3, "sqrt(i)", "i*goldenangle")),
        new("Rosace · neuf pétales", new(PatternGeometry.Rosette, 9, 3, "1+.4*sin(t*tau)", "(i-1)*360/n"))
    ];

    private readonly SKBitmap _source;
    private readonly PhotoCutout _base;
    private readonly string _path;
    private readonly double _aspect;
    private readonly int _turns;
    private readonly DispatcherTimer _timer;
    private CutoutMask _seed;
    private List<CutoutPatternPreset> _models = [];
    private bool _sync;
    private TextBox? _formulaEditor;
    public bool Separate { get; private set; }
    public CutoutMask Seed => _seed;
    public PatternRecipe? Recipe { get; private set; }
    public ImmutableArray<CutoutTile> Pieces { get; private set; }

    public PatternWindow(Window owner, SKBitmap bitmap, PhotoCutout cutout, CutoutMask seed, string presetPath, double sourceAspect, int turns,
        GeneratedPattern? current = null)
    {
        Owner = owner;
        _source = bitmap;
        _base = cutout;
        _seed = seed with { Operation = CutoutOperation.Add };
        _path = presetPath;
        _turns = turns;
        _aspect = sourceAspect * cutout.Crop.Aspect;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        _timer.Tick += (_, _) => { _timer.Stop(); RefreshPreview(); };
        InitializeComponent();
        Chrome.SetDark(this);
        Example.ItemsSource = Examples;
        Kind.ItemsSource = Modes;
        if (current is null) Example.SelectedIndex = 0;
        else
        {
            _seed = current.Seed;
            Use(current.Recipe);
        }
        if (File.Exists(_path))
        {
            try { _models = ProjectStore.ReadJson<List<CutoutPatternPreset>>(_path); }
            catch (Exception ex) when (ex is IOException or FormatException or System.Text.Json.JsonException)
            {
                Status.Text = "Impossible de lire les modèles enregistrés.";
            }
        }
        RefreshSaved();
        Closed += (_, _) => _timer.Stop();
    }

    private void ExampleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync && Example.SelectedItem is ExamplePlan example) Use(example.Recipe);
    }

    private void Use(PatternRecipe recipe)
    {
        _sync = true;
        try
        {
            Kind.SelectedIndex = (int)recipe.Geometry;
            CountBox.Text = recipe.Count.ToString(CultureInfo.CurrentCulture);
            ColumnsBox.Text = recipe.Columns.ToString(CultureInfo.CurrentCulture);
            SizeFormula.Text = recipe.SizeFormula;
            OrderFormula.Text = recipe.OrderFormula;
            ColumnFormula.Text = recipe.ColumnFormula;
            WidthBox.Text = Format(recipe.ReferenceWidth);
            GapBox.Text = Format(recipe.Gap);
            StepBox.Text = Format(recipe.Step);
            Alternate.IsChecked = recipe.Alternate;
        }
        finally { _sync = false; }
        UpdateOptions();
        RefreshPreview();
    }

    private void UpdateOptions()
    {
        var geometry = (PatternGeometry)Kind.SelectedIndex;
        var mosaic = geometry == PatternGeometry.Mosaic;
        ColumnCount.Visibility = ColumnFields.Visibility = mosaic ? Visibility.Visible : Visibility.Collapsed;
        Physical.Visibility = geometry is PatternGeometry.Horizontal or PatternGeometry.Vertical or PatternGeometry.Mosaic
            ? Visibility.Visible : Visibility.Collapsed;
        Alternate.Visibility = geometry == PatternGeometry.Nest ? Visibility.Visible : Visibility.Collapsed;
        OrderFormula.Visibility = OrderLabel.Visibility = geometry == PatternGeometry.Nest ? Visibility.Collapsed : Visibility.Visible;
        OrderLabel.Text = geometry is PatternGeometry.Rosette or PatternGeometry.Spiral
            ? "Angle de placement (°)" : "Ordre des morceaux";
        SizeLabel.Text = geometry == PatternGeometry.Nest ? "Échelle de la forme (1 = taille initiale)" : "Taille / hauteur des zones";
    }

    private void OptionChanged(object sender, RoutedEventArgs e)
    {
        if (_sync || !IsInitialized || Alternate is null) return;
        UpdateOptions();
        Queue();
    }
    private void FieldChanged(object sender, TextChangedEventArgs e) => Queue();
    private void Queue()
    {
        if (_sync || !IsInitialized) return;
        CombineButton.IsEnabled = SeparateButton.IsEnabled = false;
        _timer.Stop();
        _timer.Start();
    }

    private PatternRecipe Read()
    {
        var mode = (PatternGeometry)Kind.SelectedIndex;
        var linear = mode is PatternGeometry.Horizontal or PatternGeometry.Vertical or PatternGeometry.Mosaic;
        return new(mode, Integer(CountBox, "Nombre de zones", 2, 48),
            mode == PatternGeometry.Mosaic ? Integer(ColumnsBox, "Colonnes", 2, 12) : 3,
            SizeFormula.Text.Trim(), mode == PatternGeometry.Nest ? "i" : OrderFormula.Text.Trim(),
            linear ? Number(WidthBox, "Largeur de référence", 5, 2000) : 100,
            linear ? Number(GapBox, "Gouttière", 0, 100) : 0, linear ? Number(StepBox, "Pas de base", 0, 500) : 0,
            Alternate.IsChecked == true, mode == PatternGeometry.Mosaic ? ColumnFormula.Text.Trim() : "1");
    }

    private void RefreshPreview()
    {
        try
        {
            var recipe = Read();
            var pieces = recipe.Generate(_seed, _aspect);
            using var image = CutoutRenderer.Apply(_source, recipe.Combine(_base, pieces));
            Preview.Source = CutoutWindow.Display(image, _turns);
            IEnumerable<string> measures = recipe.Geometry switch
            {
                PatternGeometry.Horizontal => pieces.Take(3).Select(t => $"{t.Destination.H * recipe.ReferenceWidth / _aspect:0.##} mm"),
                PatternGeometry.Vertical => pieces.Take(3).Select(t => $"{t.Destination.W * recipe.ReferenceWidth:0.##} mm"),
                _ => []
            };
            var details = string.Join(" · ", measures);
            Status.Text = $"{pieces.Length} zones" + (details.Length == 0 ? "" : " · " + details + (pieces.Length > 3 ? "…" : ""));
            CombineButton.IsEnabled = SeparateButton.IsEnabled = true;
        }
        catch (Exception e) when (Known(e))
        {
            Status.Text = e.Message;
            CombineButton.IsEnabled = SeparateButton.IsEnabled = false;
        }
    }

    private void DoneClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var recipe = Read();
        var pieces = recipe.Generate(_seed, _aspect);
        Separate = sender is Button { Tag: "split" };
        Recipe = recipe;
        Pieces = pieces;
        DialogResult = true;
    });

    private void SaveClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var preset = CurrentModel();
        var next = _models.Where(m => !string.Equals(m.Name, preset.Name, StringComparison.CurrentCultureIgnoreCase)).Append(preset).ToList();
        if (next.Count > 200) throw new FormatException("La bibliothèque accepte jusqu’à 200 motifs.");
        ProjectStore.WriteJson(_path, next);
        _models = next;
        RefreshSaved(preset.Name);
        Status.Text = preset.Favorite ? "Modèle enregistré dans les favoris." : "Modèle enregistré.";
    });

    private void LoadClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (Saved.SelectedItem is SavedItem selected) Load(selected.Model);
    });

    private void ImportClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var file = new OpenFileDialog { Filter = "Motif CADRA|*.cadrapattern" };
        if (file.ShowDialog(this) != true) return;
        if (new FileInfo(file.FileName).Length > 65536) throw new FormatException("Modèle trop volumineux.");
        Load(ProjectStore.ReadJson<CutoutPatternPreset>(file.FileName));
    });

    private void ExportClick(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var preset = CurrentModel();
        var file = new SaveFileDialog { Filter = "Motif CADRA|*.cadrapattern", FileName = preset.Name, AddExtension = true };
        if (file.ShowDialog(this) == true) ProjectStore.WriteJson(file.FileName, preset);
    });

    private void Load(CutoutPatternPreset preset)
    {
        if (preset.Name is not { Length: >= 1 and <= 80 } || preset.Seed is null || preset.Recipe is null)
            throw new FormatException("Le modèle ne contient pas de forme et de formule valides.");
        preset.Seed.Check();
        _seed = preset.Seed;
        PresetName.Text = preset.Name;
        Favorite.IsChecked = preset.Favorite;
        Use(preset.Recipe);
    }

    private CutoutPatternPreset CurrentModel()
    {
        var name = PresetName.Text.Trim();
        if (name.Length == 0) throw new FormatException("Donne un nom au modèle.");
        var recipe = Read();
        recipe.Generate(_seed, _aspect);
        return new(name, recipe, _seed, Favorite.IsChecked == true);
    }

    private void RefreshSaved(string? name = null)
    {
        var list = _models.OrderByDescending(p => p.Favorite).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new SavedItem(p)).ToArray();
        Saved.ItemsSource = list;
        Saved.SelectedItem = list.FirstOrDefault(x => x.Model.Name == name) ?? list.FirstOrDefault();
    }

    private void FormulaHelp(object sender, RoutedEventArgs e)
    {
        using var form = new Form(this, "Formules de motif", 550, "Fermer");
        form.Text("Variables   i = indice depuis 1 · n = nombre total · t = progression de 0 à 1");
        form.Text("Opérateurs   +  −  ×  ÷  %  ^  ( ) · écris 1.5 pour les décimales.");
        form.Text("Constantes   pi (π), tau (τ), phi (φ), e, silver (rapport d’argent), goldenangle (angle d’or en degrés)");
        form.Text("Suites   fib(i), lucas(i) · Puissances   sqrt, cbrt, pow, exp, log, log2");
        form.Text("Ondes   sin, cos, tan, atan, triangle · En degrés   sind, cosd");
        form.Text("Nombres   abs, sign, floor, ceil, round, fract, min, max, hypot, mod, clamp, mix");
        form.Text("Exemples   fib(i) + mod(i,3) · exp(2*t) · 1+abs(cos(i*pi/3)) · fract(i*phi)");
        form.Text("L’ordre trie les tuiles par résultat de la formule. Pour une spirale ou une rosace, ce même champ exprime l’angle en degrés.");
        form.Show();
    }

    private void FormulaFocused(object sender, KeyboardFocusChangedEventArgs e) => _formulaEditor = (TextBox)sender;

    private void InsertFormula(object sender, RoutedEventArgs e)
    {
        if (sender is not Button anchor) return;
        var target = _formulaEditor is { IsVisible: true } field ? field : SizeFormula;
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        Add("Opérateurs", "+", "-", "*", "/", "%", "^");
        Add("Constantes et variables", "i", "n", "t", "pi", "phi", "tau", "silver", "goldenangle");
        Add("Suites et fonctions", "fib(i)", "lucas(i)", "sqrt(i)", "exp(t)", "cbrt(i)", "sin(t*tau)", "cosd(i*goldenangle)");
        Add("Répétition et mélange", "mod(i,3)", "fract(i*phi)", "triangle(t*4)", "mix(1,2,t)", "clamp(i,1,n)");
        menu.IsOpen = true;

        void Add(string label, params string[] choices)
        {
            var group = new MenuItem { Header = label };
            foreach (var choice in choices)
            {
                var token = new MenuItem { Header = choice };
                token.Click += (_, _) =>
                {
                    if (target.Text.Length - target.SelectionLength + choice.Length > target.MaxLength) return;
                    var position = target.SelectionStart;
                    target.SelectedText = choice;
                    target.Focus();
                    target.CaretIndex = position + choice.Length;
                };
                group.Items.Add(token);
            }
            menu.Items.Add(group);
        }
    }

    private static string Format(double value) => value.ToString("G", CultureInfo.CurrentCulture);
    private static int Integer(TextBox box, string name, int min, int max) => new NumberField(box, name).Int(min, max);
    private static double Number(TextBox box, string name, double min, double max) => new NumberField(box, name).Value(min, max);
    private static bool Known(Exception e) => e is IOException or InvalidDataException or FormatException or InvalidOperationException or
        ArgumentException or ArithmeticException or System.Text.Json.JsonException;
    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) when (Known(e)) { Status.Text = e.Message; }
    }
}
