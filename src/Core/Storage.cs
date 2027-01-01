using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cadra.Core;

public sealed record Archive(int Version, Project Project, Dictionary<Guid, Asset> Assets,
    Dictionary<string, Asset>? LutFiles = null);
public sealed record Asset(string Entry, string Hash, long Length);

public sealed class ProjectStore(string cache)
{
    private const int Version = 5;
    private const long MaxLut = 128L * 1024 * 1024;
    private const long MaxJson = 64 * 1024 * 1024;
    private const long MaxAsset = 1L * 1024 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IgnoreReadOnlyProperties = true,
        MaxDepth = 128,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static void Atomic(string path, Action<FileStream> write)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(file);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public void Save(Project project, string path, bool portable, bool relative = true)
    {
        Check(project);
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Atomic(path, output =>
        {
            using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
            var assets = new Dictionary<Guid, Asset>();
            var copies = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
            var photos = project.Photos.Select(photo =>
            {
                if (portable || photo.Embedded)
                {
                    if (!copies.TryGetValue(photo.Path, out var asset))
                    {
                        using var source = File.OpenRead(photo.Path);
                        if (source.Length > MaxAsset || source.Length == 0)
                            throw new InvalidDataException("Taille de ressource non prise en charge.");
                        var ext = Path.GetExtension(photo.Path);
                        if (!ext.All(c => c == '.' || char.IsAsciiLetterOrDigit(c)) || ext.Length > 12) ext = "";
                        var name = "assets/" + photo.Id.ToString("N") + ext.ToLowerInvariant();
                        using var entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                        var digest = CopyHash(source, entry, source.Length);
                        asset = new(name, digest, source.Length);
                        copies.Add(photo.Path, asset);
                    }
                    assets.Add(photo.Id, asset);
                    return photo with { Path = asset.Entry, Embedded = true };
                }
                return photo with { Path = relative ? Path.GetRelativePath(folder, photo.Path) : photo.Path };
            }).ToImmutableArray();
            var lutFiles = new Dictionary<string, Asset>(StringComparer.Ordinal);
            var embedded = ImmutableDictionary.CreateBuilder<string, LutSource>(StringComparer.Ordinal);
            foreach (var id in Development.UsedLuts(project).Order(StringComparer.Ordinal))
            {
                var lut = project.Luts![id];
                var name = "luts/" + id + LutExtension(lut.Format);
                using var source = File.OpenRead(lut.Path);
                if (source.Length <= 0 || source.Length > MaxLut) throw new InvalidDataException("Fichier LUT trop volumineux.");
                using var payload = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                var digest = CopyHash(source, payload, source.Length);
                if (!digest.Equals(id, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"La LUT « {lut.Name} » a changé depuis son import.");
                lutFiles[id] = new(name, digest, source.Length);
                embedded[id] = lut with { Path = name };
            }
            using var manifest = zip.CreateEntry("project.json", CompressionLevel.Fastest).Open();
            JsonSerializer.Serialize(manifest, new Archive(Version,
                project with { Photos = photos, Luts = embedded.Count > 0 ? embedded.ToImmutable() : null }, assets,
                lutFiles.Count == 0 ? null : lutFiles), Json);
        });
    }

    public Project Load(string path)
    {
        path = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(path)!;
        using var stream = File.OpenRead(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.Entries.Count > 10257 ||
            zip.Entries.Select(x => x.FullName).Distinct(StringComparer.Ordinal).Count() != zip.Entries.Count)
            throw new InvalidDataException("Archive invalide.");
        var manifest = zip.GetEntry("project.json");
        if (manifest is null || manifest.Length > MaxJson) throw new InvalidDataException("Manifeste CADRA invalide.");
        Archive doc;
        using (var input = manifest.Open())
            doc = JsonSerializer.Deserialize<Archive>(input, Json) ?? throw new InvalidDataException("Projet vide.");
        if (doc.Version is < 1 or > Version) throw new InvalidDataException("Version de projet non prise en charge.");
        Check(doc.Project);
        if (doc.Assets is null || doc.Assets.Count != doc.Project.Photos.Count(p => p.Embedded) ||
            zip.Entries.Count != doc.Assets.Values.Select(a => a.Entry).Distinct().Count() + (doc.LutFiles?.Count ?? 0) + 1)
            throw new InvalidDataException("Index des ressources invalide.");
        var extracted = new Dictionary<string, string>(StringComparer.Ordinal);
        var photos = doc.Project.Photos.Select(photo =>
        {
            if (!photo.Embedded) return photo with { Path = Path.GetFullPath(photo.Path, folder) };
            if (!doc.Assets.TryGetValue(photo.Id, out var asset) || asset.Entry != photo.Path ||
                !asset.Entry.StartsWith("assets/", StringComparison.Ordinal) ||
                !IsSafeName(asset.Entry[7..]) || asset.Hash.Length != 64 || !asset.Hash.All(Uri.IsHexDigit) ||
                asset.Length <= 0 || asset.Length > MaxAsset)
                throw new InvalidDataException("Index des ressources invalide.");
            if (extracted.TryGetValue(asset.Hash + asset.Entry, out var prior)) return photo with { Path = prior };
            var entry = zip.GetEntry(asset.Entry);
            if (entry is null || entry.Length != asset.Length) throw new InvalidDataException("Ressource manquante ou tronquée.");
            var destination = Path.Combine(cache, asset.Hash + Path.GetExtension(asset.Entry));
            using (var data = entry.Open())
                Atomic(destination, file =>
                {
                    if (!CopyHash(data, file, asset.Length).Equals(asset.Hash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Le contrôle d’intégrité d’une photo a échoué.");
                });
            extracted.Add(asset.Hash + asset.Entry, destination);
            return photo with { Path = destination };
        }).ToImmutableArray();
        var used = Development.UsedLuts(doc.Project);
        if (used.Count != (doc.LutFiles?.Count ?? 0))
            throw new InvalidDataException("Index des LUTs invalide.");
        var luts = ImmutableDictionary.CreateBuilder<string, LutSource>(StringComparer.Ordinal);
        foreach (var id in used)
        {
            var lut = doc.Project.Luts![id];
            var expected = "luts/" + id + LutExtension(lut.Format);
            if (!doc.LutFiles!.TryGetValue(id, out var file) || file.Entry != expected || lut.Path != expected ||
                !file.Hash.Equals(id, StringComparison.OrdinalIgnoreCase) || file.Length is <= 0 or > MaxLut)
                throw new InvalidDataException("Ressource LUT invalide.");
            var entry = zip.GetEntry(expected);
            if (entry is null || entry.Length != file.Length) throw new InvalidDataException("LUT manquante ou tronquée.");
            var destination = Path.Combine(cache, "luts", id + LutExtension(lut.Format));
            using (var data = entry.Open())
                Atomic(destination, output =>
                {
                    if (!CopyHash(data, output, file.Length).Equals(id, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("L’intégrité d’une LUT ne correspond pas.");
                });
            luts[id] = lut with { Path = destination };
        }
        return doc.Project with { Photos = photos, Luts = luts.Count > 0 ? luts.ToImmutable() : null };
    }

    public static string LutExtension(LutFormat format) => format switch
    {
        LutFormat.Cube => ".cube",
        LutFormat.ThreeDl => ".3dl",
        LutFormat.HaldPng => ".png",
        LutFormat.HaldTiff => ".tiff",
        _ => throw new InvalidDataException("Format LUT inconnu.")
    };

    private static bool IsSafeName(string name) => name.Length > 0 && name[0] != '.' &&
        name.All(c => c == '.' || char.IsAsciiLetterOrDigit(c));

    private static string CopyHash(Stream source, Stream destination, long length)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long total = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            total += read;
            if (total > length) throw new InvalidDataException("Ressource plus longue que prévu.");
            hash.AppendData(buffer, 0, read);
            destination.Write(buffer, 0, read);
        }
        if (total != length) throw new InvalidDataException("Ressource tronquée.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public static void WriteJson<T>(string path, T value) => Atomic(path, file => JsonSerializer.Serialize(file, value, Json));

    public static T ReadJson<T>(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxJson) throw new InvalidDataException("Fichier JSON trop volumineux.");
        return JsonSerializer.Deserialize<T>(file, Json) ?? throw new InvalidDataException("Fichier JSON vide.");
    }

    public static void Check(Project p)
    {
        if (p.Id == Guid.Empty || p.Pages.IsDefaultOrEmpty || p.Pages.Length > 10000 ||
            p.Photos.IsDefault || p.Photos.Length > 10000 || p.Photos.Sum(x => (long)x.Repeat) > 100000 ||
            p.Pages.Select(x => x.Id).Distinct().Count() != p.Pages.Length)
            throw new InvalidDataException("Le projet dépasse les limites documentaires.");
        var ids = new HashSet<Guid>();
        foreach (var photo in p.Photos)
        {
            if (!ids.Add(photo.Id) || photo.Id == Guid.Empty || string.IsNullOrWhiteSpace(photo.Path) ||
                photo.Width <= 0 || photo.Height <= 0 || photo.Repeat is < 1 or > 999 ||
                photo.Orientation is < 1 or > 8 || photo.Turns is < 0 or > 3 ||
                !double.IsFinite(photo.DpiX) || !double.IsFinite(photo.DpiY) || photo.DpiX < 0 || photo.DpiY < 0 ||
                string.IsNullOrWhiteSpace(photo.Name))
                throw new InvalidDataException("Métadonnées photo invalides.");
            photo.Cutout?.Check();
        }
        foreach (var page in p.Pages) CheckPage(page, ids);
        if ((p.Luts?.Count ?? 0) > 256 || (p.GroupDevelopment?.Count ?? 0) > 10000)
            throw new InvalidDataException("Le projet contient trop de ressources de développement.");
        foreach (var state in Development.States(p))
        {
            if ((state.History?.Length ?? 0) > 20 || (state.Variants?.Length ?? 0) > 32 ||
                state.Variants?.Any(v => v.Id == Guid.Empty || string.IsNullOrWhiteSpace(v.Name) || v.Name.Length > 120) == true)
                throw new InvalidDataException("Historique ou variante invalide.");
            foreach (var settings in state.AllSettings()) settings.Check();
        }
        foreach (var id in Development.UsedLuts(p))
            if (!Development.IsHash(id) || p.Luts?.TryGetValue(id, out var lut) != true || lut is null || lut.Id != id ||
                string.IsNullOrWhiteSpace(lut.Path) || string.IsNullOrWhiteSpace(lut.Name))
                throw new InvalidDataException("Une LUT du projet est introuvable.");
    }

    public static void CheckPage(Page page, IReadOnlySet<Guid>? ids = null)
    {
        if (page.Id == Guid.Empty || page.Paper.Width is < 10 or > 2000 || page.Paper.Height is < 10 or > 2000 ||
            !page.Margins.Valid || !page.PrintableMargins.Valid ||
            new[] { page.GutterX, page.GutterY, page.Bleed, page.Safety }.Any(x => !double.IsFinite(x) || x < 0 || x > 200) ||
            !Color(page.Background))
            throw new InvalidDataException("Paramètres de papier invalides.");
        var cells = Geometry.Cells(page);
        var seen = new HashSet<Guid>();
        foreach (var cell in cells)
        {
            var s = cell.Style;
            if (!seen.Add(cell.Id) || cell.Id == Guid.Empty || !cell.Region.Inset.Valid ||
                !Color(s.Background) || !Color(s.Stroke) ||
                new[] { s.Padding, s.Border, s.Radius, s.Ratio, s.WindowW, s.WindowH }.Any(x => !double.IsFinite(x) || x < 0) ||
                (s.WindowW == 0) != (s.WindowH == 0) || s.Border > Math.Min(cell.Outer.W, cell.Outer.H) / 2 ||
                s.Caption.Length > 300 || s.Shape == Shape.Svg && (s.SvgPath is null || s.SvgPath.Length > 100000 ||
                    s.SvgViewBox is not { Valid: true }))
                throw new InvalidDataException("Paramètres de cadre invalides.");
        }
        foreach (var (id, item) in page.Placements)
            if (!seen.Contains(id) || item.PhotoId is { } pid && ids is not null && !ids.Contains(pid) ||
                !double.IsFinite(item.Zoom) || item.Zoom is < .05 or > 100 ||
                item.Crop is { } crop && (!new Box(0, 0, 1, 1).Contains(crop) || crop.W < .01 || crop.H < .01) ||
                new[] { item.OffsetX, item.OffsetY, item.Degrees }.Any(x => !double.IsFinite(x) || Math.Abs(x) > 3600) ||
                item.Layer is { Valid: false } || item.Stack is < -1000000 or > 1000000)
                throw new InvalidDataException("Placement invalide.");
    }

    private static bool Color(string color) => color.Length is 7 or 9 && color[0] == '#' && color[1..].All(Uri.IsHexDigit);
}
