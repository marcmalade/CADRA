using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Cadra.Core;

namespace Cadra.Lab;

public sealed record LutEntry(LutSource Source, string Category, string[] Tags, bool Favorite = false,
    double Intensity = 1, string? Title = null, int Size1D = 0, int Size3D = 0, string? Origin = null)
{
    public string Label => (Favorite ? "★ " : "") + Source.Name;
    public string Detail => $"{Category} · " + (Size3D > 0 ? $"{Size3D}³" : $"{Size1D} points") +
        (Tags.Length > 0 ? " · " + string.Join(", ", Tags) : "");
}

public sealed class LutLibrary(string data)
{
    public const long MaxFile = 128L * 1024 * 1024;
    private string Catalog => Path.Combine(data, "luts.json");
    private string Assets => Path.Combine(data, "lut-data");
    public static string Root => Path.GetFullPath(Environment.GetEnvironmentVariable("CADRA_LUT_ROOT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ComfyUI", "models", "luts"));

    public LutEntry[] Entries() => File.Exists(Catalog) ? ProjectStore.ReadJson<LutEntry[]>(Catalog) : [];
    public void Save(IEnumerable<LutEntry> entries) => ProjectStore.WriteJson(Catalog, entries.ToArray());

    public static IEnumerable<string> Folder(string path, bool hald = false) => Directory.EnumerateFiles(path, "*",
        new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
        .Where(file => IsLut(file, hald)).Order(StringComparer.CurrentCultureIgnoreCase);

    private static bool IsLut(string file, bool hald) => Path.GetExtension(file).ToLowerInvariant() is ".cube" or ".3dl" ||
        hald && Path.GetExtension(file).ToLowerInvariant() is ".png" or ".tiff" or ".tif";

    public LutEntry Import(string path, string category = "Personnel", string[]? tags = null)
    {
        using var stream = File.OpenRead(path);
        return Import(stream, Path.GetFileName(path), category, tags ?? Tags(path), path);
    }

    public IReadOnlyList<LutEntry> ImportZip(string path)
    {
        using var file = File.OpenRead(path);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        if (archive.Entries.Count > 1000) throw new InvalidDataException("Le pack contient plus de 1 000 entrées.");
        var entries = archive.Entries.Where(e => e.Name.Length > 0 && IsLut(e.Name, true)).ToArray();
        if (entries.Length == 0 || entries.Sum(e => e.Length) > 512L * 1024 * 1024)
            throw new InvalidDataException("Le pack ne contient aucune LUT admissible ou dépasse 512 Mio décompressés.");
        var validated = new List<LutEntry>();
        foreach (var item in entries)
        {
            if (item.Length is <= 0 or > MaxFile) throw new InvalidDataException($"Taille invalide : {item.Name}.");
            var segments = item.FullName.Replace('\\', '/').Split('/');
            if (segments.Any(s => s is "" or "." or ".." || s.Contains(':')) ||
                item.Name != Path.GetFileName(item.Name))
                throw new InvalidDataException("Le pack contient un chemin de LUT invalide.");
            using var content = item.Open();
            using var memory = new MemoryStream((int)item.Length);
            CopyBounded(content, memory, item.Length);
            memory.Position = 0;
            var category = segments.Length > 1 ? segments[^2] : Path.GetFileNameWithoutExtension(path);
            validated.Add(Import(memory, item.Name, category, Tags(item.Name), path));
        }
        return validated;
    }

    public (LutEntry[] Entries, string[] Errors) Seed()
    {
        var entries = Entries().ToDictionary(x => x.Source.Id, StringComparer.Ordinal);
        var errors = new List<string>();
        void Add(string path, string category, string? expected = null, string? family = null)
        {
            try
            {
                using var file = File.OpenRead(path);
                var id = Convert.ToHexString(SHA256.HashData(file));
                if (expected is not null && !id.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("L’empreinte du catalogue diffère.");
                if (entries.ContainsKey(id)) return;
                file.Position = 0;
                var tags = Tags(path).Concat(family is { Length: > 0 } ? [family] : Array.Empty<string>()).ToArray();
                entries.Add(id, Import(file, Path.GetFileName(path), category, tags, path));
            }
            catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or InvalidDataException)
            { errors.Add(Path.GetFileName(path) + " · " + e.Message); }
        }

        var shared = Path.Combine(Root, "cadra-selection");
        var selection = Path.Combine(shared, "selection.json");
        try
        {
            if (File.Exists(selection))
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(selection));
                var curated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in json.RootElement.GetProperty("selected").EnumerateArray().Take(50))
                {
                    var name = row.GetProperty("file").GetString() ?? "";
                    var family = row.GetProperty("family").GetString();
                    var category = row.TryGetProperty("category", out var c) ? c.GetString() ?? "Filter" : family ?? "Filter";
                    var relative = row.TryGetProperty("relative_path", out var p) ? p.GetString() ?? name : name;
                    var full = Path.GetFullPath(relative, shared);
                    if (!full.StartsWith(shared + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    var hash = row.GetProperty("sha256").GetString() ?? "";
                    curated.Add(hash);
                    Add(full, category, hash, family);
                }
                foreach (var entry in entries.Values.Where(e => e.Origin?.StartsWith(shared + Path.DirectorySeparatorChar,
                             StringComparison.OrdinalIgnoreCase) == true && !curated.Contains(e.Source.Id)).ToArray())
                    entries[entry.Source.Id] = entry with { Category = "Archivées" };
            }
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            errors.Add("Catalogue local · " + e.Message);
        }
        var mine = Path.Combine(Root, "mine");
        if (Directory.Exists(mine))
            foreach (var file in Folder(mine)) Add(file, "Mes LUTs");
        Save(entries.Values);
        return ([.. entries.Values], [.. errors]);
    }

