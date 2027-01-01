using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Lab;
using Cadra.Output;

namespace Cadra;

public partial class MainWindow
{
    private sealed record PrintSettings(string? Queue, PrintTicket? Ticket, PrintMedia Media, string Pages,
        PrintSize Size = PrintSize.Exact, bool Center = false, int Dpi = 300, bool Marks = true, bool Proof = false,
        bool RotateLandscape = false)
    {
        public PrintPlan Plan(Project project, Cadra.Core.Page page, PrintCalibration? calibration) =>
            PrintPlan.Create(project, page, Media, Size, Center, calibration, Dpi, Marks, RotateLandscape);
    }
    private sealed record PrintTile(int Index, BitmapSource Image, string Label);

    private PrintSettings? _printing;
    private bool _inPrint, _fromPrint, _printActual, _printOverview;
    private double _printZoom = 1;
    private PrintPlan? _printPlan;
    private CancellationTokenSource? _printPreviewCancel;
    private (Project Project, int Index, PrintSettings Settings, bool Guides, string? Proof, string? Display, bool Overview)? _printPreviewKey;

    private async Task<bool> PrintAction(string action)
    {
        switch (action)
        {
            case "print": OpenPrintPreview(); break;
            case "printSetup": PrintSetup(); break;
            case "printRotate": TogglePortraitPrint(); break;
            case "printSend": await SendPrint(); break;
            case "printCalibrate": PrintCalibrationDialog(); break;
            case "printJobs": PrintJobs(); break;
            case "printCrop":
                if (_vm.Cells.Count == 0) throw new InvalidOperationException("Sélectionnez une photo dans l’aperçu.");
                PlacementDialog();
                break;
            case "printPrev": NavigatePrint(_vm.Index - 1); break;
            case "printNext": NavigatePrint(_vm.Index + 1); break;
            case "printOverview": _printOverview = !_printOverview; RefreshPrintPreview(); break;
            case "printFit": _printActual = false; _printZoom = 1; ResizePrintPreview(); break;
            case "printZoomIn": _printActual = false; _printZoom = Math.Min(5, _printZoom * 1.25); ResizePrintPreview(); break;
            case "printZoomOut": _printActual = false; _printZoom = Math.Max(.25, _printZoom / 1.25); ResizePrintPreview(); break;
            case "printActual": _printActual = true; ResizePrintPreview(); break;
            default: return false;
        }
        return true;
    }

    private void OpenPrintPreview()
    {
        var paper = _vm.Page.Paper;
        if (_printing is null)
        {
            var pages = (_vm.Index + 1).ToString();
            var dpi = Math.Clamp(_prefs.PrintDpi, 72, 600);
            _printing = new(null, null, PrintMedia.Reference(paper), pages, Dpi: dpi);
            try
            {
                using var server = new LocalPrintServer();
                using var queue = _prefs.DefaultPrinter is { Length: > 0 } name ? server.GetPrintQueue(name) : server.DefaultPrintQueue;
                if (queue is not null)
                {
                    var ticket = PrinterGeometry.ForPaper(queue, paper);
                    _printing = new(queue.FullName, ticket, PrinterGeometry.Media(queue, ticket, paper), pages, Dpi: dpi);
                }
            }
            catch (Exception e) when (e is PrintSystemException or IOException or InvalidOperationException)
            {
                Notice("Imprimante indisponible · " + e.Message);
            }
        }
        _showPhotos = _inLab = false;
        _inPrint = true;
        Refresh();
    }

    private void ResetPrintSession()
    {
        _fromPrint = _inPrint = _printOverview = false;
        _printing = null;
        _printPlan = null;
        _printPreviewCancel?.Cancel();
        _printPreviewKey = null;
    }

    private void TogglePortraitPrint()
    {
        if (!_inPrint || _printing is not { } settings) return;
        if (settings.RotateLandscape)
            _printing = settings with { RotateLandscape = false };
        else
        {
            var paper = PortraitPaper(settings.Media.Paper);
            var media = settings.Media with { Paper = paper };
            var ticket = settings.Ticket;
            if (settings.Queue is { } name && ticket is not null)
            {
                using var server = new LocalPrintServer();
                using var queue = server.GetPrintQueue(name);
                if (ticket.PageOrientation != PageOrientation.Portrait)
                    ticket = queue.MergeAndValidatePrintTicket(ticket, new PrintTicket { PageOrientation = PageOrientation.Portrait }).ValidatedPrintTicket;
                media = PrinterGeometry.Media(queue, ticket, paper);
                if (!media.DriverMeasured && !settings.Media.DriverMeasured) media = media with { Margins = settings.Media.Margins };
                if (!IsPortraitPrint(media, ticket))
                    throw new InvalidOperationException("Le pilote ne confirme pas l’orientation portrait pour ce papier.");
            }
            if (!media.Printable.Valid) throw new InvalidOperationException("Les marges laissent une surface imprimable vide.");
            _printing = settings with { Ticket = ticket, Media = media, RotateLandscape = true };
        }
        RefreshPrintPreview();
    }

