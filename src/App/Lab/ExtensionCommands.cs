using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml;
using System.Xml.Linq;
using Cadra.Core;
using Cadra.Lab;
using Microsoft.Win32;
using SkiaSharp;

namespace Cadra;

public partial class MainWindow
{
    private string ExtensionPath => Path.Combine(_data, "extensions.json");
    private string PendingEditorPath => Path.Combine(_data, "editor-pending.json");
    private sealed record ExternalWork(string File, string Name);

    private async Task PluginsDialog()
    {
        var list = File.Exists(ExtensionPath) ? ProjectStore.ReadJson<ExtensionEntry[]>(ExtensionPath).ToList() : [];
        using var form = new Form(this, "Extensions", 620, "Appliquer à la photo");
        var rows = new ListBox { Height = 190 };
        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        form.Add(actions);
        form.Add(rows);
        var info = Label("");
        form.Add(info);
        ExtensionEntry? Selected() => (rows.SelectedItem as ListBoxItem)?.Tag as ExtensionEntry;
        void Refresh(string? id = null)
        {
            rows.Items.Clear();
            foreach (var entry in list.OrderBy(x => x.Manifest.Name))
            {
                var item = new ListBoxItem { Tag = entry, Content = entry.Manifest.Name +
                    $" · {entry.Manifest.Version} · " + (entry.Enabled ? "Actif" : "Désactivé") };
                rows.Items.Add(item);
                if (entry.Manifest.Id == id) rows.SelectedItem = item;
            }
            if (rows.SelectedIndex < 0 && rows.Items.Count > 0) rows.SelectedIndex = 0;
        }
        void Save(string? id = null) { ProjectStore.WriteJson(ExtensionPath, list.ToArray()); Refresh(id); }
        void Button(string name, Action action)
        {
            var b = new Button { Content = name, Margin = new Thickness(0, 0, 4, 4) };
            b.Click += (_, _) => { try { action(); } catch (Exception e) when (e is not OutOfMemoryException) { info.Text = e.Message; } };
            actions.Children.Add(b);
        }
        void Register(ExtensionEntry e)
        {
            list.RemoveAll(x => x.Manifest.Id == e.Manifest.Id);
            list.Add(e);
        }
        Button("Installer le manifeste…", () =>
        {
            var path = OpenFile("Manifeste CADRA|*.json");
            if (path is null) return;
            var plugin = ExtensionRunner.Inspect(path);
            Register(plugin);
            Save(plugin.Manifest.Id);
        });
        Button("Ajouter un dossier…", () =>
        {
            var folder = new OpenFolderDialog { Title = "Dossier de manifestes CADRA" };
            if (folder.ShowDialog(form.Window) != true) return;
            var found = Directory.GetFiles(folder.FolderName, "*.cadra-plugin.json").Select(ExtensionRunner.Inspect).ToArray();
            foreach (var item in found) Register(item);
            Save(found.LastOrDefault()?.Manifest.Id);
        });
        Button("Ajouter G’MIC CLI…", () =>
        {
            var path = OpenFile("Exécutable G’MIC|gmic.exe");
            if (path is null) return;
            var m = new ExtensionManifest("gmic", "G’MIC · Netteté légère", "CLI local", 1, "CeCILL / CeCILL-C selon distribution",
                "Commande sharpen 14 sur une copie PNG.", Path.GetFileName(path));
            Register(new(m, ExtensionKind.Gmic, path, ExtensionRunner.Hash(path)));
            Save(m.Id);
        });
        Button("Activer / désactiver", () =>
        {
            if (Selected() is not { } entry) return;
            if (!entry.Enabled && !Confirm($"Activer « {entry.Manifest.Name} » ? Cette extension s’exécute avec vos permissions Windows, dans un processus séparé.")) return;
            list[list.IndexOf(entry)] = entry with { Enabled = !entry.Enabled };
            Save(entry.Manifest.Id);
        });
        Button("Retirer", () =>
        {
            if (Selected() is not { } entry) return;
            list.Remove(entry);
            Save();
        });
        rows.SelectionChanged += (_, _) =>
        {
            if (Selected() is { } e)
                info.Text = $"{e.Manifest.Description}\nAPI {e.Manifest.ApiVersion} · {e.Manifest.License}\n{e.Path}" +
                    (e.LastError is { Length: > 0 } error ? "\nDernière erreur · " + error : "");
            else info.Text = "";
        };
        Refresh();
        if (!form.Show() || Selected() is not { } selected) return;
        if (!selected.Enabled) { Notice("Activez l’extension choisie"); return; }
        var target = EnsureTarget();
        var paths = await WorkingCopy(target, "extension-work");
        var output = Path.Combine(Path.GetDirectoryName(paths.File)!, "result.png");
        try
        {
            await Work("Traitement externe…", () => { ExtensionRunner.Run(selected, paths.File, output).GetAwaiter().GetResult(); return true; });
            var photo = await Task.Run(() => Imaging.Inspect(output));
            AddExternalPhoto(photo, paths.Name + " · " + selected.Manifest.Name);
            list[list.IndexOf(selected)] = selected with { LastError = null };
        }
        catch (Exception e)
        {
            list[list.IndexOf(selected)] = selected with { LastError = e.Message };
            throw;
        }
        finally { ProjectStore.WriteJson(ExtensionPath, list.ToArray()); }
    }

