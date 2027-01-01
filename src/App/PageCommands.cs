using System.Collections.Immutable;
using System.IO;
using System.Printing;
using System.Windows.Controls;
using Page = Cadra.Core.Page;
using Grid = Cadra.Core.Grid;
using Cadra.Core;

namespace Cadra;

public partial class MainWindow
{
    private Cell[] Selection() => Geometry.Cells(_vm.Page).Where(c => _vm.Cells.Contains(c.Id)).ToArray();
    private Cell Chosen() => Selection().FirstOrDefault() ?? throw new InvalidOperationException("Sélectionnez une zone sur la page.");
    private static bool Locked(Page p, Cell c) => c.Region.Locked || p.Placements.GetValueOrDefault(c.Id)?.Locked == true;

    private void ReplacePage(Page page)
    {
        var old = _vm.Page;
        var cells = Geometry.Cells(old);
        if (cells.Any(c => Locked(old, c)))
            throw new InvalidOperationException("Déverrouillez les zones protégées avant de remplacer la composition.");
        var destinations = Geometry.Cells(page);
        var used = cells.Select(c => old.Placements.GetValueOrDefault(c.Id)).OfType<Placement>()
            .Where(p => p.PhotoId.HasValue).ToArray();
        if ((old.Edited || used.Any(p => p.Manual) || used.Length > destinations.Length) &&
            !Confirm("Appliquer cette composition ? Les photos sont replacées dans l’ordre des zones. Les autres restent dans la bibliothèque.")) return;
        var placements = destinations.Zip(used, (c, p) => (c.Id, p)).ToImmutableDictionary(x => x.Id, x => x.p);
        _vm.Cells.Clear();
        _showPhotos = false;
        _panel = "Page";
        _vm.Update(page with { Placements = placements, Edited = true });
    }

    private void GridDialog()
    {
        var page = _vm.Page;
        using var form = new Form(this, "Grille intelligente", 480);
        var mode = form.EnumChoice("Mode", GridMode.AutoGrid);
        var rows = form.Number("Lignes (0 = auto)", 4);
        var cols = form.Number("Colonnes (0 = auto)", 4);
        var count = form.Number("Nombre de photos (0 = auto)", 0);
        var width = form.Number("Largeur / côté commun (mm)", 0);
        var height = form.Number("Hauteur (mm)", 0);
        var ratio = form.Number("Rapport largeur/hauteur (0 = libre)", 0);
        var gx = form.Number("Gouttière horizontale (mm)", page.GutterX);
        var gy = form.Number("Gouttière verticale (mm)", page.GutterY);
        var distribution = form.EnumChoice("Distribution", Distribution.Center);
        var rotate = form.Flag("Pivoter la grille ou les dimensions", false);
        var optimize = form.Flag("Maximiser le nombre de cadres en taille exacte", false);
        optimize.IsEnabled = false;
        mode.SelectionChanged += (_, _) =>
        {
            optimize.IsEnabled = mode.SelectedItem is GridMode.ExactSize;
            var automatic = mode.SelectedItem is not (GridMode.AutoGrid or GridMode.FreeLayout);
            rows.Box.Text = cols.Box.Text = automatic ? "0" : "4";
            width.Box.Text = automatic ? "50" : "0";
            height.Box.Text = mode.SelectedItem is GridMode.ExactSize ? "70" : "0";
        };
        if (!form.Show()) return;
        var selected = SelectedPhotos();
        var photos = selected.Length > 0 ? selected : _vm.Project.Photos.ToArray();
        page = page with { GutterX = gx.Value(0, 200), GutterY = gy.Value(0, 200) };
        var spec = new GridSpec((GridMode)mode.SelectedItem, rows.Int(0, 40), cols.Int(0, 40), count.Int(0, 400),
            width.Value(), height.Value(), ratio.Value(0, 100), (Distribution)distribution.SelectedItem, rotate.IsChecked == true, optimize.IsEnabled && optimize.IsChecked == true);
        ReplacePage(page with { Template = Grid.Build(page, spec, photos).Template });
    }

