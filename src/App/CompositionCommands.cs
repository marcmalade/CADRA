using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Cadra.Core;
using Page = Cadra.Core.Page;

namespace Cadra;

public partial class MainWindow
{
    private static readonly string[] JoinDirections = ["Zone 1 vers zone 2", "Zone 2 vers zone 1"];

    private void SetJoinDirection(int index)
    {
        _prefs = _prefs with { JoinDirection = (EdgeJoinDirection)index };
        Sheet.ReverseJoin = _prefs.JoinDirection == EdgeJoinDirection.SecondToFirst;
    }

    private void CompositionWorkspace()
    {
        _inPrint = _inLab = _fromPrint = _showPhotos = false;
        Sheet.View = Sheet.View with { Clean = false, MultiPage = false };
        _prefs = _prefs with { View = Sheet.View };
    }

    private void ToggleEdgeInspection()
    {
        CompositionWorkspace();
        Sheet.InspectingEdges = !Sheet.InspectingEdges;
        if (Sheet.InspectingEdges)
        {
            SetInspector(true);
            _panel = "Zone";
            Notice($"Cliquez sur deux arêtes. Sens du raccord · {JoinDirections[(int)_prefs.JoinDirection]}. Échap ferme l’outil.");
        }
        Refresh();
    }

    private void MagnetDialog()
    {
        using var form = new Form(this, "Aimants de la planche", 500);
        form.Text("Le cyan indique un axe ou une arête de référence. Le vert indique l’arête déplacée.");
        var edges = form.Flag("Accrocher les contours qui se font face", Sheet.View.EdgeSnap);
        var axes = form.Flag("Aligner bords et centres sur les axes X et Y", Sheet.View.AxisSnap);
        var grid = form.Flag("Accrocher à la grille en dehors des repères", Sheet.View.Snap);
        var range = form.Number("Portée de l’aimant (pixels à l’écran)", Sheet.View.MagnetReach);
        var direction = form.Choice("Sens du raccord", JoinDirections, JoinDirections[(int)_prefs.JoinDirection]);
        form.Text("Maintenez Alt après avoir commencé à déplacer un calque pour suspendre les aimants le temps du geste.");
        if (!form.Show()) return;
        var reach = range.Value(3, 30);
        SetJoinDirection(direction.SelectedIndex);
        ChangeView(v => v with { EdgeSnap = edges.IsChecked == true, AxisSnap = axes.IsChecked == true,
            Snap = grid.IsChecked == true, MagnetReach = reach });
        PersistSettings();
    }

    private void ToggleOverlap()
    {
        var page = _vm.Page with { AllowOverlap = !_vm.Page.AllowOverlap, Edited = true };
        try { _vm.Update(page); }
        catch (InvalidDataException) when (!page.AllowOverlap)
        {
            Notice("Séparez les zones qui se recouvrent avant de désactiver la superposition.");
            Refresh();
        }
    }

    private void JoinEdges()
    {
        if (Sheet.FirstEdge is not { } first || Sheet.SecondEdge is not { } second)
            throw new InvalidOperationException("Cliquez sur deux arêtes de calques différents.");
        var reversed = Sheet.ReverseJoin;
        var (mobile, target) = reversed ? (second, first) : (first, second);
        var page = _vm.Page;
        var cell = Geometry.Cells(page).Single(c => c.Id == mobile.Cell);
        if (Locked(page, cell)) throw new InvalidOperationException("Le calque à déplacer est verrouillé.");
        var position = page.Placements.GetValueOrDefault(cell.Id) ?? new();
        var photo = position.PhotoId is { } id ? _vm.Photos.GetValueOrDefault(id) : null;
        var style = PageRenderer.EffectiveLayer(position, photo) ?? LayerStyle.Framed;
        var curved = mobile.Pick.Edge.Curved || target.Pick.Edge.Curved;
        var references = curved ? new[] { "Points cliqués" } :
            new[] { "Milieux des arêtes", "Points cliqués", "Premières extrémités en regard", "Dernières extrémités en regard" };
        using var form = new Form(this, "Coller deux arêtes", 510, "Coller");
        form.Text($"{JoinDirections[(int)_prefs.JoinDirection]}\n{LayerName(mobile.Cell)} pivote et se déplace vers {LayerName(target.Cell)}. Sur une courbe, le raccord suit la tangente au point cliqué.");
        var alignment = form.Choice("Points à raccorder", references, references[0]);
        var gap = form.Number("Écart (mm, négatif pour recouvrir)", 0);
        var overlap = form.Flag("Autoriser la superposition si nécessaire", true);
        if (!form.Show()) return;

        var (from, to) = (curved ? 1 : alignment.SelectedIndex) switch
        {
            0 => (mobile.Pick.Edge.Center, target.Pick.Edge.Center),
            2 => (mobile.Pick.Edge.A, target.Pick.Edge.B),
            3 => (mobile.Pick.Edge.B, target.Pick.Edge.A),
            _ => (mobile.Pick.Point, target.Pick.Point)
        };
        var offset = gap.Value(-200, 200);
        var join = EdgeJoin.Between(mobile.Pick.Tangent, from, target.Pick.Tangent, to,
            new(cell.Bounds.CenterX, cell.Bounds.CenterY), offset);
        var b = cell.Bounds;
        var newBox = b with { X = b.X + join.Translation.X, Y = b.Y + join.Translation.Y };
        var collides = Geometry.Cells(page).Any(c => c.Id != cell.Id && c.Bounds.Overlaps(newBox));
        var next = Geometry.SetBounds(page, new Dictionary<Guid, Box> { [cell.Id] = newBox });
        var rotation = Math.IEEERemainder(style.Rotation + join.Rotation, 360);
        if (Math.Abs(rotation) < .00005) rotation = 0;
        next = next with
        {
            AllowOverlap = next.AllowOverlap || collides && overlap.IsChecked == true,
            Placements = next.Placements.SetItem(cell.Id, (next.Placements.GetValueOrDefault(cell.Id) ?? position) with
            { Layer = style with { Rotation = rotation }, Manual = true })
        };
        _vm.Update(next);
        var landed = to - target.Pick.Tangent.Along.Left * offset;
        if (reversed) Sheet.RefreshJoined(target.Cell, to, cell.Id, landed);
        else Sheet.RefreshJoined(cell.Id, landed, target.Cell, to);
        RefreshInspector();
        Notice($"Arêtes raccordées · rotation {rotation:0.###}° · écart {offset:0.###} mm");
    }

