using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Cadra;

public sealed record ManualChapter(string Title, string[] Lines)
{
    public override string ToString() => Title;

    public bool Matches(string query)
    {
        var comparison = CultureInfo.CurrentCulture.CompareInfo;
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            comparison.IndexOf(Title, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0 ||
            Lines.Any(line => comparison.IndexOf(line, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0));
    }

    public static ManualChapter[] Read(bool english)
    {
        var resource = english ? "Cadra.Manual.en.md" : "Cadra.Manual.fr.md";
        using var stream = typeof(ManualChapter).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidDataException("Le manuel est absent.");
        using var reader = new StreamReader(stream);
        var chapters = new List<ManualChapter>();
        string? title = null;
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (title is not null) chapters.Add(new(title, [.. lines]));
                title = line[3..];
                lines.Clear();
            }
            else if (title is not null && line.Length != 0) lines.Add(line);
        }
        if (title is not null) chapters.Add(new(title, [.. lines]));
        return [.. chapters];
    }
}

internal sealed class ManualReader
{
    private static readonly Regex Markup = new(@"\*\*([^*]+)\*\*|`([^`]+)`", RegexOptions.CultureInvariant);
    private readonly ManualChapter[][] _books = [ManualChapter.Read(false), ManualChapter.Read(true)];
    private readonly Window _window;
    private readonly TextBox _search = new() { MinWidth = 150 };
    private readonly ComboBox _language = new() { ItemsSource = new[] { "Français", "English" }, Width = 110, VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox _chapters = new() { Margin = new(4, 0, 6, 0) };
    private readonly FlowDocumentScrollViewer _reading = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsToolBarVisible = false };
    private readonly TextBlock _searchLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(4, 0, 8, 0) };
    private bool _opening;
    private bool English => _language.SelectedIndex == 1;

    internal ManualReader(Window owner, Action closed)
    {
        _window = new Window { Owner = owner, Width = 980, Height = 715, MinWidth = 650, MinHeight = 420,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        Chrome.SetDark(_window);
        _window.Closed += (_, _) => closed();
        var root = new DockPanel { Margin = new(13) };
        var bar = new DockPanel { Margin = new(0, 0, 4, 13) };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_language, Dock.Right);
        DockPanel.SetDock(_searchLabel, Dock.Left);
        _search.Margin = new(0, 0, 11, 0);
        bar.Children.Add(_language);
        bar.Children.Add(_searchLabel);
        bar.Children.Add(_search);
        root.Children.Add(bar);
        var split = new Grid();
        split.ColumnDefinitions.Add(new() { Width = new(246) });
        split.ColumnDefinitions.Add(new() { Width = new(4) });
        split.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var divider = new Border { Width = 1, Background = Brush("Line"), HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetColumn(divider, 1);
        Grid.SetColumn(_reading, 2);
        split.Children.Add(_chapters);
        split.Children.Add(divider);
        split.Children.Add(_reading);
        root.Children.Add(split);
        _window.Content = root;
        ScrollViewer.SetHorizontalScrollBarVisibility(_chapters, ScrollBarVisibility.Disabled);
        var chapterLabel = new FrameworkElementFactory(typeof(TextBlock));
        chapterLabel.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ManualChapter.Title)));
        chapterLabel.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        chapterLabel.SetValue(TextBlock.MarginProperty, new Thickness(4, 2, 4, 2));
        _chapters.ItemTemplate = new DataTemplate { VisualTree = chapterLabel };
        AutomationProperties.SetName(_language, "Langue du manuel / Manual language");
        AutomationProperties.SetName(_chapters, "Chapitres / Chapters");
        ContextHelp.SetHint(_search, "Filtre les chapitres à partir des mots du titre et du texte.");
        ContextHelp.SetHint(_language, "Choisis la langue du manuel. Les commandes du logiciel gardent leur libellé français.");
        _language.SelectionChanged += (_, _) => { if (!_opening) Filter(); };
        _search.TextChanged += (_, _) => { if (!_opening) Filter(); };
        _chapters.SelectionChanged += (_, _) => ShowChapter(_chapters.SelectedItem as ManualChapter);
    }

    public void Show(bool english, string? chapter)
    {
        _opening = true;
        _language.SelectedIndex = english ? 1 : 0;
        _search.Clear();
        _opening = false;
        Filter(chapter);
        if (!_window.IsVisible) _window.Show();
        _window.Activate();
    }

    private void Filter(string? chapter = null)
    {
        _window.Title = English ? "CADRA · User Manual" : "CADRA · Manuel d’utilisation";
        _searchLabel.Text = English ? "Search the manual" : "Rechercher dans le manuel";
        AutomationProperties.SetName(_search, _searchLabel.Text);
        var prior = chapter ?? (_chapters.SelectedItem as ManualChapter)?.Title;
        var chapters = _books[English ? 1 : 0].Where(c => c.Matches(_search.Text.Trim())).ToArray();
        _chapters.ItemsSource = chapters;
        _chapters.SelectedItem = chapters.FirstOrDefault(c => c.Title == prior) ?? chapters.FirstOrDefault();
        if (chapters.Length == 0) ShowChapter(null);
    }

    private void ShowChapter(ManualChapter? chapter)
    {
        var paper = new FlowDocument { FontFamily = new("Segoe UI"), FontSize = 14, Foreground = Brush("Text"),
            Background = Brush("Base"), PagePadding = new(21, 4, 22, 22), TextAlignment = TextAlignment.Left };
        var title = chapter?.Title ?? (English ? "No matching chapter" : "Aucun chapitre correspondant");
        paper.Blocks.Add(new Paragraph(new Run(title)) { FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new(0, 7, 0, 14) });
        foreach (var line in chapter?.Lines ?? [])
        {
            var paragraph = new Paragraph { Margin = new(0, 0, 0, 10), LineHeight = 22 };
            var text = line.StartsWith("- ", StringComparison.Ordinal) ? "•  " + line[2..] : line;
            if (line.StartsWith("- ", StringComparison.Ordinal)) { paragraph.Margin = new(14, 0, 0, 10); paragraph.TextIndent = -14; }
            var last = 0;
            foreach (Match match in Markup.Matches(text))
            {
                if (match.Index > last) paragraph.Inlines.Add(new Run(text[last..match.Index]));
                if (match.Groups[1].Success) paragraph.Inlines.Add(new Bold(new Run(match.Groups[1].Value)));
                else paragraph.Inlines.Add(new Run(match.Groups[2].Value) { FontFamily = new("Consolas"), Foreground = Brush("Muted") });
                last = match.Index + match.Length;
            }
            if (last < text.Length) paragraph.Inlines.Add(new Run(text[last..]));
            paper.Blocks.Add(paragraph);
        }
        _reading.Document = paper;
    }

    private static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
}
