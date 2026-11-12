using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;

namespace Cadra.Lab;

public sealed class LutTable
{
    private readonly Vector3[] _shaper;
    private readonly Vector3[] _cube;
    private readonly Vector3 _oneMin, _oneMax, _threeMin, _threeMax;

    public string? Title { get; }
    public int Size1D => _shaper.Length;
    public int Size3D { get; }
    public long ByteCount => (_shaper.LongLength + _cube.LongLength) * 12;

    private LutTable(string? title, Vector3[] shaper, Vector3[] cube, int size, Vector3 oneMin, Vector3 oneMax,
        Vector3 threeMin, Vector3 threeMax)
    {
        Title = title;
        Size3D = size;
        _shaper = shaper;
        _cube = cube;
        _oneMin = oneMin;
        _oneMax = oneMax;
        _threeMin = threeMin;
        _threeMax = threeMax;
    }

    public Vector3 Apply(Vector3 rgb)
    {
        if (_shaper.Length > 0)
        {
            var x = Normalize(rgb, _oneMin, _oneMax) * (_shaper.Length - 1);
            var r = (int)x.X;
            var g = (int)x.Y;
            var b = (int)x.Z;
            var last = _shaper.Length - 1;
            rgb = new(Mix(_shaper[r].X, _shaper[Math.Min(r + 1, last)].X, x.X - r),
                Mix(_shaper[g].Y, _shaper[Math.Min(g + 1, last)].Y, x.Y - g),
                Mix(_shaper[b].Z, _shaper[Math.Min(b + 1, last)].Z, x.Z - b));
        }

        if (Size3D == 0) return rgb;
        var point = Normalize(rgb, _threeMin, _threeMax) * (Size3D - 1);
        var x0 = (int)point.X; var y0 = (int)point.Y; var z0 = (int)point.Z;
        var x1 = Math.Min(x0 + 1, Size3D - 1);
        var y1 = Math.Min(y0 + 1, Size3D - 1);
        var z1 = Math.Min(z0 + 1, Size3D - 1);
        var fx = point.X - x0; var fy = point.Y - y0; var fz = point.Z - z0;
        Vector3 At(int r, int g, int b) => _cube[r + Size3D * (g + Size3D * b)];
        var a = Vector3.Lerp(Vector3.Lerp(At(x0, y0, z0), At(x1, y0, z0), fx),
            Vector3.Lerp(At(x0, y1, z0), At(x1, y1, z0), fx), fy);
        var d = Vector3.Lerp(Vector3.Lerp(At(x0, y0, z1), At(x1, y0, z1), fx),
            Vector3.Lerp(At(x0, y1, z1), At(x1, y1, z1), fx), fy);
        return Vector3.Lerp(a, d, fz);
    }

    private static Vector3 Normalize(Vector3 value, Vector3 min, Vector3 max) =>
        Vector3.Clamp((value - min) / (max - min), Vector3.Zero, Vector3.One);

    private static float Mix(float a, float b, float x) => a + (b - a) * x;

    public static LutFormat Format(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".cube" => LutFormat.Cube,
        ".3dl" => LutFormat.ThreeDl,
        ".png" => LutFormat.HaldPng,
        ".tif" or ".tiff" => LutFormat.HaldTiff,
        _ => throw new NotSupportedException("Sélectionnez un fichier .cube, .3dl ou HaldCLUT PNG/TIFF.")
    };

    public static LutTable Read(Stream source, LutFormat format) => format switch
    {
        LutFormat.Cube => ReadCube(source),
        LutFormat.ThreeDl => Read3Dl(source),
        LutFormat.HaldPng or LutFormat.HaldTiff => ReadHald(source, format),
        _ => throw new InvalidDataException("Format LUT non reconnu.")
    };

