using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Geometry = Cadra.Core.Geometry;
using Page = Cadra.Core.Page;

namespace Cadra;

public partial class MainWindow
{
    private void RefreshPhotos(bool force = false)
    {
        var source = _vm.Project.Photos;
        var filter = Filter.Text.Trim();
        var unused = SortChoice.SelectedIndex == 4;
        if (!force && _displayed == source && !unused) return;
        _displayed = source;
        _selected.IntersectWith(source.Select(p => p.Id));
        var type = PhotoTypeChoice.SelectedIndex;
        IEnumerable<Photo> photos = source.Where(p => (type == 0 || type < 0 || (type == 2) == (p.Cutout is not null)) &&
            (FavoritesOnly.IsChecked != true || p.Favorite) &&
            (filter.Length == 0 || new[] { p.Name, p.Camera, p.Lens }.Any(x => x?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true)));
        photos = SortChoice.SelectedIndex switch
        {
            1 => photos.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => photos.OrderBy(p => p.Captured ?? "~", StringComparer.Ordinal),
            3 => photos.OrderByDescending(p => (long)p.Width * p.Height),
            4 => Pagination.Unplaced(_vm.Project, photos),
            _ => photos
        };
        var items = photos.Select(p => new PhotoItem(p)).ToArray();
        var sync = _sync;
        _sync = true;
        foreach (var list in new[] { Film, PhotoWall })
        {
            list.ItemsSource = items;
            foreach (var item in items.Where(p => _selected.Contains(p.Photo.Id))) list.SelectedItems.Add(item);
        }
        _sync = sync;
    }

    private void PhotoFilterChanged(object sender, RoutedEventArgs e)
    {
        if (Film is null || PhotoWall is null || Filter is null || SortChoice is null || PhotoTypeChoice is null || FavoritesOnly is null || _sync) return;
        RefreshPhotos(true);
        RefreshInspector();
    }

