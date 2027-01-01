using System.Collections.Immutable;

namespace Cadra.Core;

public static class Geometry
{
    public const int MaxCells = 400;

    public static Guid[] GroupMembers(Page page, Cell cell) => cell.Region.Group is { } group
        ? Cells(page).Where(c => c.Region.Group == group).Select(c => c.Id).ToArray() : [cell.Id];

    public static Page Ungroup(Page page, IReadOnlySet<Guid> selection)
    {
        var cells = Cells(page);
        var groups = cells.Where(c => selection.Contains(c.Id)).Select(c => c.Region.Group).OfType<string>().ToHashSet();
        if (groups.Count == 0) return page;
        var template = page.Template;
        foreach (var cell in cells.Where(c => c.Region.Group is { } group && groups.Contains(group)))
            template = Rewrite(template, cell.Id, r => r with { Group = null });
        return page with { Template = template, Edited = true };
    }

    public static ImmutableArray<Cell> Cells(Page page)
    {
        if (!page.Content.Valid || !page.Printable.Valid || !page.Paper.Bounds.Valid)
            throw new InvalidDataException("Les marges ne laissent aucune surface.");
        var cells = ImmutableArray.CreateBuilder<Cell>();
        void Add(Region region, Box box, bool floating, int depth)
        {
            if (depth > 30 || cells.Count >= MaxCells)
                throw new InvalidDataException("Ce modèle dépasse la complexité maximale.");
            if (region.Spacer) return;
            if (!region.Inset.Valid || !double.IsFinite(region.Weight) || region.Weight <= 0 ||
                region.Exact is { } spanMm && (!double.IsFinite(spanMm) || spanMm <= 0))
                throw new InvalidDataException("Contraintes de zone invalides.");
            var area = box.Inset(region.Inset);
            if (!area.Valid)
                throw new InvalidDataException("Les marges internes dépassent leur zone.");
            if (region.IsLeaf)
            {
                var cell = new Cell(region, area, floating);
                if (!cell.Outer.Contains(cell.Inner))
                    throw new InvalidDataException("La fenêtre photo dépasse le cadre.");
                cells.Add(cell);
                return;
            }

            var rows = region.Axis == Axis.Rows;
            var gutter = rows ? page.GutterY : page.GutterX;
            var length = (rows ? area.H : area.W) - gutter * (region.Children.Length - 1);
            var available = length - region.Children.Sum(x => x.Exact ?? 0);
            var weights = region.Children.Where(x => x.Exact is null).Sum(x => x.Weight);
            if (available < -1e-7 || weights > 0 && available <= 0)
                throw new InvalidDataException("Les dimensions fixes et les gouttières dépassent la zone.");
            var cursor = 0d;
            foreach (var child in region.Children)
            {
                var span = child.Exact ?? available * child.Weight / weights;
                Add(child, rows
                    ? new(area.X, area.Y + cursor, area.W, span)
                    : new(area.X + cursor, area.Y, span, area.H), floating, depth + 1);
                cursor += span + gutter;
            }
        }

        if (page.Template.Root is { } root) Add(root, page.Content, false, 0);
        foreach (var item in page.Template.Floating)
        {
            var box = item.Relative.In(page.Content);
            Add(item.Region, box with { W = item.Width ?? box.W, H = item.Height ?? box.H }, true, 0);
        }

        var allowed = page.Paper.Bounds.Inset(Insets.All(-page.Bleed));
        var result = cells.ToImmutable();
        if (result.Any(c => !allowed.Contains(c.Bounds)))
            throw new InvalidDataException("Un cadre dépasse la page et son fond perdu.");
        if (!page.AllowOverlap)
            for (var i = 0; i < result.Length; i++)
                for (var j = i + 1; j < result.Length; j++)
                    if (result[i].Bounds.Overlaps(result[j].Bounds))
                        throw new InvalidDataException("Les zones se chevauchent.");
        return result;
    }