    private static bool HasLayer(Page page, Cell cell) => page.Placements.GetValueOrDefault(cell.Id) is { } p &&
        (p.PhotoId.HasValue || p.Layer is not null);

    private void LayerStack()
    {
        CompositionWorkspace();
        Sheet.InspectingEdges = false;
        var page = _vm.Page;
        var stack = PageRenderer.LayerOrder(page).Where(c => HasLayer(page, c)).Reverse().ToArray();
        if (stack.Length == 0) { Notice("Ajoutez une photo ou une forme pour créer un calque."); Refresh(); return; }
        using var form = new Form(this, "Calques de la planche", 460, "Sélectionner");
        form.Text("Le premier de la liste est au premier plan. Sélectionnez un calque même s’il est recouvert.");
        var labels = stack.Select((c, i) => $"{stack.Length - i}  ·  {LayerName(c.Id)}" + (Locked(page, c) ? "  ·  Verrouillé" : "")).ToArray();
        var list = new ListBox
        {
            ItemsSource = labels, SelectionMode = SelectionMode.Extended,
            Height = Math.Clamp(stack.Length * 31, 86, 360),
        };
        for (var i = 0; i < stack.Length; i++)
            if (_vm.Cells.Contains(stack[i].Id)) list.SelectedItems.Add(labels[i]);
        if (list.SelectedItems.Count == 0) list.SelectedIndex = 0;
        AutomationProperties.SetName(list, "Calques du premier à l’arrière-plan");
        list.MouseDoubleClick += (_, _) => { if (list.SelectedIndex >= 0) form.Window.DialogResult = true; };
        form.Add(list);
        if (form.Show() && list.SelectedIndex >= 0)
        {
            _vm.Cells.Clear();
            _vm.Cells.UnionWith(list.SelectedItems.OfType<string>().Select(label => stack[Array.IndexOf(labels, label)].Id));
            _panel = "Zone";
        }
        Refresh();
    }

    private string LayerName(Guid cell)
    {
        var photo = _vm.Page.Placements.GetValueOrDefault(cell)?.PhotoId;
        return photo.HasValue && _vm.Photos.TryGetValue(photo.Value, out var entry) ? entry.Name : "Forme";
    }

    private void ReorderLayers(int step)
    {
        var page = _vm.Page;
        var selection = Selection();
        var moving = selection.Where(c => HasLayer(page, c) && !Locked(page, c)).Select(c => c.Id).ToHashSet();
        if (moving.Count == 0)
        {
            if (selection.Length == 1 && !HasLayer(page, selection[0]) && Math.Abs(step) == 1) ReorderCell(step);
            return;
        }
        var stack = PageRenderer.LayerOrder(page).Where(c => HasLayer(page, c)).ToList();
        var before = stack.Select(c => c.Id).ToArray();
        if (Math.Abs(step) > 1)
            stack = stack.OrderBy(c => moving.Contains(c.Id) ? Math.Sign(step) : 0).ToList();
        else
            for (var i = step > 0 ? stack.Count - 2 : 1; i >= 0 && i < stack.Count; i -= step)
            {
                var j = i + step;
                if (j >= 0 && j < stack.Count && moving.Contains(stack[i].Id) && !moving.Contains(stack[j].Id))
                    (stack[i], stack[j]) = (stack[j], stack[i]);
            }
        if (stack.Select(c => c.Id).SequenceEqual(before)) return;
        var placements = page.Placements.ToBuilder();
        for (var i = 0; i < stack.Count; i++)
            placements[stack[i].Id] = placements[stack[i].Id] with { Stack = i + 1 };
        _vm.Update(page with { Placements = placements.ToImmutable(), Edited = true });
    }