    private LutEntry Import(Stream stream, string name, string category, string[] tags, string? origin)
    {
        if (stream.Length is <= 0 or > MaxFile) throw new InvalidDataException("Une LUT doit tenir dans 128 Mio.");
        var format = LutTable.Format(name);
        var table = LutTable.Read(stream, format);
        stream.Position = 0;
        var id = Convert.ToHexString(SHA256.HashData(stream));
        stream.Position = 0;
        var path = Path.Combine(Assets, id + ProjectStore.LutExtension(format));
        if (!File.Exists(path))
            ProjectStore.Atomic(path, output => CopyBounded(stream, output, stream.Length));
        var lut = new LutSource(id, Path.GetFileNameWithoutExtension(name), path, format);
        LutCache.Add(id, table);
        return new(lut, category, tags, Title: table.Title, Size1D: table.Size1D, Size3D: table.Size3D, Origin: origin);
    }

    public LutEntry ImportEmbedded(string name, LutFormat format, byte[] content, string category)
    {
        using var stream = new MemoryStream(content, writable: false);
        return Import(stream, Path.GetFileNameWithoutExtension(name) + ProjectStore.LutExtension(format), category, [], null);
    }

    private static string[] Tags(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var tags = new List<string>();
        if (name.Contains("rec709", StringComparison.OrdinalIgnoreCase)) tags.Add("Rec.709");
        if (name.Contains("log", StringComparison.OrdinalIgnoreCase)) tags.Add("Log · entrée à vérifier");
        if (name.Contains("protune", StringComparison.OrdinalIgnoreCase)) tags.Add("ProTune");
        return [.. tags];
    }

    private static void CopyBounded(Stream source, Stream output, long expected)
    {
        var buffer = new byte[128 * 1024];
        long size = 0;
        int read;
        while ((read = source.Read(buffer)) != 0)
        {
            size += read;
            if (size > expected) throw new InvalidDataException("Taille du fichier LUT incohérente.");
            output.Write(buffer, 0, read);
        }
        if (size != expected) throw new InvalidDataException("Fichier LUT tronqué.");
    }
}

public static class LutCache
{
    private static readonly Dictionary<string, (LutTable Table, long Last)> Entries = [];
    private static long _clock, _bytes;

    public static LutTable Get(LutSource source)
    {
        lock (Entries)
        {
            if (Entries.TryGetValue(source.Id, out var value))
            {
                Entries[source.Id] = (value.Table, ++_clock);
                return value.Table;
            }
        }
        using var stream = File.OpenRead(source.Path);
        if (stream.Length is <= 0 or > LutLibrary.MaxFile ||
            !Convert.ToHexString(SHA256.HashData(stream)).Equals(source.Id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"LUT modifiée : {source.Name}.");
        stream.Position = 0;
        var table = LutTable.Read(stream, source.Format);
        Add(source.Id, table);
        return table;
    }

    public static void Add(string id, LutTable table)
    {
        lock (Entries)
        {
            if (Entries.Remove(id, out var previous)) _bytes -= previous.Table.ByteCount;
            Entries[id] = (table, ++_clock);
            _bytes += table.ByteCount;
            while (_bytes > 82_000_000 || Entries.Count > 48)
            {
                var first = Entries.MinBy(e => e.Value.Last);
                Entries.Remove(first.Key);
                _bytes -= first.Value.Table.ByteCount;
            }
        }
    }
}