    public static Region Split(Region node, int rows, int columns, double firstRatio = .5)
    {
        if (rows < 1 || columns < 1 || rows > 40 || columns > 40 || rows * columns > MaxCells ||
            firstRatio <= 0 || firstRatio >= 1 || !double.IsFinite(firstRatio))
            throw new InvalidDataException("Subdivisions ou ratio invalides.");
        if (rows == 1 && columns == 1) return node;
        Region Band(Axis axis, IEnumerable<Region> children) => new(Guid.NewGuid(), Axis: axis, Children: [.. children]);
        Region ColumnBand(int row)
        {
            Region Child(int col) => (row == 0 && col == 0 ? node : Region.Leaf(node.Style)) with
            {
                Exact = null, Inset = default,
                Weight = columns == 2 ? col == 0 ? firstRatio : 1 - firstRatio : 1
            };
            return columns == 1 ? Child(0) : Band(Axis.Columns, Enumerable.Range(0, columns).Select(Child));
        }
        var tree = rows == 1 ? ColumnBand(0) : Band(Axis.Rows,
            Enumerable.Range(0, rows).Select(r => ColumnBand(r) with
            {
                Weight = rows == 2 ? r == 0 ? firstRatio : 1 - firstRatio : 1
            }));
        return tree with { Weight = node.Weight, Exact = node.Exact, Inset = node.Inset };
    }

    public static Template Rewrite(Template template, Guid id, Func<Region, Region?> edit)
    {
        Region? Visit(Region region)
        {
            if (region.Id == id) return edit(region);
            if (region.IsLeaf) return region;
            var children = region.Children.Select(Visit).OfType<Region>().ToImmutableArray();
            return children.Length == 0 ? null : region with { Children = children };
        }
        return template with
        {
            Root = template.Root is null ? null : Visit(template.Root),
            Floating = [.. template.Floating.Select(f => (f, node: Visit(f.Region)))
                .Where(pair => pair.node is not null).Select(pair => pair.f with { Region = pair.node! })]
        };
    }

    public static Region? Parent(Template template, Guid id)
    {
        Region? Find(Region region)
        {
            if (region.IsLeaf) return null;
            return region.Children.Any(c => c.Id == id) ? region :
                region.Children.Select(Find).FirstOrDefault(p => p is not null);
        }
        return (template.Root is null ? null : Find(template.Root)) ??
            template.Floating.Select(f => Find(f.Region)).FirstOrDefault(p => p is not null);
    }

    public static Page SetBounds(Page page, IReadOnlyDictionary<Guid, Box> bounds, bool exact = true)
    {
        var template = page.Template;
        var cells = Cells(page);
        var moved = cells.Where(c => bounds.ContainsKey(c.Id)).ToArray();
        var placements = page.Placements;
        if (moved.Any(c => placements.ContainsKey(c.Id) && !template.Floating.Any(f => f.Region.Id == c.Id)))
        {
            // Moving a tree leaf to the floating list must preserve its layer order.
            var order = cells.Where(c => placements.ContainsKey(c.Id)).OrderBy(c => placements[c.Id].Stack).ToArray();
            for (var i = 0; i < order.Length; i++)
                placements = placements.SetItem(order[i].Id, placements[order[i].Id] with { Stack = i + 1 });
        }
        foreach (var cell in moved)
        {
            if (cell.Region.Locked || page.Placements.GetValueOrDefault(cell.Id)?.Locked == true)
                throw new InvalidDataException("Une zone sélectionnée est verrouillée.");
            var b = bounds[cell.Id];
            var inset = cell.Region.Inset;
            var box = b.Inset(new(-inset.Left, -inset.Top, -inset.Right, -inset.Bottom));
            var replacement = new Floating(cell.Region with { Exact = null, Weight = 1 },
                box.RelativeTo(page.Content), exact ? box.W : null, exact ? box.H : null);
            var floating = template.Floating.FirstOrDefault(f => f.Region.Id == cell.Id);
            if (floating is not null)
            {
                template = template with { Floating = template.Floating.Replace(floating, replacement) };
                continue;
            }
            // Keep the band's original proportions when moving one leaf out of the tree.
            var nested = Parent(template, cell.Id) is not null;
            template = Rewrite(template, cell.Id, old => nested ? old with
            {
                Id = Guid.NewGuid(), Style = null, Spacer = true, Inset = default, Group = null
            } : null);
            template = template with { Floating = template.Floating.Add(replacement) };
        }
        return page with { Template = template with { Recipe = null }, Placements = placements, Edited = true };
    }

