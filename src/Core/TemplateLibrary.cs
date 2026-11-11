using System.Collections.Immutable;

namespace Cadra.Core;

public sealed record TemplateCard(string Name, string Category, Page Page, bool Favorite = false, Guid? Key = null);

public static class TemplateLibrary
{
    public static ImmutableArray<TemplateCard> BuiltIn { get; } = Create();

    private static ImmutableArray<TemplateCard> Create()
    {
        var list = ImmutableArray.CreateBuilder<TemplateCard>();
        void Add(string name, string category, Page page) =>
            list.Add(new(name, category, page with { Template = page.Template with { Name = name, Category = category } }));

        Page GridPage(int rows, int cols, Frame? style = null, Paper? paper = null)
        {
            var page = Page.Create() with { Paper = paper ?? Paper.Presets[1] };
            return page with { Template = Grid.Build(page,
                new(GridMode.AutoGrid, rows, cols, 0, 0, 0, 0, Distribution.Center), style: style).Template };
        }

        foreach (var (rows, columns) in new[] { (1,1), (2,1), (2,2), (3,2), (4,2), (3,3), (4,3), (4,4),
            (5,4), (6,4), (6,5), (8,5) })
            Add($"{rows * columns} photos · {rows} × {columns}", "Classiques", GridPage(rows, columns));
        foreach (var paper in Paper.Presets.Append(new Paper("Format libre", 200, 240)))
            Add(paper.Name, "Papier", GridPage(1, 1, paper: paper));
        foreach (var (r, c) in new[] { (2,1), (2,2), (3,2), (4,2), (4,3), (4,4) })
        {
            Add($"{r*c} Polaroids", "Polaroids", GridPage(r, c, Frame.Preset(Shape.Polaroid)));
            Add($"{r*c} mini Polaroids", "Polaroids", GridPage(r, c, Frame.Preset(Shape.MiniPolaroid)));
        }
        var page = Page.Create();
        Page Exact(double w, double h, Shape shape) => page with
        {
            Template = Grid.Build(page, new(GridMode.ExactSize, 0, 0, 0, w, h, 0, Distribution.Center),
                style: Frame.Preset(shape)).Template
        };
        Add("Diapositives 50 × 50 mm", "Diapositives", Exact(50, 50, Shape.Slide));
        Add("Identité 35 × 45 mm", "Identité", Exact(35, 45, Shape.Id));
        Add("Photomaton", "Créatifs", GridPage(4, 3, Frame.Preset(Shape.Booth)));
        Add("Triptyque", "Créatifs", GridPage(1, 3, paper: new("A4 paysage", 297, 210)));
        Add("Planche-contact", "Créatifs", GridPage(7, 5));
        Add("Passe-partout", "Créatifs", GridPage(1, 1, Frame.Preset(Shape.Mat)));
        foreach (var (name, first, rows, cols, axis) in new[]
        {
            ("Mosaïque", .44, 2, 2, Axis.Rows), ("Grande photo + petites", .63, 1, 3, Axis.Rows),
            ("Asymétrique", .67, 3, 1, Axis.Columns), ("Galerie", .58, 2, 2, Axis.Columns),
            ("Grille éditoriale", .34, 2, 3, Axis.Rows)
        })
        {
            var root = new Region(Guid.NewGuid(), Axis: axis, Children:
                [Region.Leaf() with { Weight = first }, Geometry.Split(Region.Leaf(), rows, cols) with { Weight = 1 - first }]);
            Add(name, "Créatifs", page with { Template = new(name, root, []) });
        }
        return list.ToImmutable();
    }
}
