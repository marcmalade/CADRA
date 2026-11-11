using System.IO;
using Cadra.Core;

namespace Cadra;

public partial class MainWindow
{
    private void Swap(Guid a, Guid b)
    {
        var page = _vm.Page;
        if (Geometry.Cells(page).Any(c => (c.Id == a || c.Id == b) && Locked(page, c)))
            throw new InvalidOperationException("Une des zones est verrouillée.");
        var first = page.Placements.GetValueOrDefault(a) ?? new();
        var second = page.Placements.GetValueOrDefault(b) ?? new();
        _vm.Update(page with { Placements = page.Placements
            .SetItem(a, first with { PhotoId = second.PhotoId, Manual = true })
            .SetItem(b, second with { PhotoId = first.PhotoId, Manual = true }) });
    }

    private void EditPlacements(Func<Placement, Placement> edit, bool unlock = false)
    {
        var page = _vm.Page;
        var selected = Selection();
        if (selected.Length == 0) return;
        if (selected.Any(c => c.Region.Locked || !unlock && Locked(page, c)))
            throw new InvalidOperationException("Une zone ou sa photo est verrouillée.");
        var items = page.Placements.ToBuilder();
        foreach (var c in selected) items[c.Id] = edit(items.GetValueOrDefault(c.Id) ?? new()) with { Manual = true };
        _vm.Update(page with { Placements = items.ToImmutable() });
    }

    private void PlacementDialog()
    {
        var c = Chosen();
        var p = _vm.Page.Placements.GetValueOrDefault(c.Id) ?? new();
        using var form = new Form(this, "Placement de la photo");
        var mode = form.EnumChoice("Ajustement", p.Fit);
        var crop = p.Crop ?? new Box(0, 0, 1, 1);
        var cx = form.Number("Source X (%)", crop.X * 100);
        var cy = form.Number("Source Y (%)", crop.Y * 100);
        var cw = form.Number("Source largeur (%)", crop.W * 100);
        var ch = form.Number("Source hauteur (%)", crop.H * 100);
        void ToggleCrop()
        {
            foreach (var field in new[] { cx, cy, cw, ch })
                field.Box.IsEnabled = mode.SelectedItem is FitMode.Crop;
        }
        mode.SelectionChanged += (_, _) => ToggleCrop();
        ToggleCrop();
        var auto = form.Flag("Rotation automatique", p.AutoRotate);
        var anchor = form.EnumChoice("Ancrage", p.Anchor);
        var zoom = form.Number("Zoom (1 = 100 %)", p.Zoom);
        var x = form.Number("Décalage X (mm)", p.OffsetX);
        var y = form.Number("Décalage Y (mm)", p.OffsetY);
        var degrees = form.Number("Rotation (°)", p.Degrees);
        var flip = form.Flag("Symétrie horizontale", p.Flip);
        var locked = form.Flag("Verrouiller la photo", p.Locked);
        if (!form.Show()) return;
        EditPlacements(old => old.Locked ? old with { Locked = locked.IsChecked == true } : old with
        {
            Fit = (FitMode)mode.SelectedItem, AutoRotate = auto.IsChecked == true, Anchor = (Anchor)anchor.SelectedItem,
            Crop = mode.SelectedItem is FitMode.Crop
                ? new(cx.Value(0, 99) / 100, cy.Value(0, 99) / 100, cw.Value(1, 100) / 100, ch.Value(1, 100) / 100)
                : old.Crop,
            Zoom = zoom.Value(.05, 100), OffsetX = x.Value(-2000), OffsetY = y.Value(-2000), Degrees = degrees.Value(-3600, 3600),
            Flip = flip.IsChecked == true, Locked = locked.IsChecked == true
        }, unlock: true);
    }

    private void EditRegions(Func<Region, Region> edit, bool allowLocked = false, bool group = false)
    {
        var cells = Selection();
        if (cells.Length == 0) return;
        var page = _vm.Page;
        if (!allowLocked && cells.Any(c => Locked(page, c))) throw new InvalidOperationException("Une zone sélectionnée est verrouillée.");
        var groupId = group ? Guid.NewGuid().ToString("N") : null;
        var template = page.Template;
        foreach (var c in cells) template = Geometry.Rewrite(template, c.Id, r => groupId is null ? edit(r) : r with { Group = groupId });
        _vm.Update(page with { Template = template, Edited = true });
    }