    public static Template Duplicate(Template template, out Dictionary<Guid, Guid> map, bool unlock = false)
    {
        var ids = new Dictionary<Guid, Guid>();
        Region Copy(Region region)
        {
            var id = Guid.NewGuid();
            ids[region.Id] = id;
            return region with { Id = id, Locked = !unlock && region.Locked, Children = region.IsLeaf ? [] : [.. region.Children.Select(Copy)] };
        }
        var result = template with
        {
            Root = template.Root is null ? null : Copy(template.Root),
            Floating = [.. template.Floating.Select(f => f with { Region = Copy(f.Region) })]
        };
        map = ids;
        return result;
    }
}

public static class Grid
{
    public static GridResult Build(Page page, GridSpec spec, IReadOnlyList<Photo>? photos = null, Frame? style = null)
    {
        GridResult? selected = null;
        if (spec.Mode == GridMode.ExactSize && spec.Optimize)
        {
            foreach (var rotated in new[] { spec.Rotate, !spec.Rotate })
            {
                try
                {
                    var candidate = BuildGeometry(page, spec with { Rotate = rotated }, photos, style);
                    if (selected is null || candidate.Capacity > selected.Capacity) selected = candidate;
                }
                catch (InvalidDataException) { }
            }
        }
        selected ??= BuildGeometry(page, spec, photos, style);
        return (spec.Mode == GridMode.ExactSize || UsesPhotoRatios(spec.Mode) || spec.Ratio > 0) &&
            selected.Template.Root is null && !selected.Template.Floating.IsEmpty
            ? selected with { Template = selected.Template with { Recipe = spec, GridFrame = style } }
            : selected;
    }

    public static bool UsesPhotoRatios(GridMode mode) => mode is GridMode.UniformWidth or GridMode.UniformHeight
        or GridMode.UniformLongEdge or GridMode.UniformShortEdge;

    public static Page Reflow(Page old, Page updated, IReadOnlyList<Photo> photos)
    {
        if (old.Template.Recipe is not { } recipe) return updated;
        var prior = Geometry.Cells(old);
        var computed = Build(updated, recipe, photos, old.Template.GridFrame).Template;
        if (prior.Skip(computed.Floating.Length).Any(c => old.Placements.ContainsKey(c.Id) || c.Region.Locked))
            throw new InvalidDataException("Le format ne contient plus tous les cadres occupés ou verrouillés aux dimensions demandées.");
        var floating = computed.Floating.Select((f, i) => i >= prior.Length ? f :
            f with { Region = prior[i].Region }).ToImmutableArray();
        var ids = floating.Select(f => f.Region.Id).ToHashSet();
        return updated with
        {
            Template = computed with { Floating = floating, Name = old.Template.Name, Category = old.Template.Category },
            Placements = old.Placements.Where(pair => ids.Contains(pair.Key)).ToImmutableDictionary()
        };
    }