    private static LutTable ReadCube(Stream source)
    {
        using var reader = new StreamReader(source, leaveOpen: true);
        string? title = null;
        Vector3 min = Vector3.Zero, max = Vector3.One;
        (Vector3 Min, Vector3 Max)? input1 = null, input3 = null;
        var size1 = 0;
        var size3 = 0;
        Vector3[]? samples = null;
        var index = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var row = Clean(line);
            if (row.IsEmpty) continue;
            if (char.IsAsciiLetter(row[0]))
            {
                var keyword = Token(ref row).ToString();
                if (samples is not null || !seen.Add(keyword))
                    throw new InvalidDataException("En-tête CUBE répété ou placé après les données.");
                switch (keyword)
                {
                    case "TITLE": title = row.Trim().Trim('"').ToString(); break;
                    case "DOMAIN_MIN": min = Vector(ref row); End(row); break;
                    case "DOMAIN_MAX": max = Vector(ref row); End(row); break;
                    case "LUT_1D_SIZE": size1 = Int(Token(ref row), 2, 65536); End(row); break;
                    case "LUT_3D_SIZE": size3 = Int(Token(ref row), 2, 129); End(row); break;
                    case "LUT_1D_INPUT_RANGE": input1 = Range(ref row); break;
                    case "LUT_3D_INPUT_RANGE": input3 = Range(ref row); break;
                    default: throw new InvalidDataException($"Directive CUBE inconnue : {keyword}.");
                }
                continue;
            }
            if (size1 + size3 == 0) throw new InvalidDataException("Dimensions CUBE absentes.");
            samples ??= new Vector3[size1 + size3 * size3 * size3];
            if (index >= samples.Length) throw new InvalidDataException("Données CUBE supplémentaires.");
            samples[index++] = Vector(ref row);
            End(row);
        }
        if (samples is null || index != samples.Length) throw new InvalidDataException("Table CUBE incomplète.");
        ValidateRange(min, max);
        var one = input1 ?? (min, max);
        var three = input3 ?? (size1 > 0 ? (Vector3.Zero, Vector3.One) : (min, max));
        return new(title, samples[..size1], samples[size1..], size3, one.Item1, one.Item2, three.Item1, three.Item2);
    }

    private static LutTable Read3Dl(Stream source)
    {
        using var reader = new StreamReader(source, leaveOpen: true);
        var samples = new List<Vector3>();
        int[]? shaper = null;
        int? depth = null, inputExponent = null;
        var max = 0f;
        while (reader.ReadLine() is { } line)
        {
            var row = Clean(line);
            if (row.IsEmpty) continue;
            var first = Token(ref row);
            if (first.SequenceEqual("Mesh".AsSpan()))
            {
                inputExponent = Int(Token(ref row), 1, 7);
                depth = Int(Token(ref row), 8, 16);
                End(row);
                continue;
            }
            if (first.SequenceEqual("3DMESH".AsSpan()) || first.StartsWith("LUT".AsSpan()) ||
                first.SequenceEqual("gamma".AsSpan())) continue;

            var n = Int(first, 0, 131071);
            var g = Int(Token(ref row), 0, 131071);
            var b = Int(Token(ref row), 0, 131071);
            if (!row.Trim().IsEmpty)
            {
                if (samples.Count != 0 || shaper is not null) throw new InvalidDataException("Shaper 3DL inattendu.");
                var bins = new List<int> { n, g, b };
                while (!row.Trim().IsEmpty)
                {
                    if (bins.Count >= 65536) throw new InvalidDataException("Shaper 3DL trop long.");
                    bins.Add(Int(Token(ref row), 0, 65535));
                }
                shaper = bins.ToArray();
                continue;
            }
            if (samples.Count >= 129 * 129 * 129) throw new InvalidDataException("Table 3DL trop grande.");
            samples.Add(new(n, g, b));
            max = Math.Max(max, Math.Max(n, Math.Max(g, b)));
        }
        var size = (int)Math.Round(Math.Cbrt(samples.Count));
        if (size is < 2 or > 129 || size * size * size != samples.Count ||
            inputExponent is { } exp && (1 << exp) + 1 != size)
            throw new InvalidDataException("Le volume 3DL n’est pas cubique.");
        var limit = (1 << (depth ?? InferDepth(max))) - 1;
        var reordered = new Vector3[samples.Count];
        for (var r = 0; r < size; r++)
            for (var g = 0; g < size; g++)
                for (var b = 0; b < size; b++)
                    reordered[r + size * (g + size * b)] = samples[b + size * (g + size * r)] / limit;
        var steps = Array.Empty<Vector3>();
        if (shaper is { Length: > 0 })
        {
            if (shaper.Zip(shaper.Skip(1)).Any(p => p.First >= p.Second))
                throw new InvalidDataException("Shaper 3DL décroissant ou répété.");
            var input = (1 << InferDepth(shaper[^1])) - 1;
            steps = shaper.Select(x => new Vector3((float)x / input)).ToArray();
        }
        return new(null, steps, reordered, size, Vector3.Zero, Vector3.One, Vector3.Zero, Vector3.One);
    }

    private static int InferDepth(float maximum)
    {
        foreach (var bits in new[] { 8, 10, 12, 14, 16 })
            if (maximum <= (1 << (bits + 1)) - 1) return bits;
        throw new InvalidDataException("Profondeur 3DL invalide.");
    }

    private static LutTable ReadHald(Stream source, LutFormat format)
    {
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnDemand);
        if (decoder.Frames.Count != 1 || format == LutFormat.HaldPng && decoder is not PngBitmapDecoder ||
            format == LutFormat.HaldTiff && decoder is not TiffBitmapDecoder)
            throw new InvalidDataException("Conteneur HaldCLUT invalide.");
        var frame = decoder.Frames[0];
        var side = frame.PixelWidth;
        var level = (int)Math.Round(Math.Cbrt(side));
        if (side != frame.PixelHeight || level is < 2 or > 11 || level * level * level != side)
            throw new InvalidDataException("Un HaldCLUT est carré et son côté doit être un cube entier (8, 27, 64, 125…).");
        var stride = checked(side * 8);
        var pixels = new ushort[checked(side * side * 4)];
        new FormatConvertedBitmap(frame, PixelFormats.Rgba64, null, 0).CopyPixels(pixels, stride, 0);
        var rgb = new Vector3[side * side];
        for (var i = 0; i < rgb.Length; i++)
        {
            var j = i * 4;
            if (pixels[j + 3] != ushort.MaxValue) throw new InvalidDataException("Un HaldCLUT doit être opaque.");
            rgb[i] = new Vector3(pixels[j], pixels[j + 1], pixels[j + 2]) / ushort.MaxValue;
        }
        var n = level * level;
        // Reject ordinary images that happen to be square with the right dimensions. A
        // Hald represents continuous RGB axes and normally repeats a red-ramp seam.
        var energy = 0d;
        var span = 0d;
        var count = 0;
        for (var b = 0; b < n; b += Math.Max(1, n / 11))
            for (var g = 0; g < n; g += Math.Max(1, n / 11))
            {
                var i = n * (g + n * b);
                span += Vector3.Distance(rgb[i], rgb[i + n - 1]);
                if (g > 0) energy += Vector3.Distance(rgb[i], rgb[i - n]);
                if (b > 0) energy += Vector3.Distance(rgb[i], rgb[i - n * n]);
                count++;
            }
        if (span / count < .055 || energy / (count * 2) > Math.Max(.32, 2.8 / n))
            throw new InvalidDataException("La continuité des axes RVB ne correspond pas à une table HaldCLUT.");
        return new(null, [], rgb, n, Vector3.Zero, Vector3.One, Vector3.Zero, Vector3.One);
    }

    private static ReadOnlySpan<char> Clean(string line)
    {
        if (line.Length > 700_000) throw new InvalidDataException("Ligne LUT trop longue.");
        var row = line.AsSpan().Trim();
        var quoted = false;
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] == '"') quoted = !quoted;
            else if (row[i] == '#' && !quoted) return row[..i].Trim();
        }
        return row;
    }

    private static ReadOnlySpan<char> Token(ref ReadOnlySpan<char> line)
    {
        line = line.TrimStart();
        var end = line.IndexOfAny(' ', '\t');
        if (end < 0) end = line.Length;
        var token = line[..end];
        line = line[end..];
        return token;
    }

    private static Vector3 Vector(ref ReadOnlySpan<char> row) =>
        new(Float(Token(ref row)), Float(Token(ref row)), Float(Token(ref row)));

    private static (Vector3, Vector3) Range(ref ReadOnlySpan<char> row)
    {
        var min = new Vector3(Float(Token(ref row)));
        var max = new Vector3(Float(Token(ref row)));
        End(row);
        ValidateRange(min, max);
        return (min, max);
    }

    private static void ValidateRange(Vector3 min, Vector3 max)
    {
        if (min.X >= max.X || min.Y >= max.Y || min.Z >= max.Z)
            throw new InvalidDataException("Domaine LUT invalide.");
    }

    private static void End(ReadOnlySpan<char> row)
    {
        if (!row.Trim().IsEmpty) throw new InvalidDataException("Colonnes LUT supplémentaires.");
    }

    private static float Float(ReadOnlySpan<char> token)
    {
        if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ||
            !float.IsFinite(result) || Math.Abs(result) > 10000)
            throw new InvalidDataException("Valeur LUT invalide.");
        return result;
    }

    private static int Int(ReadOnlySpan<char> token, int min, int max)
    {
        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result < min || result > max)
            throw new InvalidDataException("Entier LUT invalide.");
        return result;
    }
}