    private void AddPhotoLayers(Guid[] ids, SheetPoint? point = null, bool overlap = false)
    {
        if (_busy || ids.Length == 0) return;
        var page = _vm.Page;
        if (page.Template.Name == "Cadre" && page.Placements.IsEmpty && page.Template.Root is { Locked: false, IsLeaf: true })
            page = page with { Template = Cadra.Core.Template.Blank };
        page = page with { AllowOverlap = page.AllowOverlap || overlap, Edited = true };
        var occupied = Geometry.Cells(page).Select(c => c.Bounds).ToList();
        if (ids.Length > Geometry.MaxCells - occupied.Count)
            throw new InvalidOperationException($"Une planche accepte jusqu’à {Geometry.MaxCells} zones et calques.");
        var floating = page.Template.Floating.ToBuilder();
        var placements = page.Placements.ToBuilder();
        var order = Math.Max(0, placements.Values.Select(p => p.Stack).DefaultIfEmpty().Max());
        if (order > 999000)
        {
            order = 0;
            foreach (var c in PageRenderer.LayerOrder(page).Where(c => placements.ContainsKey(c.Id)))
                placements[c.Id] = placements[c.Id] with { Stack = ++order };
        }
        var added = new List<Guid>();
        var area = page.Content;
        if (Math.Min(area.W, area.H) < .1) throw new InvalidOperationException("La surface utile de la planche est trop petite.");
        foreach (var id in ids.Where(_vm.Photos.ContainsKey))
        {
            var photo = _vm.Photos[id];
            var size = new Box(0, 0, Math.Min(58, area.W), Math.Min(58, area.H)).Fit(photo.Aspect);
            var box = size with { W = Math.Max(.1, size.W), H = Math.Max(.1, size.H) };
            if (point is { } p && (page.AllowOverlap || added.Count == 0))
            {
                box = box with { X = Math.Clamp(p.X - box.W / 2 + 3 * added.Count, area.X, area.Right - box.W),
                    Y = Math.Clamp(p.Y - box.H / 2 + 3 * added.Count, area.Y, area.Bottom - box.H) };
            }
            if (point is null || !page.AllowOverlap && occupied.Any(box.Overlaps) || !area.Contains(box))
            {
                var free = FindLayerSpace(page, box, occupied);
                if (free.Valid) box = free;
                else if (page.AllowOverlap) box = box with { X = Math.Min(area.Right - box.W, area.X + 3 * added.Count),
                    Y = Math.Min(area.Bottom - box.H, area.Y + 3 * added.Count) };
                else throw new InvalidOperationException("La planche manque de place. Activez Superposition ou ajoutez une page.");
            }
            var region = Region.Leaf();
            floating.Add(new(region, box.RelativeTo(area), box.W, box.H));
            placements.Add(region.Id, new(PhotoId: id, Fit: FitMode.Fit, Manual: true, Layer: LayerStyle.Cutout, Stack: ++order));
            occupied.Add(box);
            added.Add(region.Id);
        }
        if (added.Count == 0) return;
        var next = page with { Template = page.Template with { Floating = floating.ToImmutable(), Recipe = null }, Placements = placements.ToImmutable() };
        ProjectStore.CheckPage(next);
        CompositionWorkspace();
        Sheet.InspectingEdges = false;
        _panel = "Zone";
        _vm.Cells.Clear();
        _vm.Cells.UnionWith(added);
        _vm.Update(next);
        Notice($"{added.Count} calque(s) ajouté(s) à la planche");
    }

    private static Box FindLayerSpace(Page page, Box size, List<Box> occupied)
    {
        var area = page.Content;
        var ordered = occupied.OrderBy(b => b.X).ToArray();
        var rows = occupied.Select(b => b.Bottom + page.GutterY).Prepend(area.Y)
            .Where(y => y >= area.Y && y + size.H <= area.Bottom + 1e-7).Distinct().Order();
        foreach (var y in rows)
        {
            var x = area.X;
            foreach (var b in ordered)
            {
                if (y >= b.Bottom || y + size.H <= b.Y || x >= b.Right) continue;
                if (x + size.W <= b.X) break;
                x = b.Right + page.GutterX;
            }
            var result = size with { X = x, Y = y };
            if (area.Contains(result)) return result;
        }
        return default;
    }
}