    private static GridResult BuildGeometry(Page page, GridSpec spec, IReadOnlyList<Photo>? photos, Frame? style)
    {
        if (spec.Mode == GridMode.FreeLayout) return new(Template.Blank, 0);
        if (spec.Rows is < 0 or > 40 || spec.Columns is < 0 or > 40 || spec.Count is < 0 or > Geometry.MaxCells ||
            new[] { spec.Width, spec.Height, spec.Ratio }.Any(v => !double.IsFinite(v) || v < 0))
            throw new InvalidDataException("Paramètres de grille invalides.");
        var w = spec.Rotate ? spec.Height : spec.Width;
        var h = spec.Rotate ? spec.Width : spec.Height;
        var ratio = spec.Ratio > 0 ? (spec.Rotate ? 1 / spec.Ratio : spec.Ratio) : 1d;
        if (spec.Ratio > 0 && w > 0 && h == 0) h = w / ratio;
        if (spec.Ratio > 0 && h > 0 && w == 0) w = h * ratio;
        var area = page.Content;
        if (spec.Mode == GridMode.ExactSize)
        {
            if (w <= 0 || h <= 0) throw new InvalidDataException("Indiquez les deux dimensions ou un rapport.");
            var cols = (int)Math.Clamp(Math.Floor((area.W + page.GutterX + 1e-7) / (w + page.GutterX)), 0, 40);
            var rows = (int)Math.Clamp(Math.Floor((area.H + page.GutterY + 1e-7) / (h + page.GutterY)), 0, 40);
            if (spec.Columns > cols || spec.Rows > rows || cols == 0 || rows == 0)
                throw new InvalidDataException("Les dimensions demandées ne tiennent pas sur cette page.");
            return Regular(page, spec, spec.Rows == 0 ? rows : spec.Rows, spec.Columns == 0 ? cols : spec.Columns, w, h, style);
        }

        if (UsesPhotoRatios(spec.Mode))
        {
            var edge = w > 0 ? w : h;
            if (edge <= 0) throw new InvalidDataException("Indiquez une longueur commune en mm.");
            var count = spec.Count > 0 ? spec.Count : photos is { Count: > 0 } ? Math.Min(Geometry.MaxCells, photos.Count) : 1;
            var result = new List<Box>();
            var x = 0d;
            var y = 0d;
            var rowHeight = 0d;
            for (var i = 0; i < count; i++)
            {
                var a = photos is { Count: > 0 } && i < photos.Count ? photos[i].Aspect : ratio;
                if (spec.Rotate && photos is { Count: > 0 } && i < photos.Count) a = 1 / a;
                var fixWidth = spec.Mode == GridMode.UniformWidth ||
                    spec.Mode == GridMode.UniformLongEdge && a >= 1 ||
                    spec.Mode == GridMode.UniformShortEdge && a <= 1;
                var width = fixWidth ? edge : edge * a;
                var height = fixWidth ? edge / a : edge;
                if (width > area.W + 1e-7 || height > area.H + 1e-7)
                {
                    if (result.Count == 0) throw new InvalidDataException("La photo ne tient pas à la dimension imposée.");
                    break;
                }
                if (x + width > area.W + 1e-7)
                {
                    x = 0;
                    y += rowHeight + page.GutterY;
                    rowHeight = 0;
                }
                if (y + height > area.H + 1e-7) break;
                result.Add(new(area.X + x, area.Y + y, width, height));
                x += width + page.GutterX;
                rowHeight = Math.Max(rowHeight, height);
            }
            if (spec.Distribution != Distribution.Start && result.Count > 0)
            {
                var height = result.Max(b => b.Bottom) - area.Y;
                var rows = result.Select(b => b.Y).Distinct().ToList();
                var laidOut = result.GroupBy(b => b.Y).SelectMany((row, ri) =>
                {
                    var rowBoxes = row.ToArray();
                    var freeX = area.Right - rowBoxes[^1].Right;
                    return rowBoxes.Select((b, ci) => b with
                    {
                        X = b.X + Offset(spec.Distribution, freeX, ci, rowBoxes.Length),
                        Y = b.Y + Offset(spec.Distribution, area.H - height, ri, rows.Count)
                    });
                }).ToList();
                result = laidOut;
            }
            return FloatingGrid(page, spec.Mode.ToString(), result, style, true);
        }

        var r = spec.Rows;
        var c = spec.Columns;
        if (spec.Mode == GridMode.SmartDistribute || r == 0 && c == 0)
        {
            var count = spec.Count > 0 ? spec.Count : Math.Min(Geometry.MaxCells, Math.Max(1, photos?.Count ?? 1));
            var target = spec.Ratio > 0 ? ratio : photos is { Count: > 0 }
                ? Math.Exp(photos.Take(count).Average(p => Math.Log(p.Aspect))) : 1.25;
            (r, c) = Enumerable.Range(1, Math.Min(count, 40)).Select(cols => ((count + cols - 1) / cols, cols))
                .Where(p => p.Item1 <= 40 && p.Item1 * p.cols <= Geometry.MaxCells &&
                    area.W > (p.cols - 1) * page.GutterX && area.H > (p.Item1 - 1) * page.GutterY)
                .OrderBy(p => Math.Abs(Math.Log(((area.W - (p.cols - 1) * page.GutterX) / p.cols) /
                    ((area.H - (p.Item1 - 1) * page.GutterY) / p.Item1) / target)) + (p.Item1 * p.cols - count) / (double)count)
                .FirstOrDefault();
        }
        if (r == 0 && c > 0) r = Math.Max(1, (spec.Count + c - 1) / c);
        if (c == 0 && r > 0) c = Math.Max(1, (spec.Count + r - 1) / r);
        if (spec.Rotate) (r, c) = (c, r);
        if (r <= 0 || c <= 0 || r > 40 || c > 40 || r * c > Geometry.MaxCells)
            throw new InvalidDataException("Nombre de cellules impossible.");
        var usableW = (area.W - (c - 1) * page.GutterX) / c;
        var usableH = (area.H - (r - 1) * page.GutterY) / r;
        if (usableW <= 0 || usableH <= 0) throw new InvalidDataException("Les gouttières dépassent la page.");
        if (spec.Ratio > 0)
        {
            var fit = new Box(0, 0, usableW, usableH).Fit(ratio);
            return Regular(page, spec, r, c, fit.W, fit.H, style, false);
        }
        var capacity = spec.Count > 0 ? Math.Min(spec.Count, r * c) : r * c;
        if (capacity == r * c)
            return new(new("Grille " + r + " × " + c, Geometry.Split(Region.Leaf(style), r, c), [], "Grilles"), capacity);
        return Regular(page, spec, r, c, usableW, usableH, style, false);
    }