    private void PhotoSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sync || sender is not ListBox list) return;
        _selected.Clear();
        _selected.UnionWith(list.SelectedItems.OfType<PhotoItem>().Select(x => x.Photo.Id));
        var other = list == Film ? PhotoWall : Film;
        _sync = true;
        other.SelectedItems.Clear();
        foreach (var item in other.Items.OfType<PhotoItem>().Where(x => _selected.Contains(x.Photo.Id))) other.SelectedItems.Add(item);
        _sync = false;
        if (_showPhotos) _panel = "Photo";
        RefreshInspector();
    }

    private async void LoadThumbnail(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image || image.DataContext is not PhotoItem item) return;
        var photo = item.Photo;
        var recipe = photo.Cutout is not null || photo.Development is not null ? Development.Resolve(_vm.Project, photo) : null;
        var key = (photo.Path, photo.Orientation, photo.Turns, photo.Cutout, recipe?.Key ?? "");
        if (_thumbnails.TryGetValue(key, out var saved)) { image.Source = saved; return; }
        await _thumbnailJobs.WaitAsync();
        try
        {
            if (!_thumbnails.TryGetValue(key, out saved))
            {
                saved = await Task.Run(() =>
                {
                    try { return Imaging.Thumbnail(photo, recipe); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
                });
                if (_thumbnails.Count >= 1000) _thumbnails.Remove(_thumbnails.Keys.First());
                _thumbnails[key] = saved;
            }
            if (image.DataContext is PhotoItem current && current.Photo == photo) image.Source = saved;
        }
        finally { _thumbnailJobs.Release(); }
    }

    private PhotoItem? _dragItem;
    private bool _keepSelectionOnDrag;

    private void PhotoMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _dragItem = null;
        _keepSelectionOnDrag = false;
        if (sender is not ListBox list || e.OriginalSource is not DependencyObject origin ||
            ItemsControl.ContainerFromElement(list, origin) is not ListBoxItem { Content: PhotoItem item } container) return;
        _dragItem = item;
        _keepSelectionOnDrag = container.IsSelected && list.SelectedItems.Count > 1 &&
            Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1;
        if (_keepSelectionOnDrag) e.Handled = true;
    }

    private void PhotoMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_keepSelectionOnDrag && _dragItem is { } photo && sender is ListBox list)
        {
            list.SelectedItems.Clear();
            list.SelectedItem = photo;
        }
        _dragItem = null;
        _keepSelectionOnDrag = false;
    }

    private void PhotoMouseMove(object sender, MouseEventArgs e)
    {
        if (_busy || _dragItem is null || sender is not ListBox list || e.LeftButton != MouseButtonState.Pressed ||
            (e.GetPosition(this) - _dragStart).Length < 7) return;
        var ids = list.SelectedItems.OfType<PhotoItem>().Select(x => x.Photo.Id).ToArray();
        _dragItem = null;
        _keepSelectionOnDrag = false;
        if (ids.Length > 0) DragDrop.DoDragDrop(list, new DataObject("CADRA.Photos", ids), DragDropEffects.Copy);
    }

    private void PlacePhoto(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: PhotoItem item })
            Safely(() => OpenDevelopment(true, item.Photo.Id));
    }

    private Photo[] SelectedPhotos() => _vm.Project.Photos.Where(p => _selected.Contains(p.Id)).ToArray();

    private void SelectNewLibraryEntries(IEnumerable<Guid> ids)
    {
        var sync = _sync;
        _sync = true;
        Filter.Clear();
        FavoritesOnly.IsChecked = false;
        PhotoTypeChoice.SelectedIndex = 0;
        SortChoice.SelectedIndex = 0;
        _sync = sync;
        _selected.Clear();
        _selected.UnionWith(ids);
    }

    private void EditPhotos(Func<Photo, Photo> edit)
    {
        if (_selected.Count == 0) return;
        _vm.Change(_vm.Project with { Photos = [.. _vm.Project.Photos.Select(p => _selected.Contains(p.Id) ? edit(p) : p)] });
    }

    private void DuplicatePhotos()
    {
        var duplicates = SelectedPhotos().Select(p => p with { Id = Guid.NewGuid(), Name = p.Name + " (copie)" }).ToArray();
        if (duplicates.Length == 0) return;
        _selected.Clear();
        _selected.UnionWith(duplicates.Select(p => p.Id));
        _vm.Change(_vm.Project with { Photos = _vm.Project.Photos.AddRange(duplicates) });
    }

    private void RemovePhotos()
    {
        if (_selected.Count == 0) return;
        var ids = _selected.ToHashSet();
        var pages = _vm.Project.Pages;
        var linked = pages.SelectMany(p => p.Placements.Values).Count(x => x.PhotoId is { } id && ids.Contains(id));
        if (linked > 0 && !Confirm($"Retirer {_selected.Count} photo(s) de la bibliothèque et libérer {linked} placement(s) ?")) return;
        if (pages.Any(p => Geometry.Cells(p).Any(c => p.Placements.GetValueOrDefault(c.Id) is { PhotoId: { } id } item &&
            ids.Contains(id) && (c.Region.Locked || item.Locked))))
            throw new InvalidOperationException("Une photo sélectionnée est utilisée dans une zone verrouillée.");
        _vm.Change(_vm.Project with
        {
            Photos = [.. _vm.Project.Photos.Where(p => !ids.Contains(p.Id))],
            Pages = [.. pages.Select(p => p with
            {
                Placements = p.Placements.Where(x => x.Value.PhotoId is not { } id || !ids.Contains(id)).ToImmutableDictionary()
            })]
        });
    }

    private void ReorderPhotos(int direction)
    {
        var photos = _vm.Project.Photos.ToBuilder();
        var indices = Enumerable.Range(0, photos.Count);
        foreach (var i in direction > 0 ? indices.Reverse() : indices)
        {
            var next = i + direction;
            if (next < 0 || next >= photos.Count || !_selected.Contains(photos[i].Id) || _selected.Contains(photos[next].Id)) continue;
            (photos[i], photos[next]) = (photos[next], photos[i]);
        }
        _vm.Change(_vm.Project with { Photos = photos.ToImmutable() });
        SortChoice.SelectedIndex = 0;
    }

    private void PhotoDialog()
    {
        var photos = SelectedPhotos();
        if (photos.Length == 0) return;
        var photo = photos[0];
        using var form = new Form(this, photos.Length == 1 ? "Informations de la photo" : $"{photos.Length} photos");
        var name = photos.Length == 1 ? form.Field("Nom dans le projet", photo.Name) : null;
        var repeat = form.Number("Occurrences en pagination", photo.Repeat);
        if (name is not null)
        {
            form.Text($"{photo.Width} × {photo.Height} px · {photo.DpiX:0.#} × {photo.DpiY:0.#} DPI · EXIF {photo.Orientation}");
            foreach (var info in new[] { photo.Captured, photo.Camera, photo.Lens, photo.Profile, photo.Path })
                if (!string.IsNullOrWhiteSpace(info)) form.Text(info);
        }
        if (!form.Show()) return;
        var count = repeat.Int(1, 999);
        EditPhotos(p => p with { Name = name?.Text.Trim() is { Length: > 0 } entered ? entered : p.Name, Repeat = count });
    }
}