    private async Task OpenExternal()
    {
        var target = EnsureTarget();
        var exe = OpenFile("Éditeur externe Windows|*.exe");
        if (exe is null) return;
        var work = await WorkingCopy(target, "editor-work");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(work.File)! };
        info.ArgumentList.Add(work.File);
        using var editor = Process.Start(info) ?? throw new InvalidOperationException("Impossible de démarrer cet éditeur.");
        ProjectStore.WriteJson(PendingEditorPath, work);
        Notice("Copie ouverte · Extensions → Réimporter la version externe");
    }

    private async Task ReturnExternal()
    {
        if (!File.Exists(PendingEditorPath)) { Notice("Aucune version externe en cours"); return; }
        var work = ProjectStore.ReadJson<ExternalWork>(PendingEditorPath);
        var photo = await Work("Réimportation de la version externe…", () => Imaging.Inspect(work.File));
        AddExternalPhoto(photo, work.Name + " · version externe");
        File.Delete(PendingEditorPath);
    }

    private async Task<ExternalWork> WorkingCopy(DevelopTarget target, string category)
    {
        if (!TryAnchor(out var photo, out var page, out var cell)) throw new InvalidOperationException("Sélectionnez une photo.");
        var recipe = Development.Resolve(_vm.Project, photo, page, cell);
        var path = Path.Combine(_data, category, Guid.NewGuid().ToString("N"), "photo.png");
        return await Work("Création d’une copie de travail…", () =>
        {
            using var bitmap = DevelopEngine.Render(photo, Math.Min(8000, Math.Max(photo.Width, photo.Height)), recipe);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            ProjectStore.Atomic(path, png.SaveTo);
            return new ExternalWork(path, _vm.Photos[target.PhotoId].Name);
        });
    }

    private void AddExternalPhoto(Photo photo, string name)
    {
        var added = photo with { Name = name, Embedded = true };
        _selected.Clear();
        _selected.Add(added.Id);
        _vm.Change(_vm.Project with { Photos = _vm.Project.Photos.Add(added) });
        Notice("Version ajoutée à la bibliothèque · " + name);
    }

    private void ImportXmp()
    {
        var path = OpenFile("Preset XMP|*.xmp");
        if (path is null) return;
        var mapping = new Dictionary<string, Parameter>(StringComparer.Ordinal)
        {
            ["Exposure2012"] = Parameter.Exposure, ["Contrast2012"] = Parameter.Contrast,
            ["Highlights2012"] = Parameter.Highlights, ["Shadows2012"] = Parameter.Shadows,
            ["Whites2012"] = Parameter.Whites, ["Blacks2012"] = Parameter.Blacks, ["Clarity2012"] = Parameter.Clarity,
            ["Texture"] = Parameter.Texture, ["Dehaze"] = Parameter.Dehaze, ["Saturation"] = Parameter.Saturation,
            ["Vibrance"] = Parameter.Vibrance, ["Sharpness"] = Parameter.Sharpness, ["LuminanceSmoothing"] = Parameter.LumaDenoise,
            ["ColorNoiseReduction"] = Parameter.ChromaDenoise, ["IncrementalTemperature"] = Parameter.Temperature,
            ["IncrementalTint"] = Parameter.Tint
        };
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 1_000_000 });
        var doc = XDocument.Load(reader);
        XNamespace crs = "http://ns.adobe.com/camera-raw-settings/1.0/";
        var fields = doc.Descendants().Attributes().Where(a => a.Name.Namespace == crs).Select(a => (a.Name.LocalName, a.Value))
            .Concat(doc.Descendants().Where(e => e.Name.Namespace == crs).Select(e => (e.Name.LocalName, e.Value)));
        var found = new Dictionary<Parameter, double>();
        var skipped = new HashSet<string>();
        foreach (var (key, value) in fields)
        {
            if (mapping.TryGetValue(key, out var id) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
                found[id] = v;
            else skipped.Add(key);
        }
        if (found.Count == 0) throw new InvalidDataException("Ce XMP ne contient aucun réglage compatible.");
        using var form = new Form(this, "Import XMP partiel", 550);
        form.Text("Réglages traduits · " + string.Join(", ", found.Keys.Select(p => Parameters.ById[p].Label)));
        if (skipped.Count > 0) form.Text("Champs ignorés · " + string.Join(", ", skipped.Order().Take(30)));
        if (!form.Show()) return;
        SetDevelopment(s => found.Aggregate(s, (current, field) => current.Set(field.Key, field.Value)), "Preset XMP partiel");
    }
}
