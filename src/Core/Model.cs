using System.Collections.Immutable;

namespace Cadra.Core;

public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public double Aspect => W / H;
    public bool Valid => double.IsFinite(X) && double.IsFinite(Y) &&
        double.IsFinite(W) && double.IsFinite(H) && W > 0 && H > 0;
    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;
    public bool Contains(Box b) => b.Valid && b.X >= X - 1e-7 && b.Y >= Y - 1e-7 &&
        b.Right <= Right + 1e-7 && b.Bottom <= Bottom + 1e-7;
    // A vector contour can round to a Skia float in millimetres before it snaps.
    public bool Overlaps(Box b) => Math.Min(Right, b.Right) - Math.Max(X, b.X) > .00015 &&
        Math.Min(Bottom, b.Bottom) - Math.Max(Y, b.Y) > .00015;
    public Box Inset(Insets m) => new(X + m.Left, Y + m.Top, W - m.Left - m.Right, H - m.Top - m.Bottom);
    public Box Fit(double ratio) => ratio >= Aspect
        ? new(X, CenterY - W / ratio / 2, W, W / ratio)
        : new(CenterX - H * ratio / 2, Y, H * ratio, H);
    public Box RelativeTo(Box area) => new((X - area.X) / area.W, (Y - area.Y) / area.H, W / area.W, H / area.H);
    public Box In(Box area) => new(area.X + X * area.W, area.Y + Y * area.H, W * area.W, H * area.H);
}

public readonly record struct Insets(double Left, double Top, double Right, double Bottom)
{
    public static Insets All(double mm) => new(mm, mm, mm, mm);
    public bool Valid => new[] { Left, Top, Right, Bottom }.All(x => double.IsFinite(x) && x >= 0);
}

public sealed record Paper(string Name, double Width, double Height)
{
    public Box Bounds => new(0, 0, Width, Height);
    public static ImmutableArray<Paper> Presets { get; } =
        [new("A3", 297, 420), new("A4", 210, 297), new("A5", 148, 210), new("A6", 105, 148),
         new("10 × 15 cm", 100, 150), new("13 × 18 cm", 130, 180), new("Carré", 150, 150)];
}

public enum Cuts { None, Corners, Cutter, Scissors }
public enum Flow { Auto, Manual, Hybrid }
public enum Axis { Rows, Columns }
public enum GridMode { AutoGrid, ExactSize, SmartDistribute, UniformWidth, UniformHeight, UniformLongEdge, UniformShortEdge, FreeLayout }
public enum Distribution { Start, Center, Spread }
public enum Shape { Rectangle, Square, Rounded, Circle, Oval, Free, Mat, Polaroid, MiniPolaroid, Slide, Id, Panorama, Booth, Svg }
public enum FitMode { Fit, Fill, Crop, OriginalSize }
public enum Anchor { Center, TopLeft, Top, TopRight, Left, Right, BottomLeft, Bottom, BottomRight }

public sealed record Photo(Guid Id, string Name, string Path, int Width, int Height, double DpiX, double DpiY,
    int Orientation = 1, string? Captured = null, string? Camera = null, string? Lens = null,
    string? Profile = null, int Turns = 0, bool Favorite = false, int Repeat = 1, bool Embedded = false,
    DevelopState? Development = null, PhotoCutout? Cutout = null)
{
    public double CutoutWidth => Width * (Cutout?.Crop.W ?? 1);
    public double CutoutHeight => Height * (Cutout?.Crop.H ?? 1);
    public double DisplayWidth => Turns % 2 == 0 ? CutoutWidth : CutoutHeight;
    public double DisplayHeight => Turns % 2 == 0 ? CutoutHeight : CutoutWidth;
    public double Aspect => DisplayWidth / DisplayHeight;
    public Photo Turn(int quarterTurns) => this with { Turns = (Turns + quarterTurns % 4 + 4) % 4 };
    public Photo NewVersion(string name) => this with { Id = Guid.NewGuid(), Name = name, Repeat = 1, Favorite = false };
}

