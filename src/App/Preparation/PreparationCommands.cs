using System.IO;
using Cadra.Core;
using Cadra.Lab;
using Cadra.Preparation;

namespace Cadra;

public partial class MainWindow
{
    private Photo? PhotoToPrepare()
    {
        if (_inLab && TryAnchor(out var labPhoto, out _, out _)) return labPhoto;
        if (!_showPhotos && Selection().FirstOrDefault(c => _vm.Page.Placements.GetValueOrDefault(c.Id)?.PhotoId is not null)
            is { } cell && _vm.Page.Placements[cell.Id].PhotoId is { } id)
            return _vm.Photos.GetValueOrDefault(id);
        return SelectedPhotos().FirstOrDefault();
    }

    private async Task PreparePhoto()
    {
        var photo = PhotoToPrepare() ?? throw new InvalidOperationException("Sélectionne une photo à découper.");
        var recipe = Development.Resolve(_vm.Project, photo);
        using var source = await Work("Préparation du recadrage…", () => DevelopEngine.Render(photo with { Cutout = null }, 880, recipe));
        var (width, height) = DevelopEngine.PhotoDimensions(photo.Width, photo.Height, recipe);
        var dialog = new CutoutWindow(this, source, photo, Path.Combine(_data, "cutout-patterns.json"), width, height, photo.Cutout is not null);
        if (dialog.ShowDialog() != true) return;
        if (dialog.UpdateExisting)
        {
            if (_vm.Project.Pages.Any(p => Geometry.Cells(p).Any(c =>
                p.Placements.GetValueOrDefault(c.Id) is { PhotoId: { } id } placement && id == photo.Id && (c.Region.Locked || placement.Locked))))
                throw new InvalidOperationException("Une occurrence est verrouillée. Ajoute une nouvelle découpe pour conserver cette version.");
            var (name, cutout) = dialog.Results.Single();
            var original = _vm.Project.Photos.IndexOf(photo);
            _vm.Change(_vm.Project with { Photos = _vm.Project.Photos.SetItem(original, photo with { Name = name, Cutout = cutout }) });
            Notice("Découpe mise à jour");
            return;
        }
        var additions = dialog.Results.Select(d => NewCutout(photo, d.Name, d.Cutout)).ToArray();
        AddCutouts(additions);
    }

    private async Task AutoPrepareSelection()
    {
        var photos = SelectedPhotos();
        if (photos.Length == 0) throw new InvalidOperationException("Sélectionne les photos ou captures à recadrer.");
        var project = _vm.Project;
        var result = await Work($"Recherche de bordures · {photos.Length} photo(s)…", () =>
        {
            var additions = new List<Photo>();
            var unavailable = 0;
            foreach (var photo in photos)
            {
                if (!File.Exists(photo.Path)) { unavailable++; continue; }
                var recipe = Development.Resolve(project, photo);
                using var image = DevelopEngine.Render(photo with { Cutout = null }, 480, recipe);
                var box = AutoCrop.Detect(image, screenshot: true);
                if (box == PhotoCutout.Unit) continue;
                var cutout = (photo.Cutout ?? PhotoCutout.Full) with { Crop = box };
                var name = photo.Name.Length > 105 ? photo.Name[..105] : photo.Name;
                additions.Add(NewCutout(photo, name + " · auto", cutout));
            }
            return (additions, unavailable);
        });
        if (result.additions.Count > 0) AddCutouts(result.additions);
        Notice($"{result.additions.Count} découpe(s) ajoutée(s) · {photos.Length - result.additions.Count - result.unavailable} sans bordure détectée" +
            (result.unavailable > 0 ? $" · {result.unavailable} fichier(s) manquant(s)" : ""));
    }

    private static Photo NewCutout(Photo photo, string name, PhotoCutout cutout) =>
        photo.NewVersion(name) with { Cutout = cutout };

    private void AddCutouts(IReadOnlyCollection<Photo> additions)
    {
        if (additions.Count == 0) return;
        var project = _vm.Project with { Photos = _vm.Project.Photos.AddRange(additions) };
        ProjectStore.Check(project);
        _inPrint = _inLab = _fromPrint = false;
        _showPhotos = true;
        _panel = "Photo";
        SelectNewLibraryEntries(additions.Select(p => p.Id));
        _vm.Change(project);
        if (PhotoWall.SelectedItems.OfType<PhotoItem>().LastOrDefault() is { } item) PhotoWall.ScrollIntoView(item);
        Notice($"{additions.Count} découpe(s) ajoutée(s) et sélectionnée(s)");
    }

    private void ComposeSelection()
    {
        if (_selected.Count == 0) throw new InvalidOperationException("Sélectionne les photos ou découpes à composer.");
        var document = _vm.Project;
        var page = _vm.Page;
        if (Geometry.Cells(page).IsEmpty || page.Placements.IsEmpty && page.Template.Name == "Cadre" && _selected.Count > 1)
        {
            var count = Math.Min(16, _selected.Count);
            var columns = Math.Max(1, (int)Math.Round(Math.Sqrt(count * page.Content.Aspect)));
            var rows = (count + columns - 1) / columns;
            var grid = Grid.Build(page, new GridSpec(GridMode.AutoGrid, rows, columns, 0, 0, 0, 0, Distribution.Center));
            document = document with { Pages = document.Pages.SetItem(_vm.Index, page with { Template = grid.Template }) };
        }
        var project = Pagination.AppendSelection(document, _vm.Index, _selected);
        _inPrint = _inLab = _fromPrint = _showPhotos = false;
        _panel = "Page";
        _vm.Change(project);
        Notice($"{_selected.Count} élément(s) ajouté(s) à la composition");
    }
}