    private void PaperDialog()
    {
        var page = _vm.Page;
        using var form = new Form(this, "Format, marges et découpe");
        var preset = form.Choice("Format", Paper.Presets.Select(p => p.Name).Append("Personnalisé"),
            Paper.Presets.Any(p => p.Name == page.Paper.Name) ? page.Paper.Name : "Personnalisé");
        var w = form.Number("Largeur (mm)", page.Paper.Width);
        var h = form.Number("Hauteur (mm)", page.Paper.Height);
        var landscape = form.Flag("Paysage", page.Paper.Width > page.Paper.Height);
        landscape.Click += (_, _) => { (w.Box.Text, h.Box.Text) = (h.Box.Text, w.Box.Text); };
        preset.SelectionChanged += (_, _) =>
        {
            var chosen = Paper.Presets.FirstOrDefault(p => p.Name == preset.SelectedItem as string);
            if (chosen is null) return;
            w.Box.Text = (landscape.IsChecked == true ? chosen.Height : chosen.Width).ToString();
            h.Box.Text = (landscape.IsChecked == true ? chosen.Width : chosen.Height).ToString();
        };
        var linked = form.Flag("Synchroniser les marges de composition", false);
        var margins = InsetsFields(form, "Marge", page.Margins);
        var printable = InsetsFields(form, "Marge non imprimable", page.PrintableMargins);
        var readDriver = new Button { Content = "Lire les marges du pilote…" };
        readDriver.Click += (_, _) => Safely(() =>
        {
            using var server = new LocalPrintServer();
            using var queues = server.GetPrintQueues();
            var printers = queues.OrderBy(q => q.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            try
            {
                if (printers.Length == 0) throw new InvalidOperationException("Windows ne signale aucune imprimante.");
                using var pick = new Form(form.Window, "Zone imprimable du pilote");
                var choices = printers.Select(q => q.Name).ToArray();
                var chosen = pick.Choice("Imprimante", choices, choices[0]);
                if (!pick.Show()) return;
                var queue = printers[chosen.SelectedIndex];
                var paper = new Paper("Papier", w.Value(10), h.Value(10));
                var result = PrinterGeometry.Margins(queue, PrinterGeometry.ForPaper(queue, paper), paper);
                var values = new[] { result.Left, result.Top, result.Right, result.Bottom };
                for (var i = 0; i < values.Length; i++) printable[i].Box.Text = values[i].ToString("0.####");
            }
            finally { foreach (var printer in printers) printer.Dispose(); }
        });
        form.Add(readDriver);
        var gx = form.Number("Gouttière horizontale (mm)", page.GutterX);
        var gy = form.Number("Gouttière verticale (mm)", page.GutterY);
        var safety = form.Number("Zone de sécurité (mm)", page.Safety);
        var bleed = form.Number("Fond perdu (mm)", page.Bleed);
        var background = form.Field("Fond (#RRGGBB)", page.Background);
        var cuts = form.EnumChoice("Découpe", page.Cuts);
        var overlap = form.Flag("Autoriser les chevauchements", page.AllowOverlap);
        if (!form.Show()) return;
        var newW = w.Value(10);
        var newH = h.Value(10);
        var name = preset.SelectedItem as string ?? "Personnalisé";
        var paperPreset = Paper.Presets.FirstOrDefault(p => p.Name == name);
        if (paperPreset is not null && !((paperPreset.Width == newW && paperPreset.Height == newH) ||
            (paperPreset.Height == newW && paperPreset.Width == newH))) name = "Personnalisé";
        var update = page with
        {
            Paper = new(name, newW, newH), Margins = linked.IsChecked == true ? Insets.All(margins[0].Value()) : ReadInsets(margins),
            PrintableMargins = ReadInsets(printable), GutterX = gx.Value(0, 200), GutterY = gy.Value(0, 200),
            Safety = safety.Value(0, 200), Bleed = bleed.Value(0, 200), Background = background.Text.Trim(),
            Cuts = (Cuts)cuts.SelectedItem, AllowOverlap = overlap.IsChecked == true, Edited = true
        };
        if (page.Paper.Width != newW || page.Paper.Height != newH || update.Margins != page.Margins ||
            update.GutterX != page.GutterX || update.GutterY != page.GutterY)
        {
            var placed = Geometry.Cells(page).Select(c => page.Placements.GetValueOrDefault(c.Id)?.PhotoId)
                .OfType<Guid>().Select(id => _vm.Photos[id]).ToArray();
            update = Grid.Reflow(page, update, placed.Length == 0 ? _vm.Project.Photos : placed);
        }
        _vm.Update(update);
    }

    private static NumberField[] InsetsFields(Form form, string label, Insets v) =>
        [form.Number(label + " gauche (mm)", v.Left), form.Number(label + " haut (mm)", v.Top),
         form.Number(label + " droite (mm)", v.Right), form.Number(label + " bas (mm)", v.Bottom)];

    private static Insets ReadInsets(NumberField[] f) => new(f[0].Value(), f[1].Value(), f[2].Value(), f[3].Value());

    private void InsertPage(Page page)
    {
        var next = _vm.Index + 1;
        _vm.Change(_vm.Project with { Pages = _vm.Project.Pages.Insert(next, page) });
        _vm.SelectPage(next);
    }

    private void DuplicatePage()
    {
        var page = _vm.Page;
        var copy = Geometry.Duplicate(page.Template, out var ids);
        InsertPage(page with { Id = Guid.NewGuid(), Template = copy, Generated = false,
            Placements = page.Placements.ToImmutableDictionary(p => ids[p.Key], p => p.Value) });
    }

    private void DeletePage()
    {
        if (Geometry.Cells(_vm.Page).Any(c => Locked(_vm.Page, c)))
            throw new InvalidOperationException("La page contient des zones verrouillées.");
        if (_vm.Page.Placements.Values.Any(x => x.PhotoId.HasValue) && !Confirm("Supprimer cette page ?")) return;
        var pages = _vm.Project.Pages.RemoveAt(_vm.Index);
        _vm.Cells.Clear();
        _vm.Change(_vm.Project with { Pages = pages.IsEmpty ? [Page.Create(Cadra.Core.Template.Blank)] : pages });
    }

    private void MovePage(int direction)
    {
        var next = _vm.Index + direction;
        var pages = _vm.Project.Pages;
        if (next < 0 || next >= pages.Length) return;
        _vm.Change(_vm.Project with { Pages = pages.SetItem(_vm.Index, pages[next]).SetItem(next, _vm.Page) });
        _vm.SelectPage(next);
    }

    private void FlowDialog()
    {
        using var form = new Form(this, "Mode de pagination");
        var values = new[] { "Automatique", "Manuel", "Hybride" };
        var mode = form.Choice("Remplissage", values, values[(int)_vm.Project.Flow]);
        form.Text("Hybride conserve les placements manuels. Les zones verrouillées sont préservées dans tous les modes.");
        if (form.Show()) _vm.Change(_vm.Project with { Flow = (Flow)mode.SelectedIndex });
    }

    private void Paginate()
    {
        if (_vm.Project.Photos.IsEmpty) { Notice("Importez des photos pour paginer"); return; }
        if (_vm.Project.Flow == Flow.Auto && _vm.Project.Pages.Any(p => p.Placements.Values.Any(x => x.Manual && !x.Locked)) &&
            !Confirm("Le mode automatique peut réordonner les placements manuels. Continuer ?")) return;
        _vm.Change(Pagination.Distribute(_vm.Project, _vm.Page));
        _showPhotos = false;
        Refresh();
        var pages = _vm.Project.Pages;
        Notice($"{pages.Length} page(s) · {pages.Sum(p => p.Placements.Values.Count(x => x.PhotoId.HasValue))} placement(s)");
    }

    private void Put(Guid? target, Guid[] ids)
    {
        if (_busy || ids.Length == 0) return;
        var page = _vm.Page;
        var cells = Geometry.Cells(page);
        target ??= cells.FirstOrDefault(c => !Locked(page, c) && page.Placements.GetValueOrDefault(c.Id)?.PhotoId is null)?.Id;
        if (!target.HasValue) throw new InvalidOperationException("Sélectionnez une zone de destination ou ajoutez une page.");
        var next = Pagination.Put(page, target.Value, ids, _vm.Photos);
        _showPhotos = false;
        _panel = "Zone";
        _vm.Cells.Clear();
        _vm.Cells.Add(target.Value);
        _vm.Update(next);
        Notice($"{next.Placements.Values.Count(p => p.PhotoId.HasValue)} photo(s) sur la page");
    }
}