    private static Paper PortraitPaper(Paper paper) => paper.Width <= paper.Height ? paper :
        paper with { Width = paper.Height, Height = paper.Width };

    private static bool IsPortraitPrint(PrintMedia media, PrintTicket? ticket) => media.Paper.Width <= media.Paper.Height &&
        ticket?.PageOrientation is not (PageOrientation.Landscape or PageOrientation.ReverseLandscape);

    private void SelectPrintPage(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync && _inPrint && PrintPageChoice.SelectedIndex >= 0)
            NavigatePrint(PrintPageChoice.SelectedIndex);
    }

    private void PrintTileClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int index }) NavigatePrint(index);
    }

    private void NavigatePrint(int index)
    {
        _printOverview = false;
        if (index == _vm.Index || index < 0 || index >= _vm.Project.Pages.Length) RefreshPrintPreview();
        else _vm.SelectPage(index);
    }

    private void PrintGuidesChanged(object sender, RoutedEventArgs e) => RefreshPrintPreview();
    private void SizePrintPreview(object sender, SizeChangedEventArgs e) => ResizePrintPreview();

    private void ResizePrintPreview()
    {
        if (_printing is not { } setup || PrintScroll is null || PrintPreviewImage is null || PrintTiles is null) return;
        var paper = setup.Media.Paper;
        var factor = _printActual
            ? 96 / 25.4 * Math.Clamp(_prefs.ScreenScale, .6, 1.6) / Math.Clamp(_prefs.InterfaceScale, .75, 1.3)
            : Math.Min(Math.Max(1, PrintScroll.ActualWidth - 42) / paper.Width,
                Math.Max(1, PrintScroll.ActualHeight - 42) / paper.Height) * _printZoom;
        PrintPreviewImage.Width = paper.Width * factor;
        PrintPreviewImage.Height = paper.Height * factor;
        PrintTiles.Width = Math.Max(140, PrintScroll.ActualWidth - 38);
    }

    private async void RefreshPrintPreview()
    {
        if (!_inPrint || _printing is not { } settings)
        {
            _printPreviewCancel?.Cancel();
            _printPreviewKey = null;
            return;
        }

        if (PrintPageChoice.Items.Count != _vm.Project.Pages.Length)
            PrintPageChoice.ItemsSource = Enumerable.Range(1, _vm.Project.Pages.Length).Select(n => $"Page {n}").ToArray();
        PrintPageChoice.SelectedIndex = _vm.Index;
        var guide = PrintGuides.IsChecked == true;
        var key = (Project: _vm.Project, Index: _vm.Index, Settings: settings, Guides: guide,
            Proof: settings.Proof ? _proofProfile : null, Display: _displayProfile, Overview: _printOverview);
        if (_printPreviewKey == key) return;
        _printPreviewKey = key;
        _printPreviewCancel?.Cancel();
        using var cancel = new CancellationTokenSource();
        _printPreviewCancel = cancel;
        var token = cancel.Token;
        var project = _vm.Project;
        var page = _vm.Page;
        var calibration = CalibrationFor(settings);
        ResizePrintPreview();
        PrintPreviewImage.Source = null;
        PrintTiles.ItemsSource = null;
        PrintTiles.Visibility = key.Overview ? Visibility.Visible : Visibility.Collapsed;
        PrintPreviewImage.Visibility = PrintZoomControls.Visibility = key.Overview ? Visibility.Collapsed : Visibility.Visible;
        PrintOverviewButton.Content = key.Overview ? "Vue page" : "Toutes les pages";
        PrintRotateButton.Content = settings.RotateLandscape ? "Pivoter à 90° · papier portrait ✓" : "Pivoter à 90° · papier portrait";
        _printPlan = null;
        PrintSummary.Text = $"{settings.Queue ?? "Aucune imprimante sélectionnée"}\n" +
            $"{settings.Media.Paper.Width:0.##} × {settings.Media.Paper.Height:0.##} mm · {settings.Ticket?.PageMediaType?.ToString() ?? "Support du pilote"}\n" +
            $"Pages {settings.Pages} · {settings.Ticket?.CopyCount ?? 1} copie(s)";
        PrintWarnings.Text = "Calcul de l’aperçu…";
        try
        {
            if (key.Overview)
            {
                var tiles = await Task.Run(() => project.Pages.Select((sheet, index) =>
                {
                    token.ThrowIfCancellationRequested();
                    var plan = settings.Plan(project, sheet, calibration);
                    var dpi = (int)Math.Clamp(220 * 25.4 / Math.Max(plan.Media.Paper.Width, plan.Media.Paper.Height), 8, 44);
                    using var raster = plan.Render(project, dpi, preview: true, guides: guide, token);
                    var warning = plan.Crops || plan.Missing > 0 ? " · À vérifier" : "";
                    return new PrintTile(index, ColorPreview(Imaging.Wpf(raster, dpi)), $"Page {index + 1}{warning}");
                }).ToArray(), token);
                if (token.IsCancellationRequested) return;
                PrintTiles.ItemsSource = tiles;
                PrintWarnings.Text = $"{tiles.Length} page(s) · Cliquez sur une page pour l’ouvrir.";
                return;
            }
            var result = await Task.Run(() =>
            {
                var plan = settings.Plan(project, page, calibration);
                var dpi = (int)Math.Clamp(1400 * 25.4 / Math.Max(plan.Media.Paper.Width, plan.Media.Paper.Height), 20, 155);
                using var raster = plan.Render(project, dpi, preview: true, guides: guide, token);
                var pixels = ColorPreview(Imaging.Wpf(raster, dpi));
                return (plan, pixels);
            }, token);
            if (token.IsCancellationRequested) return;
            _printPlan = result.plan;
            PrintPreviewImage.Source = result.pixels;
            PrintWarnings.Text = PrintDetails(result.plan, key.Proof is not null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) PrintWarnings.Text = "Aperçu indisponible · " + ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_printPreviewCancel, cancel)) _printPreviewCancel = null;
        }
        BitmapSource ColorPreview(BitmapSource pixels)
        {
            if (key.Proof is { } profile) pixels = Profiles.Proof(pixels, profile);
            return key.Display is { } display ? Profiles.Display(pixels, display) : pixels;
        }
    }

    private static string PrintDetails(PrintPlan plan, bool proof)
    {
        var printable = plan.Media.Printable;
        var text = new List<string>
        {
            $"Zone imprimable {printable.W:0.##} × {printable.H:0.##} mm",
            $"Échelle {plan.ScaleX:P1} × {plan.ScaleY:P1}",
        };
        if (plan.Rotated) text.Insert(0, "Page paysage pivotée de 90° sur papier portrait.");
        if (!plan.Media.DriverMeasured) text.Add("Zone de référence. Le pilote n’a pas confirmé les marges.");
        if (plan.Outside > 0) text.Add($"{plan.Outside} cadre(s) seront rognés.");
        if (plan.CutsOutside > 0) text.Add($"{plan.CutsOutside} trait(s) de coupe hors zone.");
        if (plan.Missing > 0) text.Add($"{plan.Missing} photo(s) manquante(s).");
        if (plan.LowResolution > 0) text.Add($"{plan.LowResolution} photo(s) à faible résolution effective.");
        if (proof) text.Add("Épreuve ICC active à l’écran. Gestion des couleurs du tirage confiée au pilote.");
        return string.Join("\n", text);
    }

    private void EditPrintPhoto(object sender, MouseButtonEventArgs e)
    {
        if (_printPlan is not { } plan || PrintPreviewImage.ActualWidth <= 0) return;
        var cursor = e.GetPosition(PrintPreviewImage);
        var cell = plan.PhotoAt(_vm.Project, cursor.X / PrintPreviewImage.ActualWidth * plan.Media.Paper.Width,
            cursor.Y / PrintPreviewImage.ActualHeight * plan.Media.Paper.Height);
        if (cell is null) return;
        _vm.Cells.Clear();
        _vm.Cells.Add(cell.Id);
        if (e.ClickCount == 2) Safely(() => OpenDevelopment(true));
        else Notice("Photo sélectionnée · Double-cliquez pour la développer");
        e.Handled = true;
    }

    private PrintCalibration? CalibrationFor(PrintSettings settings) =>
        _prefs.Calibrations?.GetValueOrDefault(CalibrationKey(settings));

    private static string CalibrationKey(PrintSettings settings) => FormattableString.Invariant(
        $"{settings.Queue}|{settings.Media.Paper.Width:0.##}×{settings.Media.Paper.Height:0.##}");
}
