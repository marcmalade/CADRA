using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Cadra.Core;
using SkiaSharp;

namespace Cadra.Lab;

public enum ExtensionKind { DotNet, Gmic }
public sealed record ExtensionManifest(string Id, string Name, string Version, int ApiVersion, string License,
    string Description, string Binary, string? Type = null);
public sealed record ExtensionEntry(ExtensionManifest Manifest, ExtensionKind Kind, string Path, string Hash,
    bool Enabled = false, string? LastError = null);

public static class ExtensionRunner
{
    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static ExtensionEntry Inspect(string manifestFile)
    {
        var m = ProjectStore.ReadJson<ExtensionManifest>(manifestFile);
        if (m.ApiVersion != 1 || m.Id.Length is < 2 or > 120 || m.Name.Length is < 1 or > 120 || m.Version.Length == 0 ||
            m.License.Length == 0 || m.Type is not { Length: > 0 } || Path.GetFileName(m.Binary) != m.Binary ||
            !Path.GetExtension(m.Binary).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Manifeste d’extension CADRA v1 invalide.");
        var binary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifestFile))!, m.Binary);
        if (!File.Exists(binary)) throw new FileNotFoundException("Assembly de l’extension introuvable.", binary);
        return new(m, ExtensionKind.DotNet, binary, Hash(binary));
    }

    public static async Task Run(ExtensionEntry entry, string input, string output, string? host = null,
        CancellationToken cancellation = default)
    {
        if (!entry.Enabled || !Hash(entry.Path).Equals(entry.Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Extension désactivée ou fichier modifié depuis son activation.");
        var folder = Path.GetDirectoryName(output)!;
        var task = Path.Combine(folder, "extension.json");
        var error = output + ".error";
        ProcessStartInfo info;
        if (entry.Kind == ExtensionKind.DotNet)
        {
            host ??= Path.ChangeExtension(Assembly.GetExecutingAssembly().Location, ".exe");
            if (!File.Exists(host)) throw new FileNotFoundException("Hôte CADRA introuvable.", host);
            ProjectStore.WriteJson(task, entry);
            info = new ProcessStartInfo(host);
            foreach (var argument in new[] { "--cadra-filter-v1", task, input, output }) info.ArgumentList.Add(argument);
        }
        else
        {
            info = new ProcessStartInfo(entry.Path);
            foreach (var argument in new[] { input, "sharpen", "14", "output", output }) info.ArgumentList.Add(argument);
        }
        info.WorkingDirectory = folder;
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Impossible de démarrer l’extension.");
        try { await process.WaitForExitAsync(cancellation).WaitAsync(TimeSpan.FromSeconds(45), cancellation); }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        if (process.ExitCode != 0 || !File.Exists(output))
        {
            var detail = File.Exists(error) && new FileInfo(error).Length < 8192 ? File.ReadAllText(error) : $"Code {process.ExitCode}";
            throw new InvalidOperationException("Extension en échec · " + detail);
        }
        var source = Imaging.Inspect(input);
        var result = Imaging.Inspect(output);
        if (source.Width != result.Width || source.Height != result.Height)
            throw new InvalidDataException("Un filtre API v1 doit conserver les dimensions.");
    }

    public static int Worker(string[] args)
    {
        if (args.Length != 4) return 3;
        var path = args[3];
        try
        {
            var entry = ProjectStore.ReadJson<ExtensionEntry>(args[1]);
            if (!entry.Enabled || entry.Kind != ExtensionKind.DotNet || entry.Manifest.ApiVersion != 1 ||
                entry.Hash != Hash(entry.Path)) throw new InvalidDataException("Extension non validée.");
            var context = new PluginContext(entry.Path);
            var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(entry.Path));
            var type = assembly.GetType(entry.Manifest.Type!, throwOnError: true)!;
            if (!typeof(ICadraFilterV1).IsAssignableFrom(type) || Activator.CreateInstance(type) is not ICadraFilterV1 filter)
                throw new InvalidDataException("La classe n’implémente pas ICadraFilterV1.");
            var photo = Imaging.Inspect(args[2]);
            var image = LinearCodec.Decode(photo, Math.Max(photo.Width, photo.Height));
            var rgba = MemoryMarshal.Cast<System.Numerics.Vector4, float>(image.Pixels.AsSpan());
            filter.Apply(rgba, image.Width, image.Height, new Dictionary<string, double>());
            foreach (var v in rgba)
                if (!float.IsFinite(v)) throw new InvalidDataException("Le filtre a produit une valeur invalide.");
            using var bitmap = LinearCodec.Encode(image);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            ProjectStore.Atomic(path, png.SaveTo);
            return 0;
        }
        catch (Exception e)
        {
            try { File.WriteAllText(path + ".error", e.Message[..Math.Min(e.Message.Length, 2000)]); }
            catch (IOException) { }
            return 1;
        }
    }

    private sealed class PluginContext(string path) : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver = new(Path.GetFullPath(path));
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(ICadraFilterV1).Assembly.GetName().Name) return typeof(ICadraFilterV1).Assembly;
            var resolved = _resolver.ResolveAssemblyToPath(name);
            return resolved is null ? null : LoadFromAssemblyPath(resolved);
        }
    }
}
