using System.Collections.Immutable;

namespace Cadra.Core;

public static class Pagination
{
    public static Project Distribute(Project document, Page model)
    {
        if (document.Flow == Flow.Manual) throw new InvalidOperationException("Activez un mode de pagination automatique.");
        if (Geometry.Cells(model).IsEmpty) throw new InvalidDataException("Créez au moins une zone pour paginer.");
        var pages = new List<Page>();
        var reserved = new Dictionary<Guid, int>();
        foreach (var page in document.Pages)
        {
            var locked = Geometry.Cells(page).Where(c => c.Region.Locked).Select(c => c.Id).ToHashSet();
            var keep = page.Placements.Where(k => k.Value.Locked || locked.Contains(k.Key) || k.Value.PhotoId.HasValue && k.Value.Development is not null ||
                document.Flow == Flow.Hybrid && (k.Value.PhotoId.HasValue || k.Value.Manual)).ToImmutableDictionary();
            if (page.Generated && !page.Edited && keep.IsEmpty && locked.Count == 0) continue;
            foreach (var placement in keep.Values)
                if (placement.PhotoId is { } id) reserved[id] = reserved.GetValueOrDefault(id) + 1;
            pages.Add(page with { Placements = keep });
        }
        var queue = new Queue<Guid>(document.Photos.SelectMany(photo =>
            Enumerable.Repeat(photo.Id, Math.Max(0, photo.Repeat - reserved.GetValueOrDefault(photo.Id)))));
        if (pages.Count == 0) pages.Add(model with { Placements = ImmutableDictionary<Guid, Placement>.Empty });

        var sources = document.Photos.ToDictionary(p => p.Id);

        Page Fill(Page page)
        {
            if (page.Template.Recipe is { } recipe && Grid.UsesPhotoRatios(recipe.Mode) &&
                page.Placements.Count == 0 && queue.Count > 0 && !Geometry.Cells(page).Any(c => c.Region.Locked))
            {
                var next = queue.Take(recipe.Count > 0 ? recipe.Count : Geometry.MaxCells).Select(id => sources[id]).ToArray();
                page = Grid.Reflow(page, page, next);
            }
            var placements = page.Placements.ToBuilder();
            foreach (var cell in Geometry.Cells(page))
            {
                if (queue.Count == 0) break;
                if (!cell.Region.Locked && !placements.ContainsKey(cell.Id)) placements[cell.Id] = new Placement(queue.Dequeue());
            }
            return page with { Placements = placements.ToImmutable() };
        }

        for (var i = 0; i < pages.Count; i++) pages[i] = Fill(pages[i]);
        while (queue.Count > 0)
        {
            if (pages.Count >= 10000) throw new InvalidDataException("La pagination dépasserait 10 000 pages.");
            var template = Geometry.Duplicate(model.Template, out _, unlock: true);
            var page = Fill(model with { Id = Guid.NewGuid(), Template = template, Generated = true, Edited = false,
                Placements = ImmutableDictionary<Guid, Placement>.Empty });
            if (page.Placements.Count == 0) throw new InvalidDataException("Le modèle ne contient aucune zone disponible.");
            pages.Add(page);
        }
        return document with { Pages = [.. pages] };
    }

    public static Page Put(Page page, Guid target, IReadOnlyList<Guid> photoIds)
    {
        var cells = Geometry.Cells(page);
        var index = cells.FindIndex(c => c.Id == target);
        if (index < 0 || photoIds.Count == 0) return page;
        var placements = page.Placements.ToBuilder();
        if (cells[index].Region.Locked || placements.GetValueOrDefault(target)?.Locked == true)
            throw new InvalidOperationException("Cette zone est verrouillée.");
        placements[target] = (placements.GetValueOrDefault(target) ?? new()) with { PhotoId = photoIds[0], Manual = true };
        var next = 1;
        foreach (var cell in cells.Skip(index + 1).Concat(cells.Take(index)))
        {
            if (next >= photoIds.Count) break;
            var current = placements.GetValueOrDefault(cell.Id) ?? new();
            if (cell.Region.Locked || current.Locked || current.PhotoId.HasValue) continue;
            placements[cell.Id] = current with { PhotoId = photoIds[next++], Manual = true };
        }
        return page with { Placements = placements.ToImmutable() };
    }

    private static int FindIndex<T>(this ImmutableArray<T> array, Predicate<T> predicate)
    {
        for (var i = 0; i < array.Length; i++) if (predicate(array[i])) return i;
        return -1;
    }
}

public sealed class History(Project project, int limit = 60)
{
    private readonly List<Project> _past = [];
    private readonly List<Project> _future = [];
    private int _limit = Math.Clamp(limit, 1, 500);
    public Project Current { get; private set; } = project;
    public int Limit
    {
        get => _limit;
        set { _limit = Math.Clamp(value, 1, 500); Trim(_past); Trim(_future); }
    }
    public bool CanUndo => _past.Count > 0;
    public bool CanRedo => _future.Count > 0;

    public void Change(Project state)
    {
        if (ReferenceEquals(Current, state)) return;
        _past.Add(Current);
        Trim(_past);
        _future.Clear();
        Current = state;
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _future.Add(Current);
        Current = _past[^1];
        _past.RemoveAt(_past.Count - 1);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _past.Add(Current);
        Trim(_past);
        Current = _future[^1];
        _future.RemoveAt(_future.Count - 1);
    }

    private void Trim(List<Project> entries)
    {
        var extra = entries.Count - Limit;
        if (extra > 0) entries.RemoveRange(0, extra);
    }
}
