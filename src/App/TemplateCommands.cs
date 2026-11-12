using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cadra.Core;
using SkiaSharp;
using Page = Cadra.Core.Page;

namespace Cadra;

public partial class MainWindow
{
    private TemplateCard[] UserTemplates() => File.Exists(LibraryPath) ? ProjectStore.ReadJson<TemplateCard[]>(LibraryPath) : [];
    private void WriteTemplates(IEnumerable<TemplateCard> items) => ProjectStore.WriteJson(LibraryPath, items.ToArray());

    private void SaveTemplate()
    {
        using var form = new Form(this, "Enregistrer un modèle", action: "Enregistrer");
        var name = form.Field("Nom", _vm.Page.Template.Name);
        var category = form.Field("Catégorie", "Personnel");
        var favorite = form.Flag("Ajouter aux favoris", false);
        if (!form.Show()) return;
        var card = new TemplateCard(name.Text.Trim(), category.Text.Trim(), CleanTemplate(_vm.Page), favorite.IsChecked == true, Guid.NewGuid());
        CheckCard(card);
        WriteTemplates(UserTemplates().Append(card));
        Notice("Modèle enregistré");
    }

    private static Page CleanTemplate(Page p) => p with { Placements = ImmutableDictionary<Guid, Placement>.Empty, Generated = false, Edited = false };

    private static void CheckCard(TemplateCard card)
    {
        if (string.IsNullOrWhiteSpace(card.Name) || card.Name.Length > 120 || string.IsNullOrWhiteSpace(card.Category))
            throw new InvalidDataException("Indiquez un nom et une catégorie.");
        ProjectStore.CheckPage(card.Page);
    }

    private void TemplateDialog()
    {
        using var form = new Form(this, "Bibliothèque de modèles", 720);
        var filter = form.Field("Rechercher", "");
        var favorites = form.Flag("Favoris uniquement", false);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 7) };
        form.Add(actions);
        var list = new ListBox { Height = 385 };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        form.Add(list);
        void RefreshList(Guid? key = null)
        {
            list.Items.Clear();
            var all = TemplateLibrary.BuiltIn.Concat(UserTemplates()).Where(x => (!favorites.IsChecked.GetValueOrDefault() || x.Favorite) &&
                $"{x.Name} {x.Category}".Contains(filter.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            foreach (var card in all)
            {
                var row = new DockPanel { Margin = new Thickness(3) };
                using var bitmap = TemplateImage(card.Page);
                var image = new Image { Source = Imaging.Wpf(bitmap), Width = 68, Height = 62, Margin = new Thickness(2, 0, 12, 0) };
                DockPanel.SetDock(image, Dock.Left);
                row.Children.Add(image);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = (card.Favorite ? "★ " : "") + card.Name, FontWeight = FontWeights.SemiBold });
                text.Children.Add(new TextBlock { Text = $"{card.Category}  ·  {Cadra.Core.Geometry.Cells(card.Page).Length} zone(s)  ·  {card.Page.Paper.Name}",
                    Foreground = (Brush)FindResource("Muted"), FontSize = 11 });
                row.Children.Add(text);
                var item = new ListBoxItem { Tag = card, Content = row };
                list.Items.Add(item);
                if (key.HasValue && card.Key == key) { list.SelectedItem = item; list.ScrollIntoView(item); }
            }
            if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
        }
        TemplateCard Selected() => (list.SelectedItem as ListBoxItem)?.Tag as TemplateCard
            ?? throw new InvalidOperationException("Sélectionnez un modèle.");
        void Button(string caption, Action action)
        {
            var b = new Button { Content = caption, Margin = new Thickness(0, 0, 5, 0) };
            b.Click += (_, _) => Safely(action);
            actions.Children.Add(b);
        }
        Button("Importer JSON…", () =>
        {
            var path = OpenFile("Modèle CADRA JSON|*.json");
            if (path is null) return;
            var card = ProjectStore.ReadJson<TemplateCard>(path);
            card = card with { Key = Guid.NewGuid(), Page = CleanTemplate(card.Page) };
            CheckCard(card);
            WriteTemplates(UserTemplates().Append(card));
            RefreshList(card.Key);
        });
        Button("Exporter JSON…", () =>
        {
            var card = Selected();
            var path = SaveFile("Modèle CADRA JSON|*.json", "Modèle CADRA");
            if (path is not null) ProjectStore.WriteJson(path, card);
        });
        Button("Dupliquer", () =>
        {
            var card = Selected() with { Key = Guid.NewGuid(), Name = Selected().Name + " (copie)" };
            WriteTemplates(UserTemplates().Append(card));
            RefreshList(card.Key);
        });
        Button("Modifier…", () =>
        {
            var card = Selected();
            using var edit = new Form(form.Window, "Propriétés du modèle");
            var name = edit.Field("Nom", card.Name);
            var category = edit.Field("Catégorie", card.Category);
            var favorite = edit.Flag("Favori", card.Favorite);
            var geometry = edit.Flag("Charger la géométrie dans l’éditeur", false);
            if (!edit.Show()) return;
            var changed = card with { Name = name.Text.Trim(), Category = category.Text.Trim(),
                Favorite = favorite.IsChecked == true, Key = card.Key ?? Guid.NewGuid() };
            CheckCard(changed);
            WriteTemplates(UserTemplates().Where(x => x.Key != changed.Key).Append(changed));
            RefreshList(changed.Key);
            if (geometry.IsChecked == true) form.Window.DialogResult = true;
        });
        Button("Supprimer", () =>
        {
            var card = Selected();
            if (card.Key is null) throw new InvalidOperationException("Ce modèle fait partie de la bibliothèque intégrée.");
            if (Confirm($"Supprimer « {card.Name} » ?")) { WriteTemplates(UserTemplates().Where(x => x.Key != card.Key)); RefreshList(); }
        });
        filter.TextChanged += (_, _) => RefreshList();
        favorites.Click += (_, _) => RefreshList();
        RefreshList();
        if (!form.Show()) return;
        var choice = Selected().Page;
        ReplacePage(choice with { Id = _vm.Page.Id, Template = Cadra.Core.Geometry.Duplicate(choice.Template, out _), Generated = _vm.Page.Generated });
    }

    private static SKBitmap TemplateImage(Page page)
    {
        var ppm = Math.Min(64 / page.Paper.Width, 62 / page.Paper.Height);
        var bitmap = new SKBitmap(Math.Max(1, (int)Math.Ceiling(page.Paper.Width * ppm)),
            Math.Max(1, (int)Math.Ceiling(page.Paper.Height * ppm)), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale((float)ppm);
        PageRenderer.Draw(canvas, page, new Dictionary<Guid, Photo>(), (_, _, _) => null, ppm, new(Rulers: false, Printable: false));
        return bitmap;
    }
}
