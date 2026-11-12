using System.Collections.Immutable;
using System.Globalization;
using System.IO;

namespace Cadra.Core;

public enum Parameter
{
    Exposure, Brightness, Contrast, LocalContrast, Highlights, Shadows, Whites, Blacks, Gamma,
    BlackPoint, WhitePoint, Recovery, Compression, ToneMap,
    Temperature, Tint, Saturation, Vibrance, HighlightSaturation, MidSaturation,
    Hue, HslSaturation, HslLightness, ShadowWarmth, ShadowTint, MidWarmth, MidTint, LightWarmth, LightTint,
    RedHue, RedSat, RedLum, OrangeHue, OrangeSat, OrangeLum, YellowHue, YellowSat, YellowLum,
    GreenHue, GreenSat, GreenLum, CyanHue, CyanSat, CyanLum, BlueHue, BlueSat, BlueLum,
    VioletHue, VioletSat, VioletLum, MagentaHue, MagentaSat, MagentaLum,
    RR, RG, RB, GR, GG, GB, BR, BG, BB, Mono, MonoR, MonoG, MonoB,
    Sharpness, SharpRadius, SharpThreshold, SharpMask, Clarity, Texture, LumaDenoise, ChromaDenoise, Dehalo, Grain, GrainSize,
    Rotation, Horizontal, Vertical, Distortion, Chromatic, Defringe, CropLeft, CropTop, CropRight, CropBottom, Scale,
    Dehaze, SoftFocus, Glow, Halation, Diffusion, RollOff, Bloom, Vignette, Warmth, Cinema, PrintSharpness, EffectsAmount,
    FilmAmount, FilmContrast, FilmChroma, FilmWarmth, FilmTint, FilmGrain, FilmSize, FilmDensity,
    FilmHalation, FilmShoulder, FilmMicrocontrast, FilmVignette, FilmSharpness, FilmBlack, FilmMono,
    PostExposure, PostContrast, PostSaturation,
    MaskX, MaskY, MaskSize, MaskFeather, MaskLow, MaskHigh
}

public enum DevelopmentSection { Light, Color, Hsl, Mixer, Detail, Geometry, Effects, Film, Lut, Mask }
public enum CurveChannel { Luminance, Red, Green, Blue }
public enum DevelopScope { Occurrence, Source, Group, Document }
public enum MaskKind { None, Radial, Linear, Luminance }
public enum LutOrder { AfterCorrection, BeforeCorrection }
public enum AutoMode { Natural, Balanced, Vivid, Soft, Print }
public enum LutFormat { Cube, ThreeDl, HaldPng, HaldTiff }

public sealed record ParameterSpec(Parameter Id, DevelopmentSection Section, string Label, double Min, double Max, double Neutral,
    double Step = 1);

public static class Parameters
{
    public static IReadOnlyList<ParameterSpec> All { get; } = Build();
    public static IReadOnlyDictionary<Parameter, ParameterSpec> ById { get; } = All.ToDictionary(x => x.Id);
    public static int Count { get; } = Enum.GetValues<Parameter>().Length;

