using System.Collections.Immutable;
using System.IO;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Output;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cadra;

public sealed record Preferences(int AutosaveSeconds = 45, int HistoryDepth = 60,
    double InspectorWidth = 274, double FilmHeight = 122, bool Inspector = true, bool Film = true,
    ViewOptions? View = null, string[]? Recent = null, bool DisplayIcc = false, string? ProofIcc = null,
    string? DefaultPrinter = null, Dictionary<string, PrintCalibration>? Calibrations = null, double ScreenScale = 1,
    string? InitialFolder = null, bool ReopenRecent = false, int RecentLimit = 12,
    double InterfaceScale = 1, int PrintDpi = 300, Dictionary<string, WorkspacePreset>? Workspaces = null,
    EdgeJoinDirection JoinDirection = EdgeJoinDirection.FirstToSecond, bool InspectorPixels = false, bool ContextHelp = false);

public sealed record WorkspacePreset(ViewOptions View, bool Inspector, bool Film, double InspectorWidth, double FilmHeight);

public sealed class Workspace : ObservableObject
{
    private ImmutableArray<Photo> _photoSource;
    public History History { get; private set; } = new(Project.New());
    public Project Project => History.Current;
    public Project Saved { get; private set; }
    public string? Path { get; private set; }
    public bool Portable { get; private set; }
    public bool Dirty => !ReferenceEquals(Project, Saved);
    public int Index { get; private set; }
    public Page Page => Project.Pages[Index];
    public HashSet<Guid> Cells { get; } = [];
    public Dictionary<Guid, Photo> Photos { get; private set; } = [];
    public RelayCommand Undo { get; }
    public RelayCommand Redo { get; }

    public Workspace()
    {
        Saved = Project;
        Undo = new(() => { History.Undo(); Refresh(); }, () => History.CanUndo);
        Redo = new(() => { History.Redo(); Refresh(); }, () => History.CanRedo);
    }

    public void Change(Project project, object? gesture = null)
    {
        ProjectStore.Check(project);
        History.Change(project, gesture);
        Refresh();
    }

    public void Update(Page page, object? gesture = null)
    {
        ProjectStore.CheckPage(page);
        Change(Project with { Pages = Project.Pages.SetItem(Index, page) }, gesture);
    }

    public void Open(Project project, string? path, int depth, bool recovered = false)
    {
        History = new(project, depth);
        Saved = recovered ? Project.New() : project;
        Path = path;
        Portable = !project.Photos.IsEmpty && project.Photos.All(p => p.Embedded);
        Index = 0;
        Cells.Clear();
        Refresh();
    }

    public void SavedAt(Project snapshot, string path, bool portable)
    {
        History.EndGesture();
        Saved = snapshot;
        Path = path;
        Portable = portable;
        Refresh();
    }

    public void SelectPage(int page)
    {
        if (Math.Clamp(page, 0, Project.Pages.Length - 1) == Index) return;
        Index = Math.Clamp(page, 0, Project.Pages.Length - 1);
        Cells.Clear();
        Refresh();
    }

    public void Refresh()
    {
        Index = Math.Clamp(Index, 0, Project.Pages.Length - 1);
        Cells.IntersectWith(Geometry.Cells(Page).Select(c => c.Id));
        if (_photoSource != Project.Photos)
        {
            _photoSource = Project.Photos;
            Photos = _photoSource.ToDictionary(p => p.Id);
        }
        Undo.NotifyCanExecuteChanged();
        Redo.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Project));
    }
}

public sealed record PhotoItem(Photo Photo)
{
    public override string ToString() => Label;
    public string Label => (Photo.Favorite ? "★ " : "") + Photo.Name;
    public string Detail => $"{Photo.Name}\n{Photo.DisplayWidth:0} × {Photo.DisplayHeight:0} px" +
        (Photo.Cutout is null ? "" : "\nDécoupe préparée") +
        (File.Exists(Photo.Path) ? "" : "\nFichier manquant");
}