    private static double Offset(Distribution mode, double spare, int index, int count) => mode switch
    {
        Distribution.Center => spare / 2,
        Distribution.Spread => count > 1 ? spare * index / (count - 1) : spare / 2,
        _ => 0
    };

    private static GridResult Regular(Page page, GridSpec spec, int r, int c, double w, double h, Frame? style, bool exact = true)
    {
        var count = Math.Min(Math.Min(Geometry.MaxCells, r * c), spec.Count > 0 ? spec.Count : Geometry.MaxCells);
        var spaceX = Math.Max(0, page.Content.W - c * w - (c - 1) * page.GutterX);
        var spaceY = Math.Max(0, page.Content.H - r * h - (r - 1) * page.GutterY);
        var boxes = Enumerable.Range(0, count).Select(i =>
        {
            var row = i / c;
            var col = i % c;
            return new Box(page.Content.X + col * (w + page.GutterX) + Offset(spec.Distribution, spaceX, col, c),
                page.Content.Y + row * (h + page.GutterY) + Offset(spec.Distribution, spaceY, row, r), w, h);
        });
        return FloatingGrid(page, "Grille " + r + " × " + c, boxes, style, exact);
    }

    private static GridResult FloatingGrid(Page page, string name, IEnumerable<Box> boxes, Frame? style, bool exact)
    {
        var floating = boxes.Select(b => new Floating(Region.Leaf(style), b.RelativeTo(page.Content),
            exact ? b.W : null, exact ? b.H : null)).ToImmutableArray();
        return new(new(name, null, floating, "Grilles"), floating.Length);
    }
}
