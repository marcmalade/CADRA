using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using Cadra.Core;

namespace Cadra;

internal static partial class Chrome
{
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void SetDark(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            const int immersiveDarkMode = 20;
            var enabled = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, immersiveDarkMode, ref enabled, sizeof(int));
        };
    }
}

public sealed class EnumCaption : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        GridMode.AutoGrid => "Grille automatique", GridMode.ExactSize => "Dimensions exactes",
        GridMode.SmartDistribute => "Distribution intelligente", GridMode.UniformWidth => "Largeur uniforme",
        GridMode.UniformHeight => "Hauteur uniforme", GridMode.UniformLongEdge => "Côté long uniforme",
        GridMode.UniformShortEdge => "Côté court uniforme", GridMode.FreeLayout => "Composition libre",
        Distribution.Start => "Début", Distribution.Center => "Centrer", Distribution.Spread => "Répartir",
        FitMode.Fit => "Contenir (Fit)", FitMode.Fill => "Remplir (Fill)", FitMode.Crop => "Recadrer",
        FitMode.OriginalSize => "Taille d’origine",
        Shape.Rectangle => "Rectangle", Shape.Square => "Carré", Shape.Rounded => "Coins arrondis",
        Shape.Circle => "Cercle", Shape.Oval => "Ovale", Shape.Free => "Libre", Shape.Mat => "Passe-partout",
        Shape.Polaroid => "Polaroid", Shape.MiniPolaroid => "Mini Polaroid", Shape.Slide => "Diapositive",
        Shape.Id => "Photo d’identité", Shape.Panorama => "Panorama", Shape.Booth => "Photomaton", Shape.Svg => "SVG",
        Cuts.None => "Aucun", Cuts.Corners => "Angles", Cuts.Cutter => "Cutter", Cuts.Scissors => "Ciseaux",
        Anchor.Center => "Centre", Anchor.TopLeft => "Haut gauche", Anchor.Top => "Haut", Anchor.TopRight => "Haut droite",
        Anchor.Left => "Gauche", Anchor.Right => "Droite", Anchor.BottomLeft => "Bas gauche", Anchor.Bottom => "Bas",
        Anchor.BottomRight => "Bas droite",
        _ => value.ToString() ?? ""
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