    private static List<ParameterSpec> Build()
    {
        var list = new List<ParameterSpec>();
        void Add(DevelopmentSection section, Parameter id, string label, double min = -100, double max = 100,
            double neutral = 0, double step = 1) => list.Add(new(id, section, label, min, max, neutral, step));
        void Signed(DevelopmentSection section, params (Parameter Id, string Name)[] rows)
        {
            foreach (var (id, name) in rows) Add(section, id, name);
        }
        void Positive(DevelopmentSection section, params (Parameter Id, string Name)[] rows)
        {
            foreach (var (id, name) in rows) Add(section, id, name, 0);
        }
        var s = DevelopmentSection.Light;
        Add(s, Parameter.Exposure, "Exposition (EV)", -5, 5, 0, .01);
        Signed(s, (Parameter.Brightness,"Luminosité"), (Parameter.Contrast,"Contraste"), (Parameter.LocalContrast,"Contraste local"),
            (Parameter.Highlights,"Hautes lumières"), (Parameter.Shadows,"Ombres"), (Parameter.Whites,"Blancs"), (Parameter.Blacks,"Noirs"));
        Add(s, Parameter.Gamma, "Gamma", .25, 3, 1, .01);
        Add(s, Parameter.BlackPoint, "Point noir (%)", 0, 35, 0, .1);
        Add(s, Parameter.WhitePoint, "Point blanc (%)", 55, 100, 100, .1);
        Positive(s, (Parameter.Recovery,"Protection des hautes lumières"), (Parameter.Compression,"Compression tonale"),
            (Parameter.ToneMap,"Tone mapping"));
        s = DevelopmentSection.Color;
        Signed(s, (Parameter.Temperature,"Température"), (Parameter.Tint,"Teinte vert / magenta"), (Parameter.Saturation,"Saturation"),
            (Parameter.Vibrance,"Vibrance"), (Parameter.HighlightSaturation,"Saturation des hautes lumières"),
            (Parameter.MidSaturation,"Saturation des tons moyens"), (Parameter.ShadowWarmth,"Balance des ombres · chaud/froid"),
            (Parameter.ShadowTint,"Balance des ombres · vert/magenta"), (Parameter.MidWarmth,"Balance des moyens · chaud/froid"),
            (Parameter.MidTint,"Balance des moyens · vert/magenta"), (Parameter.LightWarmth,"Balance des clairs · chaud/froid"),
            (Parameter.LightTint,"Balance des clairs · vert/magenta"));
        s = DevelopmentSection.Hsl;
        Add(s, Parameter.Hue, "Teinte globale (°)", -180, 180);
        Signed(s, (Parameter.HslSaturation,"Saturation globale"), (Parameter.HslLightness,"Luminance globale"));
        foreach (var (band, label) in new[] { ("Red","Rouge"), ("Orange","Orange"), ("Yellow","Jaune"), ("Green","Vert"),
            ("Cyan","Cyan"), ("Blue","Bleu"), ("Violet","Violet"), ("Magenta","Magenta") })
        {
            Add(s, Enum.Parse<Parameter>(band + "Hue"), label + " · teinte (°)", -45, 45);
            Add(s, Enum.Parse<Parameter>(band + "Sat"), label + " · saturation");
            Add(s, Enum.Parse<Parameter>(band + "Lum"), label + " · luminance");
        }
        s = DevelopmentSection.Mixer;
        foreach (var p in new[] { Parameter.RR,Parameter.RG,Parameter.RB,Parameter.GR,Parameter.GG,Parameter.GB,Parameter.BR,Parameter.BG,Parameter.BB })
            Add(s, p, $"{p.ToString()[0]} ← {p.ToString()[1]} (%)", -100, 200, p is Parameter.RR or Parameter.GG or Parameter.BB ? 100 : 0);
        Add(s, Parameter.Mono, "Noir et blanc", 0, 100);
        Add(s, Parameter.MonoR, "Mélange N&B · rouge", 0, 100, 21.26, .1);
        Add(s, Parameter.MonoG, "Mélange N&B · vert", 0, 100, 71.52, .1);
        Add(s, Parameter.MonoB, "Mélange N&B · bleu", 0, 100, 7.22, .1);
        s = DevelopmentSection.Detail;
        Positive(s, (Parameter.Sharpness,"Netteté · intensité"), (Parameter.SharpThreshold,"Netteté · seuil"),
            (Parameter.SharpMask,"Netteté · masquage"), (Parameter.LumaDenoise,"Bruit de luminance"),
            (Parameter.ChromaDenoise,"Bruit chromatique"), (Parameter.Dehalo,"Réduction des halos"), (Parameter.Grain,"Grain"));
        Add(s, Parameter.SharpRadius, "Netteté · rayon de référence (px)", .5, 5, 1.2, .1);
        Add(s, Parameter.GrainSize, "Taille du grain", .5, 6, 1.2, .1);
        Signed(s, (Parameter.Clarity,"Clarté"), (Parameter.Texture,"Texture"));
        s = DevelopmentSection.Geometry;
        Add(s, Parameter.Rotation, "Rotation / horizon (°)", -180, 180, 0, .1);
        Signed(s, (Parameter.Horizontal,"Perspective horizontale"), (Parameter.Vertical,"Perspective verticale"),
            (Parameter.Distortion,"Distorsion radiale"), (Parameter.Chromatic,"Aberration chromatique"));
        Add(s, Parameter.Defringe, "Franges pourpres", 0);
        foreach (var (id, label) in new[] { (Parameter.CropLeft,"gauche"), (Parameter.CropTop,"haut"),
            (Parameter.CropRight,"droite"), (Parameter.CropBottom,"bas") })
            Add(s, id, "Recadrage " + label + " (%)", 0, 45, 0, .1);
        Add(s, Parameter.Scale, "Agrandissement optique (%)", 100, 300, 100);
        s = DevelopmentSection.Effects;
        Add(s, Parameter.EffectsAmount, "Intensité des effets", 0, 100, 100);
        Positive(s, (Parameter.Dehaze,"Correction du voile"), (Parameter.SoftFocus,"Soft focus"), (Parameter.Glow,"Glow"),
            (Parameter.Halation,"Halation"), (Parameter.Diffusion,"Diffusion"), (Parameter.RollOff,"Douceur des hautes lumières"),
            (Parameter.Bloom,"Bloom"), (Parameter.Cinema,"Contraste cinéma"), (Parameter.PrintSharpness,"Netteté d’impression"));
        Signed(s, (Parameter.Vignette,"Vignettage"), (Parameter.Warmth,"Tonalité chaud/froid"));
        s = DevelopmentSection.Film;
        Add(s, Parameter.FilmAmount, "Intensité argentique", 0, 100, 100);
        Signed(s, (Parameter.FilmContrast,"Contraste"), (Parameter.FilmChroma,"Chroma"), (Parameter.FilmWarmth,"Chaleur"),
            (Parameter.FilmTint,"Teinte"), (Parameter.FilmMicrocontrast,"Microcontraste"), (Parameter.FilmBlack,"Réponse des noirs"));
        Positive(s, (Parameter.FilmGrain,"Grain"), (Parameter.FilmDensity,"Densité du grain"), (Parameter.FilmHalation,"Halation"),
            (Parameter.FilmShoulder,"Douceur des hautes lumières"), (Parameter.FilmVignette,"Vignettage"),
            (Parameter.FilmSharpness,"Netteté"), (Parameter.FilmMono,"Monochrome"));
        Add(s, Parameter.FilmSize, "Taille du grain", .5, 6, 1.4, .1);
        s = DevelopmentSection.Lut;
        Add(s, Parameter.PostExposure, "Après LUT · exposition (EV)", -3, 3, 0, .01);
        Signed(s, (Parameter.PostContrast,"Après LUT · contraste"), (Parameter.PostSaturation,"Après LUT · saturation"));
        s = DevelopmentSection.Mask;
        Add(s, Parameter.MaskX, "Centre X (%)", 0, 100, 50);
        Add(s, Parameter.MaskY, "Centre Y (%)", 0, 100, 50);
        Add(s, Parameter.MaskSize, "Taille (%)", 2, 100, 48);
        Add(s, Parameter.MaskFeather, "Contour progressif (%)", 0, 100, 55);
        Add(s, Parameter.MaskLow, "Luminance basse (%)", 0, 95, 0);
        Add(s, Parameter.MaskHigh, "Luminance haute (%)", 5, 100, 100);
        return list;
    }
}

