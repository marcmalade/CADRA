using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cadra.Core;
using Cadra.Output;
using SkiaSharp;

namespace Cadra;

public partial class MainWindow
{
    private async Task SendPrint()
    {
        if (_printing is not { Queue: { } name, Ticket: { } ticket } settings)
            throw new InvalidOperationException("Sélectionnez une imprimante avant d’envoyer le travail.");
        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(name);
        queue.Refresh();
        if (ticket.PageScalingFactor is not (null or 100) || ticket.PagesPerSheet is > 1)
            throw new InvalidOperationException("Réglez le pilote à 100 % et une page par feuille pour respecter le format CADRA.");
        if (queue.IsOffline || queue.IsNotAvailable)
            throw new InvalidOperationException("L’imprimante est hors connexion. Vérifiez la file Windows.");
        var media = PrinterGeometry.Media(queue, ticket, settings.Media.Paper);
        if (media.DriverMeasured && media != settings.Media)
        {
            _printing = settings with { Media = media };
            RefreshPrintPreview();
            throw new InvalidOperationException("La zone déclarée par le pilote a changé. Vérifiez le nouvel aperçu.");
        }

        var snapshot = _vm.Project;
        var pages = PageExport.Range(settings.Pages, snapshot.Pages.Length);
        var calibration = CalibrationFor(settings);
        var plans = pages.Select(i => settings.Plan(snapshot, snapshot.Pages[i], calibration)).ToArray();
        if (plans.Any(p => p.Missing != 0)) throw new InvalidOperationException("Relocalisez les photos manquantes avant d’imprimer.");
        var cropped = pages.Zip(plans).Where(pair => pair.Second.Crops).Select(pair => pair.First + 1).ToArray();
        var message = $"Envoyer {plans.Length} page(s), {ticket.CopyCount ?? 1} copie(s) à {name} ?\n" +
            $"{settings.Media.Paper.Width:0.##} × {settings.Media.Paper.Height:0.##} mm · " +
            $"{settings.Dpi} DPI de rendu · échelle {plans.Min(p => p.Scale):P1} à {plans.Max(p => p.Scale):P1}";
        var rotated = plans.Count(p => p.Rotated);
        if (rotated != 0) message += $"\n{rotated} page(s) paysage pivotée(s) à 90° sur papier portrait.";
        if (!settings.Media.DriverMeasured) message += "\nLe pilote n’a pas confirmé les marges de référence.";
        if (cropped.Length != 0) message += "\nRognage sur les pages " + string.Join(", ", cropped) + ".";
        var low = plans.Sum(p => p.LowResolution);
        if (low != 0) message += $"\n{low} photo(s) à faible résolution effective.";
        if (!Confirm(message)) return;

        var job = Path.Combine(_data, "print-spool", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(job);
        var files = pages.Select(i => Path.Combine(job, $"page-{i + 1}.png")).ToArray();
        try
        {
            if (!await OutputWork("Préparation du tirage", plans.Length, (cancel, progress) =>
            {
                for (var i = 0; i < plans.Length; i++)
                {
                    using var bitmap = plans[i].Render(snapshot, settings.Dpi, preview: false, guides: false, cancel);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(Imaging.Wpf(bitmap, settings.Dpi)));
                    ProjectStore.Atomic(files[i], encoder.Save);
                    cancel.ThrowIfCancellationRequested();
                    progress.Report(i + 1);
                }
            })) return;
            var paginator = new PrintPages(files, new Size(settings.Media.Paper.Width * 96 / 25.4, settings.Media.Paper.Height * 96 / 25.4));
            var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };
            dialog.PrintDocument(paginator, $"CADRA — {AppTitle} — {DateTime.Now:HH:mm:ss}");
            Notice("Travail transmis à la file Windows");
        }
        finally
        {
            foreach (var file in files)
                if (File.Exists(file)) File.Delete(file);
            Directory.Delete(job);
        }
    }

    public sealed class PrintPages(string[] files, Size size) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;
        public override int PageCount => files.Length;
        public override Size PageSize { get; set; } = size;
        public override IDocumentPaginatorSource Source => null!;

        public override DocumentPage GetPage(int pageNumber)
        {
            if (pageNumber < 0 || pageNumber >= files.Length) return DocumentPage.Missing;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(files[pageNumber]);
            bitmap.EndInit();
            bitmap.Freeze();
            var bounds = new Rect(PageSize);
            var visual = new DrawingVisual();
            using (var draw = visual.RenderOpen()) draw.DrawImage(bitmap, bounds);
            return new DocumentPage(visual, PageSize, bounds, bounds);
        }
    }

    private void PrintJobs()
    {
        if (_printing?.Queue is not { } name) throw new InvalidOperationException("Sélectionnez une file d’impression.");
        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(name);
        using var form = new Form(this, "Travaux d’impression CADRA", 610, "Fermer");
        var jobs = new ListBox { MinHeight = 135, MaxHeight = 330 };
        form.Add(jobs);
        var status = new TextBlock { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
        form.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var reload = new Button { Content = "Actualiser" };
        var cancel = new Button { Content = "Annuler le travail sélectionné", Margin = new Thickness(6, 0, 0, 0) };
        actions.Children.Add(reload);
        actions.Children.Add(cancel);
        form.Add(actions);
        reload.Click += (_, _) => Safely(Update);
        cancel.Click += (_, _) => Safely(() =>
        {
            if (jobs.SelectedItem is not DriverChoice<int> selected) return;
            using var job = queue.GetJob(selected.Value);
            if (!job.JobName.StartsWith("CADRA — ", StringComparison.Ordinal))
                throw new InvalidOperationException("Ce numéro désigne maintenant un autre travail Windows.");
            if (Confirm($"Annuler le travail « {job.JobName} » ?")) job.Cancel();
            Update();
        });
        Update();
        form.Show();

        void Update()
        {
            queue.Refresh();
            var items = new List<DriverChoice<int>>();
            foreach (var job in queue.GetPrintJobInfoCollection())
            {
                using (job)
                {
                    if (!job.JobName.StartsWith("CADRA — ", StringComparison.Ordinal)) continue;
                    items.Add(new($"{job.JobName} · {job.JobStatus}", job.JobIdentifier));
                }
            }
            jobs.ItemsSource = items;
            status.Text = $"{queue.FullName} · {queue.QueueStatus}\n{items.Count} travail(aux) CADRA dans la file.";
        }
    }

    private void PrintCalibrationDialog()
    {
        if (_printing is not { Queue: not null } settings) throw new InvalidOperationException("Sélectionnez d’abord une imprimante et un papier.");
        var area = settings.Media.Printable;
        var horizontal = area.W >= 108 ? 100 : area.W >= 58 ? 50 : 10;
        var vertical = area.H >= 108 ? 100 : area.H >= 58 ? 50 : 10;
        if (area.W < 18 || area.H < 18) throw new InvalidOperationException("La surface imprimable est trop petite pour la mire.");
        using var form = new Form(this, "Calibration géométrique", 525, "Enregistrer les mesures");
        form.Text($"Imprimez la mire à 100 % depuis votre lecteur PDF. Mesurez les lignes de {horizontal} mm et {vertical} mm. " +
            "Indiquez les écarts de l’origine du cadre, positifs vers la droite et vers le bas.");
        var make = new Button { Content = "Enregistrer la mire PDF…" };
        form.Add(make);
        make.Click += (_, _) => Safely(() =>
        {
            var picker = new Microsoft.Win32.SaveFileDialog { FileName = "CADRA — Mire géométrique", Filter = "PDF|*.pdf" };
            if (picker.ShowDialog(form.Window) == true) WriteCalibration(picker.FileName, settings.Media, horizontal, vertical);
        });
        var prior = CalibrationFor(settings) ?? new();
        var actualX = form.Number($"Ligne horizontale ({horizontal} mm)", horizontal / prior.ScaleX);
        var actualY = form.Number($"Ligne verticale ({vertical} mm)", vertical / prior.ScaleY);
        var x = area.X + 4;
        var y = area.Y + 4;
        var originX = form.Number($"Écart X depuis {x:0.##} mm", (x - prior.OffsetX) / prior.ScaleX - x);
        var originY = form.Number($"Écart Y depuis {y:0.##} mm", (y - prior.OffsetY) / prior.ScaleY - y);
        var reset = form.Flag("Effacer la correction de ce format", false);
        if (!form.Show()) return;
        var profiles = new Dictionary<string, PrintCalibration>(_prefs.Calibrations ?? new(), StringComparer.OrdinalIgnoreCase);
        var key = CalibrationKey(settings);
        if (reset.IsChecked == true) profiles.Remove(key);
        else profiles[key] = PrintCalibration.Measured(actualX.Value(horizontal * .9, horizontal * 1.1) * 100 / horizontal,
            actualY.Value(vertical * .9, vertical * 1.1) * 100 / vertical, originX.Value(-15, 15), originY.Value(-15, 15), x, y);
        _prefs = _prefs with { Calibrations = profiles };
        PersistSettings();
        _printPreviewKey = null;
        RefreshPrintPreview();
    }

    private static void WriteCalibration(string path, PrintMedia media, int horizontal, int vertical)
    {
        ProjectStore.Atomic(path, stream =>
        {
            using var pdf = SKDocument.CreatePdf(stream) ?? throw new IOException("Impossible de créer la mire.");
            const float pointsPerMm = 72 / 25.4f;
            var canvas = pdf.BeginPage((float)media.Paper.Width * pointsPerMm, (float)media.Paper.Height * pointsPerMm);
            canvas.Scale(pointsPerMm);
            var a = media.Printable;
            using var pen = new SKPaint { IsAntialias = true, Color = SKColors.Black, StrokeWidth = .18f, Style = SKPaintStyle.Stroke };
            var x = (float)a.X + 4;
            var y = (float)a.Y + 4;
            canvas.DrawRect(x, y, (float)a.W - 8, (float)a.H - 8, pen);
            canvas.DrawLine(x, y, x + horizontal, y, pen);
            canvas.DrawLine(x, y, x, y + vertical, pen);
            foreach (var mark in new[] { 0, 10, 50, 100 })
            {
                if (mark <= horizontal) canvas.DrawLine(x + mark, y - 2, x + mark, y + 2, pen);
                if (mark <= vertical) canvas.DrawLine(x - 2, y + mark, x + 2, y + mark, pen);
            }
            using var font = new SKFont(SKTypeface.Default, 2.7f);
            pen.Style = SKPaintStyle.Fill;
            canvas.DrawText($"CADRA · {horizontal} mm × {vertical} mm", x + 4, y + 9, SKTextAlign.Left, font, pen);
            canvas.DrawText("Impression à 100 %", x + 4, y + 14, SKTextAlign.Left, font, pen);
            pdf.EndPage();
            pdf.Close();
        });
    }
}
