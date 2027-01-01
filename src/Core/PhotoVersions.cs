namespace Cadra.Core;

public static class PhotoVersions
{
    public static Project AppendEdit(Project before, Project edited, Guid photoId, out Photo? version)
    {
        version = null;
        var source = before.Photos.FirstOrDefault(p => p.Id == photoId);
        var changed = edited.Photos.FirstOrDefault(p => p.Id == photoId);
        if (source is null || changed is null || changed == source) return edited;
        var stem = source.Name.Length > 108 ? source.Name[..108] : source.Name;
        var name = stem + " · retouche";
        for (var revision = 2; edited.Photos.Any(p => p.Name == name); revision++) name = $"{stem} · retouche {revision}";
        version = changed.NewVersion(name);
        return edited with { Photos = edited.Photos.SetItem(edited.Photos.IndexOf(changed), source).Add(version) };
    }
}