public readonly record struct CurvePoint(double X, double Y);
public sealed record LutApplication(string? Id, double Strength = 1, bool Enabled = true, LutOrder Order = LutOrder.AfterCorrection);
public sealed record LutSource(string Id, string Name, string Path, LutFormat Format);
public sealed record DevelopSettings(
    ImmutableDictionary<Parameter, double>? Values = null, ImmutableHashSet<Parameter>? Disabled = null,
    ImmutableDictionary<CurveChannel, ImmutableArray<CurvePoint>>? Curves = null, LutApplication? Lut = null,
    ImmutableHashSet<Parameter>? AutoKeys = null, double AutoAmount = 1, string? AutoLabel = null,
    string? Film = null, MaskKind? Mask = null, bool Bypass = false,
    CreativeLook? Creative = null, ImmutableArray<ArtMark>? Artwork = null)
{
    public static DevelopSettings Empty { get; } = new();

    public DevelopSettings Set(Parameter id, double value)
    {
        var p = Parameters.ById[id];
        if (!double.IsFinite(value)) throw new InvalidDataException("Le réglage doit être fini.");
        return this with
        {
            Values = (Values ?? ImmutableDictionary<Parameter, double>.Empty).SetItem(id, Math.Clamp(value, p.Min, p.Max)),
            AutoKeys = AutoKeys?.Remove(id)
        };
    }

    public DevelopSettings Enable(Parameter id, bool enabled)
    {
        var set = Disabled ?? ImmutableHashSet<Parameter>.Empty;
        return this with { Disabled = enabled ? set.Remove(id) : set.Add(id) };
    }

    public DevelopSettings Auto(ImmutableDictionary<Parameter, double> proposal, AutoMode mode)
    {
        var values = (Values ?? ImmutableDictionary<Parameter, double>.Empty).RemoveRange(AutoKeys ?? []);
        return this with { Values = values.SetItems(proposal), AutoKeys = proposal.Keys.ToImmutableHashSet(),
            Disabled = Disabled?.Except(proposal.Keys), AutoLabel = mode.ToString(), AutoAmount = 1, Bypass = false };
    }

    public DevelopSettings Reset(DevelopmentSection section)
    {
        var ids = Parameters.All.Where(p => p.Section == section).Select(p => p.Id).ToArray();
        return this with
        {
            Values = Values?.RemoveRange(ids), Disabled = Disabled?.Except(ids), AutoKeys = AutoKeys?.Except(ids),
            Curves = section == DevelopmentSection.Light ? null : Curves,
            Film = section == DevelopmentSection.Film ? null : Film,
            Lut = section == DevelopmentSection.Lut ? null : Lut,
            Mask = section == DevelopmentSection.Mask ? null : Mask,
            Creative = section == DevelopmentSection.Effects ? null : Creative,
            Artwork = section == DevelopmentSection.Effects ? null : Artwork
        };
    }

    public void Check()
    {
        Creative?.Check();
        if (Artwork is { } artwork) ArtMark.Check(artwork);
        if (!double.IsFinite(AutoAmount) || AutoAmount is < 0 or > 1 ||
            (AutoKeys?.Any(p => Values?.ContainsKey(p) != true) ?? false))
            throw new InvalidDataException("Intensité AUTO invalide.");
        if (Lut is { } lut && (!double.IsFinite(lut.Strength) || lut.Strength is < 0 or > 1 ||
            lut.Id is { } lutId && !Development.IsHash(lutId)))
            throw new InvalidDataException("Référence LUT invalide.");
        foreach (var (id, value) in Values ?? [])
            if (!Parameters.ById.TryGetValue(id, out var spec) || !double.IsFinite(value) || value < spec.Min || value > spec.Max)
                throw new InvalidDataException("Réglage de développement hors plage.");
        if (Disabled?.Any(id => !Parameters.ById.ContainsKey(id)) == true)
            throw new InvalidDataException("Paramètre inconnu.");
        foreach (var points in (Curves ?? []).Values)
        {
            if (points.IsDefault || points.Length > 32 || points.Length == 1 ||
                points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y) || p.X is < 0 or > 1 || p.Y is < 0 or > 1) ||
                points.Zip(points.Skip(1)).Any(p => p.First.X >= p.Second.X))
                throw new InvalidDataException("Courbe de développement invalide.");
        }
    }
}