    private void SplitDialog()
    {
        var c = Chosen();
        if (Locked(_vm.Page, c)) throw new InvalidOperationException("Cette zone est verrouillée.");
        using var form = new Form(this, "Subdiviser la zone");
        var r = form.Number("Lignes", 1);
        var k = form.Number("Colonnes", 2);
        var ratio = form.Number("Ratio du premier segment (si 2)", .5);
        if (!form.Show()) return;
        var rows = r.Int(1, 40);
        var columns = k.Int(1, 40);
        var part = ratio.Value(.01, .99);
        var page = _vm.Page;
        _vm.Update(page with { Template = Geometry.Rewrite(page.Template, c.Id, n => Geometry.Split(n, rows, columns, part)) with { Recipe = null }, Edited = true });
    }

    private void FrameDialog()
    {
        var cell = Chosen();
        var prior = cell.Style;
        using var form = new Form(this, "Cadre et masque");
        var shape = form.EnumChoice("Masque", prior.Shape);
        var background = form.Field("Fond (#RRGGBB)", prior.Background);
        var stroke = form.Field("Bordure (#RRGGBB)", prior.Stroke);
        var border = form.Number("Épaisseur de bordure (mm)", prior.Border);
        var pad = form.Number("Passe-partout / marge (mm)", prior.Padding);
        var radius = form.Number("Rayon des angles (mm)", prior.Radius);
        var ratio = form.Number("Rapport largeur/hauteur (0 = libre)", prior.Ratio);
        var ww = form.Number("Fenêtre photo largeur (0 = auto)", prior.WindowW);
        var wh = form.Number("Fenêtre photo hauteur (0 = auto)", prior.WindowH);
        var caption = form.Field("Légende", prior.Caption);
        var inset = InsetsFields(form, "Marge interne de la zone", cell.Region.Inset);
        Frame? imported = prior.Shape == Shape.Svg ? prior : null;
        var svg = new System.Windows.Controls.Button { Content = "Importer un masque SVG…" };
        svg.Click += (_, _) => Safely(() =>
        {
            var file = OpenFile("Masque SVG|*.svg");
            if (file is null) return;
            imported = Imaging.ReadMask(file, prior);
            shape.SelectedItem = Shape.Svg;
        });
        form.Add(svg);
        shape.SelectionChanged += (_, _) =>
        {
            if (shape.SelectedItem is not Shape next || next == Shape.Svg) return;
            var p = Frame.Preset(next);
            background.Text = p.Background;
            pad.Box.Text = p.Padding.ToString();
            border.Box.Text = p.Border.ToString();
            ratio.Box.Text = p.Ratio.ToString("0.####");
            ww.Box.Text = p.WindowW.ToString();
            wh.Box.Text = p.WindowH.ToString();
        };
        if (!form.Show()) return;
        var style = new Frame((Shape)shape.SelectedItem, background.Text.Trim(), stroke.Text.Trim(), border.Value(), pad.Value(),
            radius.Value(), ratio.Value(0, 100), caption.Text.Trim(), ww.Value(), wh.Value(), imported?.SvgPath, imported?.SvgViewBox);
        var margins = ReadInsets(inset);
        EditRegions(r => r with { Style = style, Inset = margins });
    }

    private void BoundsDialog(bool add)
    {
        var page = _vm.Page;
        var region = add ? Region.Leaf() : Chosen().Region;
        var current = add ? FindSpace(Math.Min(40, page.Content.W), Math.Min(50, page.Content.H), allowFallback: true) : Chosen().Bounds;
        using var form = new Form(this, add ? "Nouvelle zone libre" : "Dimensions de la zone");
        var x = form.Number("X (mm)", current.X);
        var y = form.Number("Y (mm)", current.Y);
        var w = form.Number("Largeur (mm)", current.W);
        var h = form.Number("Hauteur (mm)", current.H);
        var exact = form.Flag("Dimensions physiques fixes", true);
        if (!form.Show()) return;
        var box = new Box(x.Value(-page.Bleed), y.Value(-page.Bleed), w.Value(.5), h.Value(.5));
        if (add) AddFloating(region, box, exact: exact.IsChecked == true);
        else
        {
            if (Locked(page, Chosen())) throw new InvalidOperationException("Cette zone est verrouillée.");
            _vm.Update(Geometry.SetBounds(page, new Dictionary<Guid, Box> { [region.Id] = box }, exact: exact.IsChecked == true));
        }
    }

