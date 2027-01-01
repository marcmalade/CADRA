using System.IO;
using System.Windows.Controls;
using Cadra.Core;
using Frame = Cadra.Core.Frame;
using Page = Cadra.Core.Page;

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

    private void EditPlacements(Func<Placement, Placement> edit)
    {
        var page = _vm.Page;
        var selected = Selection();
        if (selected.Length == 0) return;
        if (selected.Any(c => Locked(page, c)))
            throw new InvalidOperationException("Une zone ou sa photo est verrouillée.");
        var items = page.Placements.ToBuilder();
        foreach (var c in selected) items[c.Id] = edit(items.GetValueOrDefault(c.Id) ?? new()) with { Manual = true };
        _vm.Update(page with { Placements = items.ToImmutable() });
    }

    private void PlacementDialog()
    {
        var page = _vm.Page;
        var cells = Selection().Where(c => !c.Region.Locked && page.Placements.GetValueOrDefault(c.Id)?.PhotoId.HasValue == true).ToArray();
        if (cells.Length == 0) throw new InvalidOperationException("Sélectionnez une zone photo modifiable.");
        var p = page.Placements[cells[0].Id];
        using var form = new Form(this, cells.Length == 1 ? "Placement de la photo" : $"Placement de {cells.Length} photos");
        if (cells.Length > 1) form.Text("Les champs modifiés s’appliquent aux photos sélectionnées.");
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
        var edits = new FormEdits([mode, cx.Box, cy.Box, cw.Box, ch.Box, auto, anchor, zoom.Box, x.Box, y.Box, degrees.Box, flip, locked]);
        if (!form.Show() || !edits.Any) return;
        var fit = edits.Has(mode) ? (FitMode?)mode.SelectedItem : null;
        var changeLock = edits.Flag(locked);
        var newAnchor = edits.Has(anchor) ? (Anchor?)anchor.SelectedItem : null;
        var cropX = edits.Value(cx, 0, 99) / 100;
        var cropY = edits.Value(cy, 0, 99) / 100;
        var cropW = edits.Value(cw, 1, 100) / 100;
        var cropH = edits.Value(ch, 1, 100) / 100;
        var items = page.Placements.ToBuilder();
        foreach (var c in cells)
        {
            var old = items[c.Id];
            if (old.Locked && changeLock != false) continue;
            var source = old.Crop ?? new Box(0, 0, 1, 1);
            Box? replacement = (fit ?? old.Fit) == FitMode.Crop && (cropX.HasValue || cropY.HasValue || cropW.HasValue || cropH.HasValue)
                ? new(cropX ?? source.X, cropY ?? source.Y, cropW ?? source.W, cropH ?? source.H) : old.Crop;
            items[c.Id] = old with
            {
                Fit = fit ?? old.Fit, AutoRotate = edits.Flag(auto) ?? old.AutoRotate, Anchor = newAnchor ?? old.Anchor,
                Crop = replacement, Zoom = edits.Value(zoom, .05, 100) ?? old.Zoom,
                OffsetX = edits.Value(x, -2000) ?? old.OffsetX, OffsetY = edits.Value(y, -2000) ?? old.OffsetY,
                Degrees = edits.Value(degrees, -3600, 3600) ?? old.Degrees, Flip = edits.Flag(flip) ?? old.Flip,
                Locked = changeLock ?? old.Locked, Manual = true
            };
        }
        _vm.Update(page with { Placements = items.ToImmutable() });
    }

    private void EditRegions(Func<Region, Region> edit, bool group = false, bool skipLocked = false)
    {
        var cells = Selection();
        var page = _vm.Page;
        if (skipLocked) cells = cells.Where(c => !Locked(page, c)).ToArray();
        else if (cells.Any(c => Locked(page, c))) throw new InvalidOperationException("Une zone sélectionnée est verrouillée.");
        if (cells.Length == 0) return;
        var groupId = group ? Guid.NewGuid().ToString("N") : null;
        var template = page.Template;
        foreach (var c in cells) template = Geometry.Rewrite(template, c.Id, r => groupId is null ? edit(r) : r with { Group = groupId });
        _vm.Update(page with { Template = template, Edited = true });
    }

    private void SetZoneLocks()
    {
        var page = _vm.Page;
        var cells = Selection();
        if (cells.Length == 0) return;
        var locking = !cells.All(c => Locked(page, c));
        var template = page.Template;
        var placements = page.Placements.ToBuilder();
        foreach (var cell in cells)
        {
            template = Geometry.Rewrite(template, cell.Id, r => r with { Locked = locking });
            if (!locking && placements.TryGetValue(cell.Id, out var place))
                placements[cell.Id] = place with { Locked = false };
        }
        _vm.Update(page with { Template = template, Placements = placements.ToImmutable(), Edited = true });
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
        var selected = Selection().Where(c => !Locked(_vm.Page, c)).ToArray();
        if (selected.Length == 0) throw new InvalidOperationException("Sélectionnez une zone modifiable.");
        var cell = selected[0];
        var prior = cell.Style;
        using var form = new Form(this, "Cadre et masque");
        if (selected.Length > 1) form.Text("Les champs modifiés s’appliquent à toutes les zones modifiables.");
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
        var edits = new FormEdits(new Control[] { shape, background, stroke, border.Box, pad.Box, radius.Box, ratio.Box, caption, ww.Box, wh.Box }
            .Concat(inset.Select(f => f.Box)));
        if (!form.Show()) return;
        var changedShape = edits.Has(shape) || imported?.SvgPath != prior.SvgPath || imported?.SvgViewBox != prior.SvgViewBox;
        if (!changedShape && !edits.Any) return;
        EditRegions(r =>
        {
            var style = r.Style ?? new();
            var nextShape = changedShape ? (Shape)shape.SelectedItem : style.Shape;
            return r with
            {
                Style = style with
                {
                    Shape = nextShape, Background = edits.Text(background) ?? style.Background, Stroke = edits.Text(stroke) ?? style.Stroke,
                    Border = edits.Value(border) ?? style.Border, Padding = edits.Value(pad) ?? style.Padding,
                    Radius = edits.Value(radius) ?? style.Radius, Ratio = edits.Value(ratio, 0, 100) ?? style.Ratio,
                    Caption = edits.Text(caption) ?? style.Caption, WindowW = edits.Value(ww) ?? style.WindowW, WindowH = edits.Value(wh) ?? style.WindowH,
                    SvgPath = changedShape ? (nextShape == Shape.Svg ? imported?.SvgPath : null) : style.SvgPath,
                    SvgViewBox = changedShape ? (nextShape == Shape.Svg ? imported?.SvgViewBox : null) : style.SvgViewBox
                },
                Inset = new(edits.Value(inset[0]) ?? r.Inset.Left, edits.Value(inset[1]) ?? r.Inset.Top,
                    edits.Value(inset[2]) ?? r.Inset.Right, edits.Value(inset[3]) ?? r.Inset.Bottom)
            };
        }, skipLocked: true);
    }

    private void AddZoneDialog()
    {
        var page = _vm.Page;
        var current = FindSpace(Math.Min(40, page.Content.W), Math.Min(50, page.Content.H), allowFallback: true);
        using var form = new Form(this, "Nouvelle zone libre");
        var x = form.Number("X (mm)", current.X);
        var y = form.Number("Y (mm)", current.Y);
        var w = form.Number("Largeur (mm)", current.W);
        var h = form.Number("Hauteur (mm)", current.H);
        var exact = form.Flag("Dimensions physiques fixes", true);
        if (!form.Show()) return;
        var box = new Box(x.Value(-page.Bleed), y.Value(-page.Bleed), w.Value(.5), h.Value(.5));
        AddFloating(Region.Leaf(), box, exact: exact.IsChecked == true);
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
