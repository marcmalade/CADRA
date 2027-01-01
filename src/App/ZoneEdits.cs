using Cadra.Core;

namespace Cadra;

public sealed record ZoneEdits(ZoneBounds Bounds, LayerEdits Layer, string? Background = null, string? Stroke = null,
    double? Border = null, FitMode? Fit = null, bool? Flip = null, double? PhotoZoom = null,
    double? PhotoX = null, double? PhotoY = null, Anchor? PhotoAnchor = null)
{
    public bool HasChanges => Bounds.HasChanges || Layer.HasChanges || Background is not null || Stroke is not null || Border.HasValue ||
        Fit.HasValue || Flip.HasValue || PhotoZoom.HasValue || PhotoX.HasValue || PhotoY.HasValue || PhotoAnchor.HasValue;

    public Page Apply(Page page, IReadOnlySet<Guid> selection, IReadOnlyDictionary<Guid, Photo> photos)
    {
        if (!HasChanges) return page;
        var cells = Geometry.Cells(page).Where(c => selection.Contains(c.Id) && !c.Region.Locked &&
            page.Placements.GetValueOrDefault(c.Id)?.Locked != true).ToArray();
        if (cells.Length == 0) return page;
        var next = Bounds.HasChanges ? Geometry.SetBounds(page, Bounds.Resize(cells), Bounds.Exact) : page;
        var template = next.Template;
        var placements = next.Placements.ToBuilder();
        foreach (var cell in cells)
        {
            var place = placements.GetValueOrDefault(cell.Id) ?? new();
            if (Background is not null || Stroke is not null || Border.HasValue)
                template = Geometry.Rewrite(template, cell.Id, r => r with { Style = cell.Style with
                { Background = Background ?? cell.Style.Background, Stroke = Stroke ?? cell.Style.Stroke, Border = Border ?? cell.Style.Border } });
            if (Layer.HasChanges || place.PhotoId.HasValue && (Fit.HasValue || Flip.HasValue || PhotoZoom.HasValue ||
                PhotoX.HasValue || PhotoY.HasValue || PhotoAnchor.HasValue))
            {
                var photo = place.PhotoId is { } id ? photos.GetValueOrDefault(id) : null;
                placements[cell.Id] = place with
                {
                    Layer = Layer.HasChanges ? Layer.Apply(PageRenderer.EffectiveLayer(place, photo) ?? LayerStyle.Framed) : place.Layer,
                    Fit = Fit ?? place.Fit, Flip = Flip ?? place.Flip, Zoom = PhotoZoom ?? place.Zoom,
                    OffsetX = PhotoX ?? place.OffsetX, OffsetY = PhotoY ?? place.OffsetY, Anchor = PhotoAnchor ?? place.Anchor, Manual = true
                };
            }
        }
        next = next with { Template = template, Placements = placements.ToImmutable(), Edited = true };
        ProjectStore.CheckPage(next);
        return next;
    }
}