    private Box FindSpace(double w, double h, bool allowFallback = false)
    {
        var area = _vm.Page.Content;
        var occupied = Geometry.Cells(_vm.Page).Select(c => c.Bounds).ToArray();
        var ys = occupied.Select(b => b.Bottom + _vm.Page.GutterY).Prepend(area.Y).Distinct().Order();
        var xs = occupied.Select(b => b.Right + _vm.Page.GutterX).Prepend(area.X).Distinct().Order().ToArray();
        foreach (var y in ys)
            foreach (var x in xs)
            {
                var box = new Box(x, y, w, h);
                if (area.Contains(box) && (_vm.Page.AllowOverlap || !occupied.Any(box.Overlaps))) return box;
            }
        if (allowFallback) return new(area.X, area.Y, w, h);
        throw new InvalidOperationException("Aucune place libre à ces dimensions sur la page.");
    }

    private void AddFloating(Region region, Box box, Placement? p = null, bool exact = true)
    {
        var page = _vm.Page;
        var item = new Floating(region, box.RelativeTo(page.Content), exact ? box.W : null, exact ? box.H : null);
        var update = page with { Template = page.Template with { Floating = page.Template.Floating.Add(item), Recipe = null },
            Placements = p is null ? page.Placements : page.Placements.Add(region.Id, p), Edited = true };
        ProjectStore.CheckPage(update);
        _vm.Cells.Clear();
        _vm.Cells.Add(region.Id);
        _panel = "Zone";
        _vm.Update(update);
    }

    private void CopyCell()
    {
        if (_vm.Cells.Count == 0) return;
        _cellClipboard = Chosen();
        _cellPhotoClipboard = _vm.Page.Placements.GetValueOrDefault(_cellClipboard.Id);
        Notice("Zone copiée");
    }

    private void DuplicateCell()
    {
        var c = Chosen();
        if (Locked(_vm.Page, c)) throw new InvalidOperationException("Cette zone est verrouillée.");
        var p = _vm.Page.Placements.GetValueOrDefault(c.Id);
        AddFloating(c.Region with { Id = Guid.NewGuid(), Locked = false, Inset = default, Group = null },
            FindSpace(c.Bounds.W, c.Bounds.H), p is null ? null : p with { Locked = false, Manual = true });
    }

    private void DeleteCells()
    {
        var page = _vm.Page;
        var cells = Selection();
        if (cells.Any(c => Locked(page, c))) throw new InvalidOperationException("Une zone sélectionnée est verrouillée.");
        var template = page.Template;
        var items = page.Placements;
        foreach (var c in cells) { template = Geometry.Rewrite(template, c.Id, _ => null); items = items.Remove(c.Id); }
        if (cells.Length > 0) _vm.Update(page with { Template = template with { Recipe = null }, Placements = items, Edited = true });
    }

    private void Merge()
    {
        var page = _vm.Page;
        var cells = Selection();
        if (cells.Length < 2) throw new InvalidOperationException("Sélectionnez au moins deux zones contiguës avec Ctrl.");
        if (cells.Any(c => Locked(page, c))) throw new InvalidOperationException("Une zone sélectionnée est verrouillée.");
        var left = cells.Min(c => c.Bounds.X);
        var top = cells.Min(c => c.Bounds.Y);
        var box = new Box(left, top, cells.Max(c => c.Bounds.Right) - left, cells.Max(c => c.Bounds.Bottom) - top);
        var others = Geometry.Cells(page).Where(c => !_vm.Cells.Contains(c.Id));
        if (others.Any(c => box.Overlaps(c.Bounds))) throw new InvalidOperationException("La fusion recouvrirait une autre zone.");
        if (cells.Count(c => page.Placements.GetValueOrDefault(c.Id)?.PhotoId.HasValue == true) > 1 &&
            !Confirm("La zone fusionnée conservera la première photo. Les autres restent dans la bibliothèque. Continuer ?")) return;
        var first = cells[0];
        var frozen = Geometry.SetBounds(page, cells.ToDictionary(c => c.Id, c => c.Bounds), false);
        var template = frozen.Template;
        foreach (var c in cells) template = Geometry.Rewrite(template, c.Id, _ => null);
        var region = first.Region with { Inset = default };
        template = template with { Floating = template.Floating.Add(new(region, box.RelativeTo(page.Content))) };
        var placement = cells.Select(c => page.Placements.GetValueOrDefault(c.Id)).FirstOrDefault(p => p?.PhotoId.HasValue == true);
        var items = page.Placements.RemoveRange(cells.Select(c => c.Id));
        if (placement is not null) items = items.Add(first.Id, placement);
        _vm.Update(page with { Template = template with { Recipe = null }, Placements = items, Edited = true });
    }

