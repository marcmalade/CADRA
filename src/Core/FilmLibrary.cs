namespace Cadra.Core;

public sealed record FilmRecipe(string Name, string Category, double Contrast, double Chroma, double Warmth,
    double Tint, double Grain, double Size, double Density, double Halation, double Shoulder, double Microcontrast,
    double Vignette, double Sharpness, double Black, double Mono = 0)
{
    public DevelopSettings Apply(DevelopSettings settings)
    {
        settings = settings.Reset(DevelopmentSection.Film) with { Film = Name, Bypass = false };
        foreach (var (p, value) in new (Parameter, double)[]
        {
            (Parameter.FilmContrast,Contrast), (Parameter.FilmChroma,Chroma), (Parameter.FilmWarmth,Warmth),
            (Parameter.FilmTint,Tint), (Parameter.FilmGrain,Grain), (Parameter.FilmSize,Size),
            (Parameter.FilmDensity,Density), (Parameter.FilmHalation,Halation), (Parameter.FilmShoulder,Shoulder),
            (Parameter.FilmMicrocontrast,Microcontrast), (Parameter.FilmVignette,Vignette),
            (Parameter.FilmSharpness,Sharpness), (Parameter.FilmBlack,Black), (Parameter.FilmMono,Mono)
        }) settings = settings.Set(p, value);
        return settings;
    }
}

public static class FilmLibrary
{
    public static IReadOnlyList<FilmRecipe> Profiles { get; } =
    [
        new("Négatif portrait fin", "Couleur", -14,-8,7,4,13,1.15,46,4,29,-8,4,6,6),
        new("Négatif portrait 400", "Couleur", -7,-4,9,5,23,1.5,56,8,24,-3,6,8,5),
        new("Négatif soleil", "Couleur", 11,13,18,2,25,1.8,65,10,12,7,9,10,-3),
        new("Négatif paysage saturé", "Couleur", 18,20,3,-5,14,1.1,48,5,11,12,7,15,-9),
        new("Négatif lumière du jour", "Couleur", 13,8,-2,-8,25,1.5,59,7,14,9,12,10,-6),
        new("Négatif pastel froid", "Couleur", -17,-13,-9,-5,17,1.3,50,5,28,-7,5,5,8),
        new("Diapositive équilibrée", "Couleur", 22,9,-3,1,11,1.0,51,1,5,13,7,16,-13),
        new("Diapositive paysage", "Couleur", 30,23,-2,-2,9,.8,52,2,4,15,12,18,-16),
        new("Tungstène nocturne", "Couleur", 15,4,-25,6,31,1.8,70,37,17,4,13,9,-3),
        new("Négatif haute latitude", "Couleur", -20,-5,2,1,18,1.35,52,7,35,1,3,8,10),
        new("Monochrome reportage", "Noir et blanc", 20,0,0,0,29,1.7,68,8,20,17,10,18,-12,100),
        new("Monochrome grain fin", "Noir et blanc", 8,0,0,0,15,1.05,53,1,15,10,4,15,-2,100),
        new("Monochrome latitude", "Noir et blanc", -12,0,0,0,24,1.45,60,4,28,4,6,12,7,100),
        new("Monochrome contrasté", "Noir et blanc", 32,0,0,0,35,1.9,74,7,11,20,12,20,-17,100),
        new("Monochrome doux", "Noir et blanc", -17,0,0,0,12,1.2,54,2,31,-8,5,5,10,100),
        new("Compact 35 mm", "Optique", 14,9,10,0,23,1.7,65,11,14,5,22,9,-4),
        new("Télémétrique", "Optique", 11,0,2,-2,15,1.2,50,4,15,17,13,16,-4),
        new("Moyen format", "Optique", -10,-3,4,0,9,.85,44,4,29,4,4,7,5),
        new("Portrait diffus", "Optique", -15,-7,6,2,13,1.05,44,15,32,-14,13,3,6),
        new("Reportage contrasté", "Optique", 22,3,-3,0,20,1.4,59,6,12,20,11,18,-10),
        new("Instantané crème", "Instantané", -18,-11,21,3,15,1.45,42,23,37,-16,19,2,12),
        new("Instantané bleu-vert", "Instantané", 7,-14,-21,-14,27,1.75,63,16,29,-4,24,6,8),
        new("Bi-objectif carré", "Optique", -6,-8,6,1,12,1.1,46,12,27,-2,25,5,8),
        new("Télémétrique noir et blanc", "Noir et blanc", 24,0,0,0,18,1.15,61,3,18,22,12,19,-12,100)
    ];
}