public sealed record DevelopRevision(DateTimeOffset Date, string Label, DevelopSettings Settings);
public sealed record DevelopVariant(Guid Id, string Name, DevelopSettings Settings);
public sealed record DevelopState(DevelopSettings Settings, ImmutableArray<DevelopRevision>? History = null,
    ImmutableArray<DevelopVariant>? Variants = null)
{
    public static DevelopState New { get; } = new(DevelopSettings.Empty);
    public DevelopState Change(DevelopSettings settings, string label)
    {
        if (settings == Settings) return this;
        settings.Check();
        var previous = History ?? [];
        return this with
        {
            Settings = settings,
            History = [.. previous.TakeLast(19), new(DateTimeOffset.Now, label, Settings)]
        };
    }

    public IEnumerable<DevelopSettings> AllSettings()
    {
        yield return Settings;
        foreach (var revision in History ?? []) yield return revision.Settings;
        foreach (var variant in Variants ?? []) yield return variant.Settings;
    }
}

public readonly record struct DevelopTarget(DevelopScope Scope, Guid PhotoId, Guid PageId = default, Guid CellId = default, string? Group = null);

public sealed class ResolvedDevelopment
{
    private readonly float[] _values;
    public IReadOnlyDictionary<CurveChannel, ImmutableArray<CurvePoint>> Curves { get; }
    public LutApplication? Lut { get; }
    public LutSource? LutAsset { get; }
    public MaskKind Mask { get; }
    public CreativeLook? Creative { get; }
    public ImmutableArray<ArtMark> Artwork { get; }
    public string Key { get; }
    public bool Neutral { get; }
    public bool AdjustsPixels { get; }
    public float this[Parameter p] => _values[(int)p];