    private void ReorderCell(int direction)
    {
        var page = _vm.Page;
        var c = Chosen();
        if (Locked(page, c)) throw new InvalidOperationException("Cette zone est verrouillée.");
        var template = page.Template;
        var index = Array.FindIndex(template.Floating.ToArray(), f => f.Region.Id == c.Id);
        if (index >= 0)
        {
            var next = index + direction;
            var items = template.Floating;
            if (next < 0 || next >= items.Length) return;
            if (items[next].Region.Locked) throw new InvalidOperationException("La zone voisine est verrouillée.");
            template = template with { Floating = items.SetItem(index, items[next]).SetItem(next, items[index]) };
        }
        else if (Geometry.Parent(template, c.Id) is { } parent)
        {
            var nodes = parent.Children;
            index = Array.FindIndex(nodes.ToArray(), x => x.Id == c.Id);
            var next = index + direction;
            if (next < 0 || next >= nodes.Length) return;
            if (!nodes[next].IsLeaf || nodes[next].Locked || page.Placements.GetValueOrDefault(nodes[next].Id)?.Locked == true)
                throw new InvalidOperationException("La zone voisine est protégée ou subdivisée.");
            template = Geometry.Rewrite(template, parent.Id,
                r => r with { Children = nodes.SetItem(index, nodes[next]).SetItem(next, nodes[index]) });
        }
        _vm.Update(page with { Template = template with { Recipe = null }, Edited = true });
    }

    private void AlignDialog()
    {
        var selection = Selection();
        if (selection.Length < 2) throw new InvalidOperationException("Sélectionnez plusieurs zones avec Ctrl.");
        if (selection.Any(c => Locked(_vm.Page, c))) throw new InvalidOperationException("Une zone sélectionnée est verrouillée.");
        var actions = new[] { "Gauche", "Droite", "Haut", "Bas", "Centre horizontal", "Centre vertical", "Distribuer horizontalement", "Distribuer verticalement" };
        using var form = new Form(this, "Aligner les zones");
        var action = form.Choice("Opération", actions, actions[0]);
        if (!form.Show()) return;
        var boxes = selection.ToDictionary(c => c.Id, c => c.Bounds);
        var minX = boxes.Values.Min(b => b.X);
        var minY = boxes.Values.Min(b => b.Y);
        var maxX = boxes.Values.Max(b => b.Right);
        var maxY = boxes.Values.Max(b => b.Bottom);
        if (action.SelectedIndex < 6)
            foreach (var (id, b) in boxes.ToArray())
                boxes[id] = action.SelectedIndex switch
                {
                    0 => b with { X = minX }, 1 => b with { X = maxX - b.W }, 2 => b with { Y = minY }, 3 => b with { Y = maxY - b.H },
                    4 => b with { X = (minX + maxX - b.W) / 2 }, _ => b with { Y = (minY + maxY - b.H) / 2 }
                };
        else
        {
            var x = action.SelectedIndex == 6;
            var cursor = x ? minX : minY;
            var gap = ((x ? maxX - minX : maxY - minY) - boxes.Values.Sum(b => x ? b.W : b.H)) / (boxes.Count - 1);
            foreach (var (id, b) in boxes.OrderBy(p => x ? p.Value.X : p.Value.Y).ToArray())
            {
                boxes[id] = x ? b with { X = cursor } : b with { Y = cursor };
                cursor += (x ? b.W : b.H) + gap;
            }
        }
        _vm.Update(Geometry.SetBounds(_vm.Page, boxes));
    }
}
