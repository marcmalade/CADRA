using System.Collections.Immutable;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cadra.Core;
using Microsoft.Win32;
using Geometry = Cadra.Core.Geometry;
using Frame = Cadra.Core.Frame;

namespace Cadra;

public partial class MainWindow : Window
{
    private readonly Workspace _vm = new();
    private readonly string _data = App.ProfilePath;
    private readonly ProjectStore _store;
    private readonly DispatcherTimer _timer = new();
    private readonly SemaphoreSlim _thumbnailJobs = new(4);
    private readonly Dictionary<(string, int, int), BitmapSource?> _thumbnails = [];
    private ImmutableArray<Photo> _displayed;
    private readonly HashSet<Guid> _selected = [];
    private Preferences _prefs = new();
    private bool _sync;
    private bool _busy;
    private bool _closing;
    private bool _showPhotos;
    private string _panel = "Page";
    private Point _dragStart;
    private MenuItem _recentMenu = null!;
    private Project? _checkpoint;
    private Placement? _placementClipboard;
    private Frame? _frameClipboard;
    private Cell? _cellClipboard;
    private Placement? _cellPhotoClipboard;

    private string SettingsPath => Path.Combine(_data, "settings.json");
    private string RecoveryPath => Path.Combine(_data, "recovery.cadra");
    private string PreviousPath => Path.Combine(_data, "recovery-previous.cadra");
    private string LibraryPath => Path.Combine(_data, "templates.json");
    private string AppTitle => _vm.Path is null ? "Sans titre" : Path.GetFileNameWithoutExtension(_vm.Path);


