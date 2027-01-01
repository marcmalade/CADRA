using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cadra;

internal sealed class Form : IDisposable
{
    private readonly Window _window;
    private readonly StackPanel _body = new();
    public Window Window => _window;

    public Form(Window owner, string title, double width = 450, string action = "Appliquer")
    {
        _window = new Window { Owner = owner, Title = title, Width = width, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 55), MinHeight = 160, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
        Chrome.SetDark(_window);
        var container = new DockPanel { Margin = new Thickness(18, 12, 18, 15) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0) };
        var close = new Button { Content = "Annuler", IsCancel = true, Margin = new Thickness(0, 0, 6, 0) };
        var apply = new Button { Content = action, IsDefault = true, Style = (Style)owner.FindResource("Primary") };
        apply.Click += (_, _) => _window.DialogResult = true;
        actions.Children.Add(close);
        actions.Children.Add(apply);
        DockPanel.SetDock(actions, Dock.Bottom);
        container.Children.Add(actions);
        container.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _window.Content = container;
    }

    public bool Show() => _window.ShowDialog() == true;
    public void Dispose() { if (_window.IsVisible) _window.Close(); }
    public void Add(UIElement element) => _body.Children.Add(element);
    public void Text(string text) => Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 8) });
    public TextBox Field(string name, string text)
    {
        var field = new TextBox { Text = text };
        Row(name, field);
        return field;
    }
    public NumberField Number(string name, double n) => new(Field(name, n.ToString("0.####", CultureInfo.CurrentCulture)), name);
    public CheckBox Flag(string label, bool value)
    {
        var check = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 7, 0, 4) };
        Add(check);
        return check;
    }
    public ComboBox Choice<T>(string name, IEnumerable<T> entries, T selected)
    {
        var field = new ComboBox { ItemsSource = entries.ToArray(), SelectedItem = selected, MinHeight = 27,
            VerticalContentAlignment = VerticalAlignment.Center, MaxDropDownHeight = 330 };
        Row(name, field);
        return field;
    }
    public ComboBox EnumChoice<T>(string name, T selected) where T : struct, Enum
    {
        var box = Choice(name, Enum.GetValues<T>(), selected);
        box.ItemTemplate = (DataTemplate)_window.FindResource("EnumItem");
        return box;
    }
    private void Row(string label, Control field)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1.25, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 9, 0) };
        System.Windows.Automation.AutomationProperties.SetName(field, label);
        Grid.SetColumn(field, 1);
        grid.Children.Add(caption);
        grid.Children.Add(field);
        Add(grid);
    }
}

internal sealed record NumberField(TextBox Box, string Label)
{
    public double Value(double min = 0, double max = 2000)
    {
        var text = Box.Text.Trim().Replace(',', '.');
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
            !double.IsFinite(number) || number < min || number > max)
            throw new InvalidDataException($"{Label} doit être compris entre {min} et {max}.");
        return number;
    }

    public int Int(int min, int max)
    {
        var value = Value(min, max);
        if (value != Math.Truncate(value)) throw new InvalidDataException($"{Label} doit être un nombre entier.");
        return (int)value;
    }
}

internal sealed class FormEdits
{
    private readonly HashSet<Control> _changed = [];
    public bool Any => _changed.Count > 0;
    public bool Has(Control control) => _changed.Contains(control);

    public FormEdits(IEnumerable<Control> controls)
    {
        foreach (var control in controls)
            switch (control)
            {
                case TextBox box: box.TextChanged += (_, _) => _changed.Add(control); break;
                case ComboBox choice: choice.SelectionChanged += (_, _) => _changed.Add(control); break;
                case CheckBox flag: flag.Click += (_, _) => _changed.Add(control); break;
            }
    }

    public double? Value(NumberField field, double min = 0, double max = 2000) => Has(field.Box) ? field.Value(min, max) : null;
    public string? Text(TextBox field) => Has(field) ? field.Text.Trim() : null;
    public bool? Flag(CheckBox field) => Has(field) ? field.IsChecked : null;
}
