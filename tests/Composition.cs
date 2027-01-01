using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Cadra;
using Cadra.Core;
using Cadra.Output;
using SkiaSharp;

internal static partial class Program
{
    private static void Composition(string root)
    {
        var output = Path.Combine(root, "composition");
        Directory.CreateDirectory(output);
        var blue = new SKColor(29, 96, 193);
        var orange = new SKColor(226, 81, 42);
        var lower = CreateLayerSource("Bleu", blue);
        var upper = CreateLayerSource("Orange", orange);
        var mask = new CutoutMask(CutoutShape.Rectangle, PhotoCutout.Unit);
        var cut = upper with { Cutout = new(PhotoCutout.Unit, [mask]) };
        var back = Region.Leaf();
        var front = Region.Leaf();
        var page = Page.Create(Template.Blank) with { AllowOverlap = true, Background = "#E9E9E9" };
        page = AddLayer(page, back, new(15, 20, 90, 70), new(lower.Id, Stack: 1));
        page = AddLayer(page, front, new(50, 20, 55, 70), new(cut.Id, Stack: 2));
        var project = Project.New() with { Photos = [lower, cut], Pages = [page] };
        var photos = project.Photos.ToDictionary(p => p.Id);

        Page Style(LayerStyle style) => page with { Placements = page.Placements.SetItem(front.Id, page.Placements[front.Id] with { Layer = style }) };

        Test("Photo · quarts de tour réversibles, aperçu complet et cadrage récupérable", () =>
        {
            using var bitmap = new SKBitmap(120, 60);
            using (var draw = new SKCanvas(bitmap))
            {
                draw.Clear(SKColors.Lime);
                using var paint = new SKPaint { Color = SKColors.Red };
                draw.DrawRect(0, 0, 30, 60, paint);
                paint.Color = SKColors.Blue;
                draw.DrawRect(90, 0, 30, 60, paint);
            }
            var source = lower with { Width = 120, Height = 60 };
            var left = source.Turn(-1);
            Assert(left.DisplayWidth == 60 && left.DisplayHeight == 120 && left.Turns == 3 && left.Turn(1) == source);
            var rotatedLeft = MainWindow.UncroppedRotationPreview(bitmap, -90);
            var rotatedRight = MainWindow.UncroppedRotationPreview(bitmap, 90);
            Assert(rotatedLeft.PixelWidth == 60 && rotatedLeft.PixelHeight == 120 && rotatedRight.PixelWidth == 60);
            Assert(rotatedRight.PixelHeight == 120 && MainWindow.UncroppedRotationPreview(bitmap, 30).PixelHeight > 60);
            var explicitCrop = new Box(.1, .2, .8, .7);
            var placement = new Placement(source.Id, FitMode.Fill, Crop: explicitCrop);
            var pivoted = placement.Turn(1);
            Assert(pivoted.Crop == explicitCrop && pivoted.Fit == FitMode.Fill && pivoted.Degrees == 90);
            var square = new Box(20, 20, 60, 60);
            Assert(PageRenderer.FitPhoto(source, pivoted, square, null).Crop == PhotoCutout.Unit);
            var frame = Region.Leaf();
            var blank = Page.Create(Template.Blank) with { Background = "#272727" };
            var pictures = new Dictionary<Guid, Photo> { [source.Id] = source };
            using var sheet = new SKBitmap(210, 297);
            using var canvas = new SKCanvas(sheet);
            PageRenderer.Draw(canvas, AddLayer(blank, frame, square, pivoted), pictures, (_, _, _) => bitmap, 1);
            Assert(sheet.GetPixel(50, 25) == SKColors.Lime && sheet.GetPixel(50, 75) == SKColors.Lime);
            Assert(sheet.GetPixel(50, 19) == new SKColor(39, 39, 39));
            PageRenderer.Draw(canvas, AddLayer(blank, frame, square, pivoted with { Fit = FitMode.Fit }), pictures, (_, _, _) => bitmap, 1);
            Assert(sheet.GetPixel(50, 25) == SKColors.Red && sheet.GetPixel(50, 75) == SKColors.Blue);
        });

        Test("Photo · la version éditée s’ajoute après les originaux et conserve les sources", () =>
        {
            var incoming = cut with { Turns = 3 };
            var edited = project with { Photos = project.Photos.SetItem(1, incoming) };
            var appended = PhotoVersions.AppendEdit(project, edited, cut.Id, out var added);
            Assert(added is not null && added.Id != cut.Id && added.Path == cut.Path && added.Cutout == cut.Cutout && added.Turns == 3);
            Assert(appended.Photos.Take(2).SequenceEqual(project.Photos) && appended.Photos[^1] == added);
            Assert(appended.Pages[0].Placements[front.Id].PhotoId == cut.Id);
            Assert(ReferenceEquals(PhotoVersions.AppendEdit(project, project, cut.Id, out var unchanged), project) && unchanged is null);
            var path = Path.Combine(output, "Versions-orientees.cadra");
            var store = new ProjectStore(Path.Combine(output, "cache-versions"));
            store.Save(appended, path, true);
            var result = store.Load(path);
            Assert(result.Photos.Select(p => p.Id).SequenceEqual(appended.Photos.Select(p => p.Id)) && result.Photos[^1].Turns == 3);
            Assert(result.Photos[1].Path == result.Photos[^1].Path && result.Photos[1].Turns == 0);

            var state = DevelopState.New.Change(new(Creative: new(CreativeEffect.Negative)), "Négatif");
            var tinted = project with { Photos = project.Photos.SetItem(0, lower with { Development = state }) };
            var withEdit = PhotoVersions.AppendEdit(project, tinted, lower.Id, out var retouched);
            Assert(retouched is not null);
            var recipe = Development.Resolve(withEdit, retouched!);
            var naturalPixel = new byte[4];
            var editedPixel = new byte[4];
            Imaging.Thumbnail(lower).CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), naturalPixel, 4, 0);
            Imaging.Thumbnail(retouched!, recipe).CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), editedPixel, 4, 0);
            Assert(!naturalPixel.SequenceEqual(editedPixel));
        });

        Test("Édition en direct · changements gardés à la sélection suivante et geste annulable", () =>
        {
            var vm = new Workspace();
            vm.Open(project, null, 60);
            var sourcePhotos = vm.Photos;
            vm.Cells.Add(front.Id);
            var gesture = new object();
            foreach (var angle in new[] { 16d, 24d, 38d })
                vm.Update(new ZoneEdits(new(), new(Rotation: angle)).Apply(vm.Page, vm.Cells, vm.Photos), gesture);
            vm.Cells.Clear();
            vm.Cells.Add(back.Id);
            Assert(vm.Page.Placements[front.Id].Layer?.Rotation == 38 && vm.Dirty && ReferenceEquals(sourcePhotos, vm.Photos));
            vm.Update(new ZoneEdits(new(), new(Opacity: .55)).Apply(vm.Page, vm.Cells, vm.Photos), new object());
            vm.Undo.Execute(null);
            Assert(vm.Page.Placements[back.Id].Layer is null && vm.Page.Placements[front.Id].Layer?.Rotation == 38);
            vm.Undo.Execute(null);
            Assert(vm.Page.Placements[front.Id].Layer is null && !vm.History.CanUndo && !vm.Dirty);
            vm.Redo.Execute(null);
            Assert(vm.Page.Placements[front.Id].Layer?.Rotation == 38 && vm.Dirty);
        });

        Test("Groupes · dégrouper via un seul membre conserve les positions et les autres groupes", () =>
        {
            var group = page with { Template = Cadra.Core.Geometry.Rewrite(
                Cadra.Core.Geometry.Rewrite(page.Template, front.Id, r => r with { Group = "ensemble" }),
                back.Id, r => r with { Group = "ensemble", Locked = true }) };
            var isolated = Region.Leaf() with { Group = "autre" };
            group = AddLayer(group, isolated, new(111, 111, 20, 20), new());
            var cells = Cadra.Core.Geometry.Cells(group);
            Assert(Cadra.Core.Geometry.GroupMembers(group, cells.Single(c => c.Id == front.Id)).ToHashSet().SetEquals([front.Id, back.Id]));
            var ungrouped = Cadra.Core.Geometry.Ungroup(group, new HashSet<Guid> { front.Id });
            var result = Cadra.Core.Geometry.Cells(ungrouped);
            Assert(result.Single(c => c.Id == isolated.Id).Region.Group == "autre");
            Assert(result.Where(c => c.Id != isolated.Id).All(c => c.Region.Group is null));
            Assert(result.Select(c => c.Bounds).SequenceEqual(cells.Select(c => c.Bounds)) && ungrouped.Placements == group.Placements);
        });

        Test("Aide · manuels français et anglais intégrés et recherche par sujet", () =>
        {
            var fr = ManualChapter.Read(false);
            var en = ManualChapter.Read(true);
            Assert(fr.Length >= 15 && en.Length == fr.Length && fr.All(c => c.Lines.Length > 0) && en.All(c => c.Lines.Length > 0));
            Assert(fr.Any(c => c.Matches("decoupe Fibonacci")) && fr.Any(c => c.Title == "Raccourcis"));
            Assert(en.Any(c => c.Matches("snap reference")) && en.Any(c => c.Matches("printing driver")));
        });

        Test("Aide · explications des commandes, des menus et des champs", () =>
        {
            var command = new System.Windows.Controls.Button { Content = "Dégrouper", Tag = "ungroup" };
            Assert(ContextHelp.Describe(command) is { Title: "Dégrouper" } hint && hint.Description.Contains("placements"));
            var root = new System.Windows.Controls.MenuItem { Header = "_Composition" };
            Assert(ContextHelp.Describe(root)?.Description.Contains("calques") == true);
            var value = new System.Windows.Controls.TextBox();
            System.Windows.Automation.AutomationProperties.SetName(value, "Rotation (°)");
            Assert(ContextHelp.Describe(value)?.Description.Contains("directement") == true);
        });

        Test("Inspecteur · coordonnées au pixel près et redimensionnement multiple", () =>
        {
            var cells = Cadra.Core.Geometry.Cells(page);
            var px = new PlanUnits(true, 300);
            Near(px.Display(px.Millimetres(521)), 521);
            Near(px.Display(px.Millimetres(-22)), -22);
            var resized = new ZoneBounds(X: px.Millimetres(300), Y: 30, Width: 45, KeepRatio: true).Resize(cells);
            Near(resized[back.Id].X, 25.4);
            Near(resized[front.Id].X - resized[back.Id].X, 17.5);
            Near(resized[back.Id].W, 45);
            Near(resized[front.Id].H, 35);
            var same = new ZoneBounds(Width: px.Millimetres(480), IndividualSize: true).Resize(cells);
            foreach (var cell in cells)
            {
                Near(same[cell.Id].W, 40.64);
                Near(same[cell.Id].X, cell.Bounds.X);
                Near(same[cell.Id].H, cell.Bounds.H);
            }
        });

        Test("Inspecteur · appliquer position, aspect et couleurs à tout le lot modifiable", () =>
        {
            var locked = Region.Leaf() with { Locked = true };
            var untouched = Region.Leaf();
            var input = AddLayer(AddLayer(Style(new(Blend: LayerBlend.Screen, Edge: LayerEdge.Spray)), locked,
                new(16, 93, 31, 40), new(lower.Id)), untouched, new(91, 110, 27, 43), new(lower.Id));
            var shape = Region.Leaf();
            input = AddLayer(input, shape, new(115, 20, 43, 58), new());
            var original = input;
            var changes = new ZoneEdits(new(X: 19, Y: 31), new(Rotation: 21.5, Opacity: .62),
                Background: "#A0B0C0", Stroke: "#123456", Border: .45, PhotoZoom: 1.5);
            var selected = new HashSet<Guid> { back.Id, front.Id, shape.Id, locked.Id };
            var next = changes.Apply(input, selected, photos);
            var targets = Cadra.Core.Geometry.Cells(next).ToDictionary(c => c.Id);
            foreach (var id in new[] { back.Id, front.Id, shape.Id })
            {
                Assert(next.Placements[id].Layer is { Rotation: 21.5, Opacity: .62 });
                Assert(targets[id].Style.Background == "#A0B0C0" && targets[id].Style.Stroke == "#123456");
                Near(targets[id].Style.Border, .45);
            }
            Near(targets[back.Id].Bounds.X, 19);
            Near(targets[front.Id].Bounds.X, 54);
            Near(targets[front.Id].Bounds.Y, 31);
            Assert(next.Placements[back.Id].Layer is { Backdrop: true, Blend: LayerBlend.Normal });
            Assert(next.Placements[front.Id].Layer is { Backdrop: false, Blend: LayerBlend.Screen, Edge: LayerEdge.Spray });
            Assert(next.Placements[shape.Id].PhotoId is null);
            Assert(next.Placements[locked.Id] == original.Placements[locked.Id] && next.Placements[untouched.Id] == original.Placements[untouched.Id]);
            Assert(original.Placements[front.Id].Layer is { Opacity: 1 });
            Throws<InvalidDataException>(() => (changes with { Bounds = new(X: 199) }).Apply(original, selected, photos));
        });

        Test("Inspecteur · préférences de raccord et d’unité relues après redémarrage", () =>
        {
            var settings = Path.Combine(output, "preferences-test.json");
            File.WriteAllText(settings, "{}");
            Assert(ProjectStore.ReadJson<Preferences>(settings).JoinDirection == EdgeJoinDirection.FirstToSecond);
            var custom = new Preferences(JoinDirection: EdgeJoinDirection.SecondToFirst, InspectorPixels: true, PrintDpi: 450);
            ProjectStore.WriteJson(settings, custom);
            Assert(ProjectStore.ReadJson<Preferences>(settings) == custom);
        });

        Test("Composition · accrochage de droites obliques, rotation exacte et écart signé", () =>
        {
            SheetPoint P(double x, double y) => new SheetPoint(x, y).Rotate(27);
            var target = new SheetEdge(P(0, 0), P(40, 0));
            var moving = new SheetEdge(P(24, -2), P(8, -2));
            var seam = EdgeContact.Between(moving, target, 3)!.Value;
            Near(seam.Correction.Length, 2);
            Near((seam.Mobile.A - target.A).Dot(target.Along.Left), 0);
            Assert(EdgeContact.Between(target, target, 3) is null && EdgeContact.Between(moving, target, 1) is null);
            Assert(EdgeContact.Between(moving.Translate(P(40, 0)), target, 3) is null);
            var tilted = new SheetEdge(P(12, 39), P(13, 7));
            var pivot = P(19, 23);
            var joined = EdgeJoin.Between(tilted, tilted.Center, target, target.Center, pivot, -1.25);
            var landed = pivot + (tilted.Center - pivot).Rotate(joined.Rotation) + joined.Translation;
            Near((landed - target.Center).Dot(target.Along.Left), 1.25);
            Near(tilted.Along.Rotate(joined.Rotation).Dot(target.Along), -1);
            Near((landed - target.Center).Dot(target.Along), 0);
        });

        Test("Composition · repères indépendants des centres et des bords sur X et Y", () =>
        {
            var x = AxisContact.Find(new(18.8, 5, 40, 12), [new(33, 40, 12, 32)], true, 2)!.Value;
            Near(x.Target, 39);
            Near(x.Shift, .2);
            var y = AxisContact.Find(new(15, 62, 20, 10), [new(75, 41, 20, 30)], false, 2)!.Value;
            Near(y.Target, 71);
            Near(y.Shift, -1);
            Near(y.Low, 15);
            Near(y.High, 95);
            Assert(AxisContact.Find(new(15, 62, 20, 10), [new(75, 41, 20, 30)], false, .5) is null);
        });

        Test("Composition · silhouette réelle d’un masque troué avec symétrie, décalage et rotation", () =>
        {
            var hollow = cut with { Cutout = new(PhotoCutout.Unit,
                [new(CutoutShape.Ellipse, new(.05, .1, .9, .8)),
                 new(CutoutShape.Ellipse, new(.35, .28, .3, .3), CutoutOperation.Subtract)]) };
            var c = new Cell(front, new(62, 79, 66, 68), true);
            var p = new Placement(hollow.Id, FitMode.Fit, OffsetX: 2, OffsetY: -3, Degrees: 14, Flip: true,
                Layer: new(Rotation: 29), Stack: 3);
            var model = AddLayer(Page.Create(Template.Blank), front, c.Bounds, p);
            var db = new Dictionary<Guid, Photo> { [hollow.Id] = hollow };
            using var image = PageRenderer.Raster(model, db, 127);
            using var outline = PageRenderer.VisiblePath(c, p, hollow, null);
            var inside = 0;
            var outside = 0;
            for (var y = 83.3f; y < 144; y += 3.3f)
                for (var x = 65.3f; x < 127; x += 3.3f)
                {
                    var px = image.GetPixel((int)(x * 5), (int)(y * 5));
                    var filled = outline.Contains(x, y);
                    if (filled && px.Green < 120) inside++;
                    if (!filled && px.Green > 245) outside++;
                    if ((filled && px.Green > 245 || !filled && px.Green < 90) &&
                        outline.Contains(x + .4f, y) == filled && outline.Contains(x - .4f, y) == filled &&
                        outline.Contains(x, y + .4f) == filled && outline.Contains(x, y - .4f) == filled)
                        throw new Exception($"Contour {filled}, pixel {px} à ({x:0.00}, {y:0.00}), boîte {outline.TightBounds}.");
                }
            Assert(inside > 50 && outside > 50);
        });

        Test("Composition · opacité, fusion Produit et ordre des calques indépendants", () =>
        {
            using var faded = PageRenderer.Raster(Style(new(Opacity: .5)), photos, 127);
            var mixed = Pixel(faded, 70, 50);
            Assert(Math.Abs(mixed.Red - (blue.Red + orange.Red) / 2d) < 3);
            Assert(Math.Abs(mixed.Blue - (blue.Blue + orange.Blue) / 2d) < 3);
            using var product = PageRenderer.Raster(Style(new(Blend: LayerBlend.Multiply)), photos, 127);
            var multiplied = Pixel(product, 70, 50);
            Assert(Math.Abs(multiplied.Blue - blue.Blue * orange.Blue / 255d) < 4 &&
                Math.Abs(multiplied.Green - blue.Green * orange.Green / 255d) < 4);
            var swapped = page with { Placements = page.Placements.SetItem(front.Id, page.Placements[front.Id] with { Stack = -1 }) };
            using var behind = PageRenderer.Raster(swapped, photos, 127);
            Assert(Pixel(behind, 70, 50) == blue);
            var moved = Cadra.Core.Geometry.SetBounds(swapped, new Dictionary<Guid, Box> { [front.Id] = new(49, 20, 55, 70) });
            Assert(PageRenderer.LayerOrder(moved).Select(c => c.Id).SequenceEqual([front.Id, back.Id]));
        });

        Test("Composition · fondu progressif, spray reproductible et intégrité du calque inférieur", () =>
        {
            var feather = Style(new(Edge: LayerEdge.Feather, EdgeWidth: 7));
            using var soft = PageRenderer.Raster(feather, photos, 127);
            var a = Pixel(soft, 50.45, 50);
            var b = Pixel(soft, 53.2, 50);
            var c = Pixel(soft, 63, 50);
            Assert(a.Red < 65 && b.Red > a.Red + 25 && b.Red < 215 && c == orange);
            Assert(a.Alpha == 255 && Pixel(soft, 48, 50) == blue);
            var speckled = Style(new(Edge: LayerEdge.Spray, EdgeWidth: 7));
            using var spray = PageRenderer.Raster(speckled, photos, 127);
            using var repeat = PageRenderer.Raster(speckled, photos, 127);
            var samples = Enumerable.Range(150, 150).SelectMany(y => Enumerable.Range(251, 26).Select(x => (x, y))).ToArray();
            Assert(samples.All(p => spray.GetPixel(p.x, p.y) == repeat.GetPixel(p.x, p.y)));
            Assert(samples.Count(p => spray.GetPixel(p.x, p.y).Red < 180) > 30 &&
                samples.Count(p => spray.GetPixel(p.x, p.y) == orange) > 30);
            Assert(Pixel(spray, 48, 50) == blue && Pixel(spray, 63, 50) == orange);
        });

        Test("Composition · sauvegarde v5, lecture v4 et export PDF/PNG des fondus", () =>
        {
            var style = new LayerStyle(Opacity: .91, Blend: LayerBlend.Screen, Edge: LayerEdge.Feather, EdgeWidth: 5.75);
            var composite = project with { Pages = [Style(style)] };
            var store = new ProjectStore(Path.Combine(output, "cache"));
            var name = Path.Combine(output, "Rendu-fondu.cadra");
            store.Save(composite, name, true);
            var result = store.Load(name);
            Assert(result.Pages[0].Placements[front.Id].Layer == style && result.Pages[0].Placements[front.Id].Stack == 2);
            Throws<InvalidDataException>(() => ProjectStore.CheckPage(Style(style with { EdgeWidth = double.NaN })));
            var prior = Path.Combine(output, "Compatibilite-v4.cadra");
            var document = Path.Combine(output, "manifest-v4.json");
            var placements = page.Placements.ToImmutableDictionary(p => p.Key, p => p.Value with { Layer = null, Stack = 0 });
            ProjectStore.WriteJson(document, new Archive(4, project with { Pages = [page with { Placements = placements }] }, []));
            var legacy = JsonNode.Parse(File.ReadAllText(document))!;
            foreach (var item in legacy["project"]!["pages"]![0]!["placements"]!.AsObject())
            {
                item.Value!.AsObject().Remove("layer");
                item.Value.AsObject().Remove("stack");
            }
            File.WriteAllText(document, legacy.ToJsonString());
            ProjectStore.Atomic(prior, stream =>
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                zip.CreateEntryFromFile(document, "project.json");
            });
            Assert(store.Load(prior).Pages[0].Placements[front.Id].Layer is null);
            var png = Path.Combine(output, "Rendu-fondu.png");
            var pdf = Path.Combine(output, "Rendu-fondu.pdf");
            PageExport.Save(result, [0], new(SheetFormat.Png, 127), png);
            PageExport.Save(result, [0], new(SheetFormat.Pdf, 127), pdf);
            using var raster = SKBitmap.Decode(png);
            Assert(raster.Width == 1050 && raster.Height == 1485 && Pixel(raster, 52, 48) != Pixel(raster, 63, 48));
            Assert(new FileInfo(pdf).Length > 1000);
        });

        Test("Composition · diagnostic d’un contour tourné en dehors du papier", () =>
        {
            var sheet = AddLayer(Page.Create(Template.Blank), front, new(7, 45, 22, 74),
                new(cut.Id, Layer: new(Rotation: 45)));
            var doc = project with { Pages = [sheet] };
            var media = PrintMedia.Reference(sheet.Paper, hp: true);
            var exact = PrintPlan.Create(doc, sheet, media, PrintSize.Exact, false, null, 300, true);
            Assert(exact.Outside == 1);
        });

        Test("Composition · exemple autonome pour la planche interactive", () =>
        {
            var a = CreateLayerSource("Cornaline", new SKColor(238, 71, 86), new SKColor(244, 186, 71));
            var b = CreateLayerSource("Atlantique", new SKColor(57, 179, 171), new SKColor(27, 54, 108));
            var c = CreateLayerSource("Lavande", new SKColor(90, 78, 180), new SKColor(244, 143, 205));
            var triangleA = a with { Name = "Triangle corail", Cutout = new(PhotoCutout.Unit,
                [new(CutoutShape.FreePath, PhotoCutout.Unit, Vertices: [new(0, 0), new(1, 0), new(0, 1)])]) };
            var triangleB = b with { Name = "Triangle lagon", Cutout = new(PhotoCutout.Unit,
                [new(CutoutShape.FreePath, PhotoCutout.Unit, Vertices: [new(1, 1), new(0, 1), new(1, 0)])]) };
            var circle = c with { Name = "Disque poudré", Cutout = new(PhotoCutout.Unit, [new(CutoutShape.Ellipse, PhotoCutout.Unit)]) };
            var hexagon = a with { Id = Guid.NewGuid(), Name = "Hexagone", Cutout = new(PhotoCutout.Unit, [new(CutoutShape.Hexagon, PhotoCutout.Unit)]) };
            var ring = b with { Id = Guid.NewGuid(), Name = "Anneau", Cutout = new(PhotoCutout.Unit,
                [new(CutoutShape.Ellipse, PhotoCutout.Unit), new(CutoutShape.Ellipse, new(.27, .27, .46, .46), CutoutOperation.Subtract)]) };
            var sheet = Page.Create(Template.Blank) with { AllowOverlap = true, Background = "#F5F0E8" };
            sheet = AddLayer(sheet, Region.Leaf(), new(25, 33, 62, 62), new(triangleA.Id, FitMode.Fit, Stack: 1));
            sheet = AddLayer(sheet, Region.Leaf(), new(104, 35, 62, 62), new(triangleB.Id, FitMode.Fit, Layer: new(Rotation: 13), Stack: 2));
            sheet = AddLayer(sheet, Region.Leaf(), new(34, 116, 104, 104), new(hexagon.Id, FitMode.Fit, Stack: 3));
            sheet = AddLayer(sheet, Region.Leaf(), new(80, 149, 87, 87), new(circle.Id, FitMode.Fit,
                Layer: new(Opacity: .91, Edge: LayerEdge.Spray, EdgeWidth: 9), Stack: 4));
            sheet = AddLayer(sheet, Region.Leaf(), new(96, 113, 87, 87), new(ring.Id, FitMode.Fit,
                Layer: new(Opacity: .85, Edge: LayerEdge.Feather, EdgeWidth: 4.5), Stack: 5));
            var demo = Project.New() with { Photos = [triangleA, triangleB, hexagon, circle, ring], Pages = [sheet] };
            new ProjectStore(Path.Combine(output, "cache")).Save(demo, Path.Combine(output, "CADRA-composition.cadra"), true);
            PageExport.Save(demo, [0], new(SheetFormat.Png, 144), Path.Combine(output, "Planche-composition-A4.png"));
        });

        Photo CreateLayerSource(string name, SKColor color, SKColor? accent = null)
        {
            using var bitmap = new SKBitmap(360, 360);
            bitmap.Erase(color);
            if (accent is { } other)
            {
                using var canvas = new SKCanvas(bitmap);
                using var shade = SKShader.CreateLinearGradient(new(0, 0), new(360, 330), [color, other], null, SKShaderTileMode.Clamp);
                using var paint = new SKPaint { IsAntialias = true, Shader = shade };
                canvas.DrawRect(0, 0, 360, 360, paint);
                paint.Shader = null;
                for (var i = 0; i < 29; i++)
                {
                    paint.Color = (i % 4 == 0 ? SKColors.White : other).WithAlpha((byte)(20 + i % 6 * 5));
                    var y = i * 17 - 55;
                    paint.StrokeWidth = 2 + i % 4;
                    canvas.DrawLine(0, y, 360, y + 86, paint);
                }
            }
            var path = Path.Combine(output, name + ".png");
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            ProjectStore.Atomic(path, png.SaveTo);
            return Imaging.Inspect(path);
        }

        SKColor Pixel(SKBitmap image, double x, double y) => image.GetPixel((int)(x * 5), (int)(y * 5));
    }

    private static Page AddLayer(Page page, Region region, Box box, Placement placement) => page with
    {
        Template = page.Template with { Floating = page.Template.Floating.Add(new(region, box.RelativeTo(page.Content), box.W, box.H)) },
        Placements = page.Placements.Add(region.Id, placement)
    };
}
