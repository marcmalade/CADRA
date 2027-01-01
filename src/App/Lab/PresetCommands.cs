using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Cadra.Core;
using Cadra.Lab;

namespace Cadra;

public sealed record DevelopPreset(Guid Id, string Name, string Category, DevelopSettings Settings,
    bool Favorite = false, bool IncludeOptics = false, LutSource? Lut = null, int Version = 1);
public sealed record PresetExchange(DevelopPreset Preset, byte[]? LutBytes = null);

public partial class MainWindow
{
    private string PresetPath => Path.Combine(_data, "develop-presets.json");
    private static readonly string[] PresetCategories =
        ["Natural", "Portrait", "Landscape", "Night", "Stage", "Concert", "Architecture", "Black & White", "Film", "Print", "Personnel"];

    private async Task PresetDialog()
    {
        var active = EnsureTarget();
        var items = File.Exists(PresetPath) ? ProjectStore.ReadJson<DevelopPreset[]>(PresetPath).ToList() : [];
        using var form = new Form(this, "Presets de développement", 670);
        var search = form.Field("Rechercher", "");
        var only = form.Flag("Favoris uniquement", false);
        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
        form.Add(actions);
        var list = new ListBox { Height = 220 };
        form.Add(list);
        var scope = form.Choice("Appliquer à", new[] { "Photo active", "Sélection", "Page active", "Tout le document" }, "Photo active");
        var info = Label("");
        form.Add(info);
        DevelopPreset? Selected() => (list.SelectedItem as ListBoxItem)?.Tag as DevelopPreset;
        void Refresh(Guid? id = null)
        {
            list.Items.Clear();
            foreach (var entry in items.Where(x => (only.IsChecked != true || x.Favorite) &&
                (x.Name + " " + x.Category).Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(p => p.Category).ThenBy(p => p.Name))
            {
                var row = new ListBoxItem { Content = (entry.Favorite ? "★ " : "") + entry.Name + "  ·  " + entry.Category, Tag = entry };
                list.Items.Add(row);
                if (id == entry.Id) list.SelectedItem = row;
            }
            if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
        }
        void Save(Guid? id = null) { ProjectStore.WriteJson(PresetPath, items.ToArray()); Refresh(id); }
        void Button(string caption, Action act)
        {
            var button = new Button { Content = caption, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(7, 4, 7, 4) };
            button.Click += (_, _) =>
            {
                try { act(); } catch (Exception e) when (e is not OutOfMemoryException) { info.Text = e.Message; }
            };
            actions.Children.Add(button);
        }
        Button("Enregistrer…", () =>
        {
            using var editor = new Form(form.Window, "Nouveau preset", action: "Enregistrer");
            var name = editor.Field("Nom", "Mon preset");
            var category = editor.Choice("Catégorie", PresetCategories, "Personnel");
            var optics = editor.Flag("Inclure les réglages optiques et le recadrage source", false);
            var favorite = editor.Flag("Favori", false);
            if (!editor.Show()) return;
            var settings = Settings(active);
            if (optics.IsChecked != true) settings = settings.Reset(DevelopmentSection.Geometry);
            var lut = settings.Lut?.Id is { } id ? _vm.Project.Luts?.GetValueOrDefault(id) : null;
            var entry = new DevelopPreset(Guid.NewGuid(), name.Text.Trim(), (string)category.SelectedItem, settings,
                favorite.IsChecked == true, optics.IsChecked == true, lut);
            CheckPreset(entry);
            items.Add(entry);
            Save(entry.Id);
        });
        Button("Propriétés…", () =>
        {
            if (Selected() is not { } selected) return;
            using var editor = new Form(form.Window, "Propriétés du preset");
            var name = editor.Field("Nom", selected.Name);
            var category = editor.Choice("Catégorie", PresetCategories.Append(selected.Category).Distinct(), selected.Category);
            var favorite = editor.Flag("Favori", selected.Favorite);
            if (!editor.Show()) return;
            var changed = selected with { Name = name.Text.Trim(), Category = (string)category.SelectedItem, Favorite = favorite.IsChecked == true };
            CheckPreset(changed);
            items[items.IndexOf(selected)] = changed;
            Save(changed.Id);
        });
        Button("Dupliquer", () =>
        {
            if (Selected() is not { } selected) return;
            var copy = selected with { Id = Guid.NewGuid(), Name = selected.Name + " (copie)" };
            items.Add(copy);
            Save(copy.Id);
        });
        Button("Supprimer", () =>
        {
            if (Selected() is not { } selected || !Confirm($"Supprimer le preset « {selected.Name} » ?")) return;
            items.Remove(selected);
            Save();
        });
        Button("Exporter…", () =>
        {
            if (Selected() is not { } selected) return;
            var path = SaveFile("Preset CADRA|*.cadrapreset", "Preset CADRA");
            if (path is null) return;
            byte[]? bytes = null;
            if (selected.Lut is { } lut)
            {
                if (new FileInfo(lut.Path).Length > 32L * 1024 * 1024)
                    throw new InvalidDataException("Cette LUT dépasse la limite de 32 Mio par preset exporté.");
                bytes = File.ReadAllBytes(lut.Path);
            }
            ProjectStore.WriteJson(path, new PresetExchange(selected with { Lut = selected.Lut is { } s ? s with { Path = "" } : null }, bytes));
            info.Text = "Preset exporté";
        });
        Button("Importer…", () =>
        {
            var path = OpenFile("Preset CADRA|*.cadrapreset;*.json");
            if (path is null) return;
            var data = ProjectStore.ReadJson<PresetExchange>(path);
            var entry = data.Preset with { Id = Guid.NewGuid() };
            CheckPreset(entry);
            if (entry.Settings.Lut?.Id is { } hash)
            {
                if (data.LutBytes is null || entry.Lut is not { } asset ||
                    !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.LutBytes)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("La LUT embarquée du preset est absente ou altérée.");
                var imported = LutLibrary.ImportEmbedded(asset.Name, asset.Format, data.LutBytes, "Presets");
                entry = entry with { Lut = imported.Source };
            }
            items.Add(entry);
            Save(entry.Id);
            info.Text = "Preset importé";
        });
        search.TextChanged += (_, _) => Refresh();
        only.Click += (_, _) => Refresh();
        Refresh();
        if (!form.Show() || Selected() is not { } card) return;
        CheckPreset(card);
        var project = _vm.Project;
        if (card.Lut is { } resource)
        {
            if (!File.Exists(resource.Path)) throw new FileNotFoundException("La LUT du preset est indisponible.", resource.Path);
            project = project with { Luts = (project.Luts ?? ImmutableDictionary<string, LutSource>.Empty).SetItem(resource.Id, resource) };
        }
        var targets = Targets(active, scope.SelectedIndex);
        foreach (var target in targets.Distinct())
        {
            var old = Development.Get(project, target) ?? DevelopState.New;
            var next = card.IncludeOptics ? card.Settings : MergeSection(card.Settings, old.Settings, DevelopmentSection.Geometry);
            project = Development.Set(project, target, old.Change(next, card.Name));
        }
        if (targets.Length > 0) ChangePhotoEdits(project, targets);
        Notice("Preset appliqué · " + card.Name);
        await Task.CompletedTask;
    }

    private static void CheckPreset(DevelopPreset card)
    {
        if (card.Version != 1 || card.Name.Length is < 1 or > 150 || card.Category.Length is < 1 or > 80)
            throw new InvalidDataException("Nom, catégorie ou version du preset invalide.");
        card.Settings.Check();
        if (card.Settings.Lut?.Id is { } id && card.Lut?.Id != id)
            throw new InvalidDataException("Ressource LUT de preset invalide.");
    }
}
