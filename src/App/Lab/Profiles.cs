using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cadra.Lab;

public static class Profiles
{
    private static readonly ColorContext Srgb = new(PixelFormats.Bgra32);

    public static string ColorModel(string profile)
    {
        using var file = File.OpenRead(profile);
        if (file.Length is < 132 or > 16_000_000) throw new InvalidDataException("Taille de profil ICC invalide.");
        Span<byte> header = stackalloc byte[128];
        file.ReadExactly(header);
        if (!header[36..40].SequenceEqual("acsp"u8))
            throw new InvalidDataException("Le fichier ne contient pas de profil ICC.");
        return Encoding.ASCII.GetString(header[16..20]);
    }

    public static BitmapSource Proof(BitmapSource source, string path)
    {
        var model = ColorModel(path);
        var device = new ColorContext(new Uri(Path.GetFullPath(path)));
        var format = model switch
        {
            "RGB " => PixelFormats.Rgba64,
            "CMYK" => PixelFormats.Cmyk32,
            _ => throw new NotSupportedException("L’épreuve prend en charge les profils ICC RVB et CMJN.")
        };
        var printer = new ColorConvertedBitmap(source, Srgb, device, format);
        var simulation = new ColorConvertedBitmap(printer, device, Srgb, PixelFormats.Pbgra32);
        return Materialize(simulation);
    }

    public static BitmapSource Display(BitmapSource source, string? path)
    {
        if (path is null || Path.GetFileName(path).StartsWith("sRGB", StringComparison.OrdinalIgnoreCase)) return source;
        var display = new ColorContext(new Uri(Path.GetFullPath(path)));
        return Materialize(new ColorConvertedBitmap(source, Srgb, display, PixelFormats.Pbgra32));
    }

    private static BitmapSource Materialize(BitmapSource image)
    {
        var row = checked(image.PixelWidth * 4);
        var bytes = new byte[checked(row * image.PixelHeight)];
        image.CopyPixels(bytes, row, 0);
        var frozen = BitmapSource.Create(image.PixelWidth, image.PixelHeight, image.DpiX, image.DpiY,
            PixelFormats.Pbgra32, null, bytes, row);
        frozen.Freeze();
        return frozen;
    }

    public static string? MonitorProfile(IntPtr window)
    {
        var monitor = MonitorFromWindow(window, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
        var dc = CreateDC("DISPLAY", info.Device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try
        {
            var length = 1024u;
            var buffer = new StringBuilder((int)length);
            return GetICMProfile(dc, ref length, buffer) && File.Exists(buffer.ToString()) ? buffer.ToString() : null;
        }
        finally { DeleteDC(dc); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left, Top, Right, Bottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDC(string driver, string device, string? output, IntPtr data);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetICMProfile(IntPtr dc, ref uint length, StringBuilder path);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