    internal ResolvedDevelopment(float[] values, Dictionary<CurveChannel, ImmutableArray<CurvePoint>> curves,
        LutApplication? lut, LutSource? source, MaskKind mask, CreativeLook? creative = null, ImmutableArray<ArtMark> artwork = default)
    {
        _values = values;
        Curves = curves;
        Lut = lut;
        LutAsset = source;
        Mask = mask;
        Creative = creative is { Neutral: false } ? creative : null;
        Artwork = artwork.IsDefault ? [] : artwork;
        var changes = Parameters.All.Where(p => (float)p.Neutral != this[p.Id]).ToArray();
        AdjustsPixels = changes.Length != 0 || curves.Values.Any(p => !p.IsEmpty) ||
            lut is { Enabled: true, Strength: > 0 } && source is not null || Creative is not null;
        Neutral = !AdjustsPixels && Artwork.IsEmpty;
        Key = Neutral ? "" : string.Join("|", changes.Select(p => ((int)p.Id) + "=" + this[p.Id].ToString("R", CultureInfo.InvariantCulture))
            .Concat(curves.OrderBy(p => p.Key).Select(k => $"{k.Key}={string.Join(';', k.Value.Select(p => FormattableString.Invariant($"{p.X:R},{p.Y:R}")))}"))
            .Append(lut is { Enabled: true } ? FormattableString.Invariant($"{lut.Id}:{lut.Strength:R}:{lut.Order}") : "")
            .Append(mask.ToString())
            .Append(Creative is null ? "" : System.Text.Json.JsonSerializer.Serialize(Creative))
            .Append(Artwork.IsEmpty ? "" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(Artwork)))));
    }
}

public static class Development
{
    private static float[] Defaults() => Enumerable.Range(0, Parameters.Count).Select(i => (float)Parameters.ById[(Parameter)i].Neutral).ToArray();
    public static ResolvedDevelopment Identity { get; } = new(Defaults(), [], null, null, MaskKind.None);
    public static bool IsHash(string id) => id.Length == 64 && id.All(Uri.IsHexDigit);

    public static DevelopState? Get(Project p, DevelopTarget t) => t.Scope switch
    {
        DevelopScope.Document => p.Development,
        DevelopScope.Group => t.Group is { } g ? p.GroupDevelopment?.GetValueOrDefault(g) : null,
        DevelopScope.Source => p.Photos.FirstOrDefault(photo => photo.Id == t.PhotoId)?.Development,
        _ => p.Pages.FirstOrDefault(x => x.Id == t.PageId)?.Placements.GetValueOrDefault(t.CellId)?.Development
    };