    public MainWindow()
    {
        _store = new(Path.Combine(_data, "media"));
        InitializeComponent();
        Chrome.SetDark(this);
        DataContext = _vm;
        Sheet.State = _vm;
        Sheet.SelectionChanged = () =>
        {
            if (_panel == "Dev" && _vm.Cells.Count > 0) { Safely(() => OpenDevelopment(false)); return; }
            if (_vm.Cells.Count > 0) _panel = "Zone";
            Refresh();
        };
        Sheet.MoveCells = bounds => Safely(() => _vm.Update(Geometry.SetBounds(_vm.Page, bounds)));
        Sheet.MoveCrop = (x, y) => Safely(() => EditPlacements(p => p with { OffsetX = p.OffsetX + x, OffsetY = p.OffsetY + y }));
        Sheet.DropPhotos = (id, ids) => Safely(() => Put(id, ids));
        Sheet.Exchange = (a, b) => Safely(() => Swap(a, b));
        Sheet.EditPlacement = () => Safely(() => OpenDevelopment(true));
        Sheet.Recipe = ResolveCell;
        Sheet.RenderError = Notice;
        Sheet.ViewChanged = () => { _prefs = _prefs with { View = Sheet.View }; Refresh(); };
        _vm.PropertyChanged += (_, _) => { _resolvedCells.Clear(); Refresh(); };
        InitLab();
        BuildMenus();
        BuildShortcuts();
        SortChoice.ItemsSource = new[] { "Ordre du projet", "Nom", "Date de prise", "Dimensions", "Non placées" };
        SortChoice.SelectedIndex = 0;
        try { if (File.Exists(SettingsPath)) _prefs = ProjectStore.ReadJson<Preferences>(SettingsPath); }
        catch (Exception e) { Notice("Préférences illisibles · " + e.Message); }
        ApplyInterfaceScale();
        InspectorColumn.Width = new(Math.Clamp(_prefs.InspectorWidth, 210, 430));
        FilmRow.Height = new(Math.Clamp(_prefs.FilmHeight, 70, 260));
        Sheet.View = _prefs.View is { GridStep: > 0 } view ? view : new();
        SetInspector(_prefs.Inspector);
        SetFilm(_prefs.Film);
        _vm.History.Limit = Math.Clamp(_prefs.HistoryDepth, 1, 500);
        _timer.Tick += async (_, _) => await Checkpoint();
        ConfigureTimer();
        _proofProfile = _prefs.ProofIcc is { } proof && File.Exists(proof) ? proof : null;
        _useDisplayProfile = _prefs.DisplayIcc;
        ContentRendered += async (_, _) =>
        {
            RefreshMonitorProfile();
            await Recover();
        };
        LocationChanged += (_, _) => RefreshMonitorProfile();
        DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
        };
        Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                e.Handled = true;
                if (paths.Length == 1 && Path.GetExtension(paths[0]).Equals(".cadra", StringComparison.OrdinalIgnoreCase))
                    await RunAsync(() => OpenPath(paths[0]));
                else await RunAsync(() => Import(Expand(paths)));
            }
        };
        Sheet.ContextMenu = MenuOf(("Placement…", "placement"), ("Cadre et masque…", "frame"), ("Subdiviser…", "split"),
            ("Fusionner", "merge"), ("Dupliquer", "dupCell"), ("Verrouiller la zone", "lockCell"),
            ("Retirer la photo", "clearPhoto"), ("Supprimer la zone", "deleteCell"));
        Film.ContextMenu = PhotoMenu();
        PhotoWall.ContextMenu = PhotoMenu();
        Refresh();
    }

    private ContextMenu PhotoMenu() => MenuOf(("Placer", "place"), ("Informations et nom…", "photoInfo"),
        ("Rotation de 90°", "rotatePhoto"), ("Favori", "favorite"), ("Dupliquer", "dupPhoto"),
        ("Avancer dans l’ordre", "photoUp"), ("Reculer dans l’ordre", "photoDown"), ("Supprimer", "removePhoto"));

    private void BuildMenus()
    {
        void Menu(string name, params (string Caption, string Action, string? Shortcut)[] actions)
        {
            var top = new MenuItem { Header = name };
            foreach (var (caption, action, shortcut) in actions)
            {
                if (action == "-") top.Items.Add(new Separator());
                else
                {
                    var item = Entry(caption, action, shortcut);
                    top.Items.Add(item);
                    if (action == "recent") _recentMenu = item;
                }
            }
            MainMenu.Items.Add(top);
        }
        Menu("_Fichier", ("Nouveau projet", "new", "Ctrl+N"), ("Ouvrir…", "open", "Ctrl+O"), ("Ouvrir récent", "recent", null),
            ("Enregistrer", "save", "Ctrl+S"), ("Enregistrer sous…", "saveAs", "Ctrl+Maj+S"),
            ("Enregistrer une copie…", "copy", null), ("Enregistrer une copie portable…", "portable", null),
            ("", "-", null), ("Importer photos…", "import", "Ctrl+I"), ("Importer dossier…", "importFolder", null),
            ("Relocaliser les photos…", "relink", null), ("Exporter les planches…", "export", null),
            ("Préparer l’impression…", "print", "Ctrl+P"), ("", "-", null), ("Fermer le projet", "close", null), ("Quitter", "exit", null));
        Menu("_Édition", ("Annuler", "undo", "Ctrl+Z"), ("Rétablir", "redo", "Ctrl+Y"),
            ("Couper la zone", "cutCell", "Ctrl+X"), ("Copier", "copyCell", "Ctrl+C"), ("Coller", "paste", "Ctrl+V"),
            ("Dupliquer", "duplicate", "Ctrl+D"), ("Tout sélectionner", "all", "Ctrl+A"),
            ("Désélectionner", "none", "Échap"), ("Préférences…", "preferences", null));
        Menu("_Affichage", ("Ajuster à la fenêtre", "fit", null), ("Zoom avant", "zoomIn", null), ("Zoom arrière", "zoomOut", null),
            ("Plein écran", "fullscreen", "F11"), ("Aperçu propre", "clean", null), ("Toutes les pages", "overview", null),
            ("Règles", "rulers", null), ("Grille", "showGrid", null), ("Guides et sécurité", "guides", null),
            ("Zone imprimable", "printable", null), ("Magnétisme", "snap", null), ("Bande de photos", "film", null), ("Inspecteur", "inspector", null),
            ("Comparaison côte à côte", "compareSide", null), ("Comparaison par séparateur", "compareSplit", null), ("Espaces de travail…", "workspacePreset", null));
        Menu("_Photos", ("Bibliothèque", "photos", null), ("Importer…", "import", null), ("Placer la sélection", "place", null),
            ("Nom et répétitions…", "photoInfo", null), ("Rotation", "rotatePhoto", null), ("Favoris", "favorite", null),
            ("Dupliquer", "dupPhoto", null), ("Avancer dans l’ordre", "photoUp", null), ("Reculer dans l’ordre", "photoDown", null),
            ("Supprimer", "removePhoto", null));
        Menu("_Composition", ("Composer", "composer", null), ("Grille intelligente…", "grid", null), ("Bibliothèque de modèles…", "templates", null),
            ("Enregistrer comme modèle…", "saveTemplate", null), ("Subdiviser…", "split", null), ("Ajouter une zone libre…", "addCell", null),
            ("Fusionner les zones", "merge", null), ("Aligner et distribuer…", "align", null), ("Grouper", "group", null),
            ("Dégrouper", "ungroup", null), ("Dupliquer la zone", "dupCell", null), ("Remonter la zone", "frontCell", null),
            ("Descendre la zone", "backCell", null), ("Supprimer la zone", "deleteCell", null),
            ("Paginer", "paginate", null), ("Mode de pagination…", "flow", null), ("Insérer une page vierge", "newPage", null));
        Menu("_Réglages", ("Développer la photo", "lab", null), ("AUTO NATURAL", "autoNatural", null),
            ("AUTO sur une sélection…", "autoOptions", null), ("Bibliothèque de LUTs…", "lutLibrary", null),
            ("Simulations argentiques…", "films", null), ("Presets…", "presets", null), ("Courbes…", "curves", null),
            ("Effets créatifs…", "creativeEffects", null), ("Atelier de dessin…", "artwork", null),
            ("Copier le développement…", "copyDev", null), ("Coller le développement…", "pasteDev", null),
            ("Profil ICC d’épreuve…", "proof", null), ("Placement…", "placement", null), ("Cadre et masque…", "frame", null),
            ("Copier le placement", "copyPlacement", null), ("Coller le placement", "pastePlacement", null),
            ("Copier le cadre", "copyFrame", null), ("Coller le cadre", "pasteFrame", null));
        Menu("_Impression", ("Préparer l’impression…", "print", "Ctrl+P"), ("Format, marges et repères…", "paper", null),
            ("Exporter les planches…", "export", null));
        Menu("_Extensions", ("Gestionnaire…", "plugins", null), ("Éditeur externe…", "externalEditor", null),
            ("Réimporter la version externe", "externalReturn", null), ("Importer un preset XMP…", "xmp", null));
        Menu("_Aide", ("Démarrage et raccourcis", "help", null), ("Diagnostic et journal…", "diagnostic", null),
            ("À propos et crédits", "credits", null));
    }

    private MenuItem Entry(string caption, string action, string? shortcut = null)
    {
        var item = new MenuItem { Header = caption, InputGestureText = shortcut ?? "", Tag = action,
            Foreground = (Brush)FindResource("Text") };
        if (action != "recent") item.Click += ActionClick;
        return item;
    }

    private ContextMenu MenuOf(params (string Caption, string Action)[] actions)
    {
        var menu = new ContextMenu();
        foreach (var (caption, action) in actions) menu.Items.Add(Entry(caption, action));
        return menu;
    }

    private void BuildShortcuts()
    {
        PreviewKeyDown += async (_, e) =>
        {
            var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            var text = Keyboard.FocusedElement is TextBox;
            var action = (e.Key, ctrl) switch
            {
                (Key.N, true) => "new", (Key.O, true) => "open", (Key.S, true) => shift ? "saveAs" : "save",
                (Key.I, true) => "import", (Key.P, true) => "print", (Key.Z, true) when !text => shift ? "redo" : "undo",
                (Key.Y, true) when !text => "redo", (Key.C, true) when !text => "copyCell",
                (Key.X, true) when !text && !_inLab && !_inPrint && !_showPhotos => "cutCell",
                (Key.D, true) when !text => "duplicate",
                (Key.V, true) when !text => "paste", (Key.A, true) when !text => "all",
                (Key.Delete, false) when !text => _showPhotos ? "removePhoto" : "clearPhoto",
                (Key.Escape, false) => "none", (Key.F11, false) => "fullscreen",
                (Key.PageUp, false) when !text => _inPrint ? "printPrev" : "prev",
                (Key.PageDown, false) when !text => _inPrint ? "printNext" : "next",
                _ => null
            };
            if (action is not null) { e.Handled = true; await RunAsync(() => Act(action)); }
        };
    }

    private async void ActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string action } item)
        {
            if (action is "undo" or "redo" && item is Button { Command: not null }) return;
            if (action == "pageMenu")
            {
                var menu = MenuOf(("Dupliquer la page", "dupPage"), ("Déplacer à gauche", "movePageLeft"),
                    ("Déplacer à droite", "movePageRight"), ("Supprimer la page", "deletePage"),
                    ("Mode de pagination…", "flow"), ("Toutes les pages", "overview"));
                menu.PlacementTarget = item;
                menu.IsOpen = true;
                return;
            }
            await RunAsync(() => Act(action));
        }
    }

    private async Task Act(string action)
    {
        CommitDraft();
        if (await PrintAction(action)) return;
        if (await LabAction(action)) return;
        switch (action)
        {
            case "new": case "close":
                if (await CanLeave()) { ClearRecovery(); ResetPrintSession(); _vm.Open(Project.New(), null, _prefs.HistoryDepth); Notice("Nouveau projet"); }
                break;
            case "open":
                var file = OpenFile("Projet CADRA|*.cadra");
                if (file is not null) await OpenPath(file);
                break;
            case "save": await Save(false, false, _vm.Portable); break;
            case "saveAs": await Save(true, false, _vm.Portable); break;
            case "copy": await Save(true, true, _vm.Portable); break;
            case "portable": await Save(true, true, true); break;
            case "exit": Close(); break;
            case "import":
                var picker = new OpenFileDialog { Multiselect = true, InitialDirectory = InitialFolder, Filter = "Photos|" +
                    string.Join(';', Imaging.Extensions.Select(x => "*" + x)) + "|Tous les fichiers|*.*" };
                if (picker.ShowDialog(this) == true) await Import(picker.FileNames);
                break;
            case "importFolder":
                var folder = new OpenFolderDialog { Title = "Importer un dossier de photos", InitialDirectory = InitialFolder };
                if (folder.ShowDialog(this) == true) await Import(Expand([folder.FolderName]));
                break;
            case "paste": await Paste(); break;
            case "relink": await Relink(); break;
            case "export": await Export(); break;
            case "undo": if (_vm.Undo.CanExecute(null)) _vm.Undo.Execute(null); break;
            case "redo": if (_vm.Redo.CanExecute(null)) _vm.Redo.Execute(null); break;
            case "copyCell": CopyCell(); break;
            case "cutCell":
                if (_vm.Cells.Count != 1) throw new InvalidOperationException("Sélectionnez une seule zone à couper.");
                if (Locked(_vm.Page, Chosen())) throw new InvalidOperationException("Cette zone est verrouillée.");
                CopyCell(); DeleteCells(); break;
            case "duplicate": if (_showPhotos) DuplicatePhotos(); else DuplicateCell(); break;
            case "all":
                if (_showPhotos) PhotoWall.SelectAll();
                else { _vm.Cells.UnionWith(Geometry.Cells(_vm.Page).Select(x => x.Id)); _panel = "Zone"; Refresh(); }
                break;
            case "none": _vm.Cells.Clear(); _selected.Clear(); RefreshPhotos(true); Refresh(); break;
            case "preferences": SettingsDialog(); break;
            case "workspacePreset": WorkspaceProfiles(); break;
            case "photos": _inPrint = _inLab = _fromPrint = false; _showPhotos = true; _panel = "Photo"; Refresh(); break;
            case "composer": _inPrint = _inLab = _fromPrint = false; _showPhotos = false; _panel = "Page"; Refresh(); break;
            case "panelPage": _inLab = false; _showPhotos = false; _panel = "Page"; Refresh(); break;
            case "panelCell": _inLab = false; _showPhotos = false; _panel = "Zone"; Refresh(); break;
            case "panelPhoto": _panel = "Photo"; Refresh(); break;
            case "fit": Sheet.Zoom = 1; Sheet.Pan = new(); Refresh(); break;
            case "zoomIn": Sheet.Zoom = Math.Min(8, Sheet.Zoom * 1.2); Refresh(); break;
            case "zoomOut": Sheet.Zoom = Math.Max(.25, Sheet.Zoom / 1.2); Refresh(); break;
            case "fullscreen":
                WindowStyle = WindowStyle == WindowStyle.None ? WindowStyle.SingleBorderWindow : WindowStyle.None;
                WindowState = WindowStyle == WindowStyle.None ? WindowState.Maximized : WindowState.Normal;
                break;
            case "clean": ChangeView(v => v with { Clean = !v.Clean }); break;
            case "overview": _showPhotos = false; ChangeView(v => v with { MultiPage = !v.MultiPage }); break;
            case "rulers": ChangeView(v => v with { Rulers = !v.Rulers }); break;
            case "showGrid": ChangeView(v => v with { Grid = !v.Grid }); break;
            case "guides": ChangeView(v => v with { Guides = !v.Guides }); break;
            case "printable": ChangeView(v => v with { Printable = !v.Printable }); break;
            case "snap": ChangeView(v => v with { Snap = !v.Snap }); break;
            case "film": SetFilm(!_prefs.Film); break;
            case "inspector": SetInspector(!_prefs.Inspector); break;
            case "prev": _vm.SelectPage(_vm.Index - 1); break;
            case "next": _vm.SelectPage(_vm.Index + 1); break;
            case "newPage": InsertPage(Cadra.Core.Page.Create(Cadra.Core.Template.Blank) with { Paper = _vm.Page.Paper }); break;
            case "dupPage": DuplicatePage(); break;
            case "deletePage": DeletePage(); break;
            case "movePageLeft": MovePage(-1); break;
            case "movePageRight": MovePage(1); break;
            case "grid": GridDialog(); break;
            case "templates": TemplateDialog(); break;
            case "saveTemplate": SaveTemplate(); break;
            case "paginate": Paginate(); break;
            case "flow": FlowDialog(); break;
            case "paper": PaperDialog(); break;
            case "split": SplitDialog(); break;
            case "addCell": BoundsDialog(true); break;
            case "bounds": BoundsDialog(false); break;
            case "merge": Merge(); break;
            case "align": AlignDialog(); break;
            case "group": EditRegions(r => r with { Group = Guid.NewGuid().ToString("N") }, group: true); break;
            case "ungroup": EditRegions(r => r with { Group = null }); break;
            case "lockCell": EditRegions(r => r with { Locked = !r.Locked }, allowLocked: true); break;
            case "dupCell": DuplicateCell(); break;
            case "frontCell": ReorderCell(1); break;
            case "backCell": ReorderCell(-1); break;
            case "deleteCell": DeleteCells(); break;
            case "frame": FrameDialog(); break;
            case "placement": PlacementDialog(); break;
            case "copyPlacement": _placementClipboard = _vm.Page.Placements.GetValueOrDefault(Chosen().Id) ?? new(); Notice("Placement copié"); break;
            case "pastePlacement":
                if (_placementClipboard is { } p) EditPlacements(old => p with { PhotoId = old.PhotoId, Locked = old.Locked, Development = old.Development });
                break;
            case "copyFrame": _frameClipboard = Chosen().Style; Notice("Cadre copié"); break;
            case "pasteFrame": if (_frameClipboard is { } style) EditRegions(r => r with { Style = style }); break;
            case "clearPhoto": EditPlacements(p => p with { PhotoId = null }); break;
            case "place": Put(_vm.Cells.Count == 1 ? _vm.Cells.Single() : null, SelectedPhotos().Select(p => p.Id).ToArray()); break;
            case "photoInfo": PhotoDialog(); break;
            case "rotatePhoto": EditPhotos(p => p with { Turns = (p.Turns + 1) % 4 }); break;
            case "favorite": EditPhotos(p => p with { Favorite = !p.Favorite }); break;
            case "dupPhoto": DuplicatePhotos(); break;
            case "removePhoto": RemovePhotos(); break;
            case "photoUp": ReorderPhotos(-1); break;
            case "photoDown": ReorderPhotos(1); break;
            case "help": Help(); break;
            case "diagnostic": Diagnostic(); break;
            case "credits": Credits(); break;
        }
    }

    private void Safely(Action action)
    {
        try { action(); } catch (Exception e) when (e is not OutOfMemoryException) { Error(e); }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        try { await action(); } catch (Exception e) when (e is not OutOfMemoryException) { Error(e); }
    }

    private async Task<T> Work<T>(string text, Func<T> action)
    {
        _busy = true;
        IsEnabled = false;
        Notice(text);
        try { return await Task.Run(action); }
        finally { IsEnabled = true; _busy = false; }
    }

    private void Error(Exception e)
    {
        WriteDiagnostic(e);
        var message = e is NotSupportedException ? "Codec ou format non pris en charge. " + e.Message : e.Message;
        Notice(message);
        MessageBox.Show(this, message, "CADRA", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Notice(string message) => Status.Text = message;
    private bool Confirm(string question) => MessageBox.Show(this, question, "CADRA", MessageBoxButton.YesNo,
        MessageBoxImage.Question) == MessageBoxResult.Yes;
    private string? OpenFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, InitialDirectory = InitialFolder };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? SaveFile(string filter, string fileName)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = fileName, AddExtension = true, InitialDirectory = InitialFolder };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void Refresh()
    {
        if (Inspector is null) return;
        _sync = true;
        UndoButton.IsEnabled = _vm.History.CanUndo || _draft is not null;
        RedoButton.IsEnabled = _vm.History.CanRedo && _draft is null;
        Title = $"CADRA — {AppTitle}{(_vm.Dirty ? " *" : "")}";
        ComposeWorkspace.Visibility = _showPhotos || _inLab || _inPrint ? Visibility.Collapsed : Visibility.Visible;
        LabWorkspace.Visibility = _inLab ? Visibility.Visible : Visibility.Collapsed;
        PrintWorkspace.Visibility = _inPrint ? Visibility.Visible : Visibility.Collapsed;
        PrintTab.BorderBrush = (Brush)FindResource(_inPrint ? "Muted" : "Line");
        ReturnToPrint.Visibility = _fromPrint && _inLab ? Visibility.Visible : Visibility.Collapsed;
        DevelopTab.BorderBrush = (Brush)FindResource(_inLab ? "Muted" : "Line");
        PhotoWorkspace.Visibility = _showPhotos && !_inLab && !_inPrint ? Visibility.Visible : Visibility.Collapsed;
        EmptyLibrary.Visibility = _showPhotos && !_inLab && !_inPrint && _vm.Project.Photos.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        ComposeTab.BorderBrush = (Brush)FindResource(_showPhotos || _inLab || _inPrint ? "Line" : "Muted");
        PhotosTab.BorderBrush = (Brush)FindResource(_showPhotos && !_inLab ? "Muted" : "Line");
        if (PageChoice.Items.Count != _vm.Project.Pages.Length)
            PageChoice.ItemsSource = Enumerable.Range(1, _vm.Project.Pages.Length).Select(i => $"Page {i}").ToArray();
        PageChoice.SelectedIndex = _vm.Index;
        ZoomButton.Content = Sheet.Zoom == 1 ? "Ajuster" : $"{Sheet.Zoom * 100:0} %";
        var used = _vm.Project.Pages.SelectMany(p => p.Placements.Values).Where(p => p.PhotoId.HasValue)
            .Select(p => p.PhotoId!.Value).Distinct().Count();
        var paper = _vm.Page.Paper;
        Metrics.Text = $"{paper.Width:0.##} × {paper.Height:0.##} mm    ·    {used} placée(s)    ·    {_vm.Photos.Count - used} non placée(s)";
        RefreshPhotos();
        RefreshInspector();
        Sheet.InvalidateVisual();
        RefreshLabPreview();
        RefreshPrintPreview();
        _sync = false;
        UpdateRecent();
    }

    private void ChangePage(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync && PageChoice.SelectedIndex >= 0) _vm.SelectPage(PageChoice.SelectedIndex);
    }

    private void ChangeView(Func<ViewOptions, ViewOptions> change)
    {
        Sheet.View = change(Sheet.View);
        _prefs = _prefs with { View = Sheet.View };
        Refresh();
    }

    private void SetInspector(bool value)
    {
        if (!value && InspectorColumn.ActualWidth > 100) _prefs = _prefs with { InspectorWidth = InspectorColumn.ActualWidth };
        _prefs = _prefs with { Inspector = value };
        InspectorBorder.Visibility = InspectorSplitter.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        InspectorColumn.Width = new(value ? _prefs.InspectorWidth : 0);
        InspectorGutter.Width = new(value ? 4 : 0);
    }

    private void SetFilm(bool value)
    {
        if (!value && FilmRow.ActualHeight > 40) _prefs = _prefs with { FilmHeight = FilmRow.ActualHeight };
        _prefs = _prefs with { Film = value };
        FilmBorder.Visibility = FilmSplitter.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        FilmRow.Height = new(value ? _prefs.FilmHeight : 0);
        FilmGutter.Height = new(value ? 4 : 0);
    }
}