public sealed record Frame(Shape Shape = Shape.Rectangle, string Background = "#FFFFFF", string Stroke = "#292929",
    double Border = 0, double Padding = 0, double Radius = 3, double Ratio = 0,
    string Caption = "", double WindowW = 0, double WindowH = 0, string? SvgPath = null, Box? SvgViewBox = null)
{
    public static Frame Preset(Shape shape) => shape switch
    {
        Shape.Mat => new(shape, Padding: 5),
        Shape.Polaroid => new(shape, Border: .2, Padding: 3, Ratio: 88d / 107),
        Shape.MiniPolaroid => new(shape, Border: .2, Padding: 2, Ratio: 54d / 86),
        Shape.Slide => new(shape, Background: "#242424", Ratio: 1, WindowW: 36, WindowH: 24),
        Shape.Id => new(shape, Ratio: 35d / 45),
        Shape.Booth => new(shape, Padding: 1.5, Ratio: 4d / 3),
        _ => new(shape)
    };

    public Box Outer(Box slot)
    {
        double ratio = Ratio > 0 ? Ratio : Shape switch
        {
            Shape.Square or Shape.Circle => 1,
            Shape.Panorama => 3,
            _ => 0
        };
        return ratio > 0 ? slot.Fit(ratio) : slot;
    }

    public Box Inner(Box outer)
    {
        double caption = Caption.Length == 0 ? 0 : 4;
        double bottom = Shape is Shape.Polaroid or Shape.MiniPolaroid ? Math.Max(caption, outer.H * .19) : caption;
        var box = outer.Inset(new(Padding, Padding, Padding, Padding + bottom));
        return WindowW > 0 && WindowH > 0
            ? new(outer.CenterX - WindowW / 2, outer.CenterY - WindowH / 2, WindowW, WindowH)
            : box;
    }
}

public sealed record Placement(Guid? PhotoId = null, FitMode Fit = FitMode.Fill, bool AutoRotate = false,
    double Zoom = 1, double OffsetX = 0, double OffsetY = 0, double Degrees = 0, bool Flip = false,
    Anchor Anchor = Anchor.Center, bool Locked = false, bool Manual = false, Box? Crop = null, DevelopState? Development = null,
    LayerStyle? Layer = null, int Stack = 0)
{
    public Placement Turn(int quarterTurns) => this with
    {
        Degrees = Math.IEEERemainder(Degrees + 90d * quarterTurns, 360), AutoRotate = false, Manual = true
    };
}

public sealed record Region(Guid Id, double Weight = 1, double? Exact = null, Axis Axis = Axis.Columns,
    ImmutableArray<Region> Children = default, Frame? Style = null, Insets Inset = default,
    bool Locked = false, string? Group = null, bool Spacer = false)
{
    public bool IsLeaf => Children.IsDefaultOrEmpty;
    public static Region Leaf(Frame? frame = null) => new(Guid.NewGuid(), Children: [], Style: frame ?? new());
}

public sealed record Floating(Region Region, Box Relative, double? Width = null, double? Height = null);
public sealed record Template(string Name, Region? Root, ImmutableArray<Floating> Floating,
    string Category = "Personnel", bool Favorite = false, GridSpec? Recipe = null, Frame? GridFrame = null)
{
    public static Template Blank => new("Page vierge", null, []);
}

public sealed record Page(Guid Id, Paper Paper, Insets Margins, Insets PrintableMargins, double GutterX,
    double GutterY, Template Template, ImmutableDictionary<Guid, Placement> Placements,
    string Background = "#FFFFFF", double Safety = 3, double Bleed = 0, Cuts Cuts = Cuts.None,
    bool Generated = false, bool Edited = false, bool AllowOverlap = false)
{
    public Box Content => Paper.Bounds.Inset(Margins);
    public Box Printable => Paper.Bounds.Inset(PrintableMargins);
    public static Page Create(Template? template = null) =>
        new(Guid.NewGuid(), Paper.Presets[1], Insets.All(10), Insets.All(3), 3, 3,
            template ?? new("Cadre", Region.Leaf(), []), ImmutableDictionary<Guid, Placement>.Empty);
}

public sealed record Project(Guid Id, ImmutableArray<Photo> Photos, ImmutableArray<Page> Pages, Flow Flow = Flow.Auto,
    DevelopState? Development = null, ImmutableDictionary<string, DevelopState>? GroupDevelopment = null,
    ImmutableDictionary<string, LutSource>? Luts = null)
{
    public static Project New() => new(Guid.NewGuid(), [], [Page.Create()]);
}

public sealed record Cell(Region Region, Box Bounds, bool Floating)
{
    public Guid Id => Region.Id;
    public Frame Style => Region.Style ?? new();
    public Box Outer => Style.Outer(Bounds);
    public Box Inner => Style.Inner(Outer);
}

public sealed record GridSpec(GridMode Mode, int Rows, int Columns, int Count, double Width, double Height,
    double Ratio, Distribution Distribution, bool Rotate = false, bool Optimize = false);

public sealed record GridResult(Template Template, int Capacity);