    public static Project Set(Project p, DevelopTarget t, DevelopState state)
    {
        switch (t.Scope)
        {
            case DevelopScope.Document: return p with { Development = state };
            case DevelopScope.Group when t.Group is { Length: > 0 } group:
                return p with { GroupDevelopment = (p.GroupDevelopment ?? ImmutableDictionary<string, DevelopState>.Empty).SetItem(group, state) };
            case DevelopScope.Source:
                for (var i = 0; i < p.Photos.Length; i++)
                    if (p.Photos[i].Id == t.PhotoId)
                        return p with { Photos = p.Photos.SetItem(i, p.Photos[i] with { Development = state }) };
                break;
            case DevelopScope.Occurrence:
                for (var i = 0; i < p.Pages.Length; i++)
                {
                    var page = p.Pages[i];
                    if (page.Id != t.PageId || !page.Placements.TryGetValue(t.CellId, out var placement) || placement.PhotoId != t.PhotoId) continue;
                    if (placement.Locked || Geometry.Cells(page).First(c => c.Id == t.CellId).Region.Locked)
                        throw new InvalidOperationException("L’occurrence est verrouillée.");
                    return p with { Pages = p.Pages.SetItem(i, page with
                    {
                        Placements = page.Placements.SetItem(t.CellId, placement with { Development = state, Manual = true })
                    }) };
                }
                break;
        }
        throw new InvalidOperationException("Ce réglage n’a plus de cible.");
    }

    public static ResolvedDevelopment Resolve(Project p, Photo photo, Page? page = null, Cell? cell = null,
        DevelopTarget? draftTarget = null, DevelopSettings? draft = null)
    {
        var t = draftTarget;
        var group = cell?.Region.Group;
        var levels = new[]
        {
            t?.Scope == DevelopScope.Document ? draft : p.Development?.Settings,
            group is null ? null : t?.Scope == DevelopScope.Group && group == t.Value.Group ? draft : p.GroupDevelopment?.GetValueOrDefault(group)?.Settings,
            t?.Scope == DevelopScope.Source && t.Value.PhotoId == photo.Id ? draft : photo.Development?.Settings,
            cell is null || page is null ? null :
                t?.Scope == DevelopScope.Occurrence && t.Value.PageId == page.Id && t.Value.CellId == cell.Id
                    ? draft : page.Placements.GetValueOrDefault(cell.Id)?.Development?.Settings
        };
        if (levels.All(l => l is null || l.Bypass)) return Identity;
        var result = Defaults();
        var curves = new Dictionary<CurveChannel, ImmutableArray<CurvePoint>>();
        LutApplication? lut = null;
        var mask = MaskKind.None;
        CreativeLook? creative = null;
        ImmutableArray<ArtMark> artwork = [];
        foreach (var layer in levels)
        {
            if (layer is null || layer.Bypass) continue;
            foreach (var (id, value) in layer.Values ?? [])
            {
                var neutral = Parameters.ById[id].Neutral;
                result[(int)id] = (float)(layer.AutoKeys?.Contains(id) == true ? neutral + (value - neutral) * layer.AutoAmount : value);
            }
            foreach (var id in layer.Disabled ?? []) result[(int)id] = (float)Parameters.ById[id].Neutral;
            foreach (var (channel, points) in layer.Curves ?? []) curves[channel] = points;
            if (layer.Lut is { } next) lut = next;
            if (layer.Mask is { } m) mask = m;
            if (layer.Creative is { } effect) creative = effect;
            if (layer.Artwork is { } marks) artwork = marks;
        }
        return new(result, curves, lut, lut?.Id is { } idLut ? p.Luts?.GetValueOrDefault(idLut) : null, mask, creative, artwork);
    }

    public static IEnumerable<DevelopState> States(Project p)
    {
        if (p.Development is not null) yield return p.Development;
        foreach (var group in (p.GroupDevelopment ?? []).Values) yield return group;
        foreach (var photo in p.Photos) if (photo.Development is not null) yield return photo.Development;
        foreach (var page in p.Pages)
            foreach (var placement in page.Placements.Values)
                if (placement.Development is not null) yield return placement.Development;
    }

    public static HashSet<string> UsedLuts(Project project) => States(project).SelectMany(s => s.AllSettings())
        .Select(s => s.Lut?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
}
