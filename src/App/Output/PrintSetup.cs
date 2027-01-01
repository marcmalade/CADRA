using System.Printing;
using System.Windows;
using System.Windows.Controls;
using Cadra.Core;
using Cadra.Output;

namespace Cadra;

public partial class MainWindow
{
    private sealed record DriverChoice<T>(string Label, T Value)
    {
        public override string ToString() => Label;
    }

    private void PrintSetup()
    {
        if (_printing is not { } setup) return;
        var paper = setup.RotateLandscape ? PortraitPaper(_vm.Page.Paper) : _vm.Page.Paper;
        using var server = new LocalPrintServer();
        using var queues = server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]);
        var available = queues.Select(q =>
        {
            using (q) return q.FullName;
        }).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        using var form = new Form(this, "Imprimante et papier", 590);
        var queueNames = new[] { "Aperçu sans imprimante" }.Concat(available).ToArray();
        var queue = form.Choice("Imprimante", queueNames, available.Contains(setup.Queue) ? setup.Queue! : queueNames[0]);
        var sizes = form.Choice<DriverChoice<PageMediaSize?>?>("Papier du pilote", [], null);
        var orientation = form.Choice<DriverChoice<PageOrientation?>?>("Orientation du papier", [], null);
        var medium = form.Choice<DriverChoice<PageMediaType?>?>("Type de support", [], null);
        var quality = form.Choice<DriverChoice<OutputQuality?>?>("Qualité du pilote", [], null);
        var color = form.Choice<DriverChoice<OutputColor?>?>("Couleur", [], null);
        var duplex = form.Choice<DriverChoice<Duplexing?>?>("Recto verso du pilote", [], null);
        var copies = form.Number("Copies", setup.Ticket?.CopyCount ?? 1);
        var advanced = new Button { Content = "Options du pilote Windows…", HorizontalAlignment = HorizontalAlignment.Right };
        form.Add(advanced);
        var range = form.Field("Pages à imprimer", setup.Pages);
        range.ToolTip = "Exemple : 1,3-5. Pour un recto verso manuel, préparez les deux séries séparément.";
        var choosePages = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        AddRange("Page active", (_vm.Index + 1).ToString());
        AddRange("Toutes", _vm.Project.Pages.Length == 1 ? "1" : $"1-{_vm.Project.Pages.Length}");
        if (_vm.Project.Pages.Length > 1)
        {
            AddRange("Impaires", string.Join(",", Enumerable.Range(1, _vm.Project.Pages.Length).Where(n => n % 2 == 1)));
            AddRange("Paires", string.Join(",", Enumerable.Range(1, _vm.Project.Pages.Length).Where(n => n % 2 == 0)));
        }
        form.Add(choosePages);
        var modes = new[] { "Taille réelle (100 %)", "Ajuster à la zone imprimable", "Réduire si nécessaire" };
        var scaling = form.Choice("Échelle CADRA", modes, modes[(int)setup.Size]);
        var center = form.Flag("Centrer dans la zone imprimable", setup.Center);
        var marks = form.Flag("Inclure les repères de coupe", setup.Marks);
        var proof = form.Flag("Simuler le profil ICC choisi dans l’aperçu", setup.Proof);
        var dpi = form.Number("Résolution du rendu (DPI)", setup.Dpi);
        var save = form.Flag("Mémoriser cette imprimante comme défaut CADRA", _prefs.DefaultPrinter == setup.Queue && setup.Queue is not null);
        form.Text("Si le pilote ne fournit pas de zone imprimable, CADRA utilise les marges de référence ci-dessous.");
        var left = form.Number("Gauche de référence (mm)", setup.Media.Margins.Left);
        var top = form.Number("Haut de référence (mm)", setup.Media.Margins.Top);
        var right = form.Number("Droite de référence (mm)", setup.Media.Margins.Right);
        var bottom = form.Number("Bas de référence (mm)", setup.Media.Margins.Bottom);
        var driverStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        form.Add(driverStatus);
        PrintTicket? ticket = setup.Ticket;
        var maxCopies = 1;
        queue.SelectionChanged += (_, _) => Safely(() => LoadDriver(false));
        advanced.Click += (_, _) => Safely(() =>
        {
            if (queue.SelectedIndex == 0) return;
            using var active = server.GetPrintQueue((string)queue.SelectedItem);
            var dialog = new PrintDialog { PrintQueue = active, PrintTicket = BuildTicket(active) };
            if (dialog.ShowDialog() != true) return;
            var index = Array.IndexOf(queueNames, dialog.PrintQueue.FullName);
            if (index > 0) queue.SelectedIndex = index;
            ticket = dialog.PrintTicket.Clone();
            LoadDriver(true);
        });
        LoadDriver(true);
        if (!form.Show()) return;

        PageExport.Range(range.Text, _vm.Project.Pages.Length);
        var name = queue.SelectedIndex > 0 ? (string)queue.SelectedItem : null;
        var media = PrintMedia.Reference(paper);
        PrintTicket? validated = null;
        if (name is not null)
        {
            using var active = server.GetPrintQueue(name);
            validated = BuildTicket(active);
            media = PrinterGeometry.Media(active, validated, paper);
            if (sizes.SelectedItem is DriverChoice<PageMediaSize?> { Value: { } requested } &&
                requested.PageMediaSizeName is { } requestedName && validated.PageMediaSize?.PageMediaSizeName != requestedName)
                throw new InvalidOperationException("Le pilote a remplacé le format demandé. Vérifiez les options du pilote.");
            if (medium.SelectedItem is DriverChoice<PageMediaType?> { Value: { } requestedMedium } && validated.PageMediaType != requestedMedium)
                throw new InvalidOperationException("Le pilote a remplacé le support demandé. Vérifiez le couple papier/support.");
        }
        if (!media.DriverMeasured)
            media = media with { Margins = new(left.Value(0, 100), top.Value(0, 100), right.Value(0, 100), bottom.Value(0, 100)) };
        if (!media.Printable.Valid) throw new InvalidOperationException("Les marges de référence ne laissent aucune surface imprimable.");
        _printing = new(name, validated, media, range.Text, (PrintSize)scaling.SelectedIndex, center.IsChecked == true,
            dpi.Int(72, 600), marks.IsChecked == true, proof.IsChecked == true, setup.RotateLandscape && IsPortraitPrint(media, validated));
        if (save.IsChecked == true)
        {
            _prefs = _prefs with { DefaultPrinter = name };
            PersistSettings();
        }
        RefreshPrintPreview();

        void AddRange(string label, string value)
        {
            var button = new Button { Content = label, Margin = new Thickness(4, 2, 0, 2) };
            button.Click += (_, _) => range.Text = value;
            choosePages.Children.Add(button);
        }

        void LoadDriver(bool keepTicket)
        {
            var real = queue.SelectedIndex > 0;
            advanced.IsEnabled = real;
            if (!real)
            {
                ticket = null;
                foreach (var field in new[] { sizes, orientation, medium, quality, color, duplex })
                {
                    field.ItemsSource = null;
                    field.IsEnabled = false;
                }
                copies.Box.IsEnabled = false;
                driverStatus.Text = "Aperçu sur le format de la page active.";
                return;
            }
            using var active = server.GetPrintQueue((string)queue.SelectedItem);
            if (!keepTicket || ticket is null) ticket = PrinterGeometry.ForPaper(active, paper);
            var caps = active.GetPrintCapabilities(ticket);
            maxCopies = Math.Clamp(caps.MaxCopyCount ?? 1, 1, 999);
            copies.Box.IsEnabled = maxCopies > 1;
            copies.Box.Text = Math.Clamp(ticket.CopyCount ?? 1, 1, maxCopies).ToString();
            Populate(sizes, caps.PageMediaSizeCapability.Select(s => new DriverChoice<PageMediaSize?>(
                s.Width is { } w && s.Height is { } h
                    ? $"{s.PageMediaSizeName} · {w * 25.4 / 96:0.#} × {h * 25.4 / 96:0.#} mm" : s.PageMediaSizeName?.ToString() ?? "Format personnalisé", s)),
                s => s?.PageMediaSizeName == ticket.PageMediaSize?.PageMediaSizeName);
            SetChoices(orientation, caps.PageOrientationCapability, ticket.PageOrientation, v => v switch
            {
                PageOrientation.Portrait => "Portrait", PageOrientation.Landscape => "Paysage",
                PageOrientation.ReversePortrait => "Portrait inversé", PageOrientation.ReverseLandscape => "Paysage inversé", _ => v.ToString()
            });
            SetChoices(medium, caps.PageMediaTypeCapability, ticket.PageMediaType, v => v switch
            {
                PageMediaType.Plain => "Papier ordinaire", PageMediaType.PhotographicGlossy => "Photo brillant",
                PageMediaType.PhotographicMatte => "Photo mat", PageMediaType.Photographic => "Papier photo", _ => v.ToString()
            });
            SetChoices(quality, caps.OutputQualityCapability, ticket.OutputQuality, v => v switch
            {
                OutputQuality.Draft => "Brouillon", OutputQuality.Normal => "Normal",
                OutputQuality.High => "Élevée", OutputQuality.Photographic => "Photo", _ => v.ToString()
            });
            SetChoices(color, caps.OutputColorCapability, ticket.OutputColor, v => v switch
            {
                OutputColor.Color => "Couleur", OutputColor.Grayscale => "Niveaux de gris", OutputColor.Monochrome => "Noir et blanc", _ => v.ToString()
            });
            SetChoices(duplex, caps.DuplexingCapability, ticket.Duplexing, v => v switch
            {
                Duplexing.OneSided => "Recto seul", Duplexing.TwoSidedLongEdge => "Bord long",
                Duplexing.TwoSidedShortEdge => "Bord court", _ => v.ToString()
            });
            var preview = PrinterGeometry.Media(active, ticket, paper);
            left.Box.Text = preview.Margins.Left.ToString("0.####");
            top.Box.Text = preview.Margins.Top.ToString("0.####");
            right.Box.Text = preview.Margins.Right.ToString("0.####");
            bottom.Box.Text = preview.Margins.Bottom.ToString("0.####");
            driverStatus.Text = $"Pilote · {active.QueueStatus}";
        }

        PrintTicket BuildTicket(PrintQueue active)
        {
            var current = ticket ?? PrinterGeometry.ForPaper(active, paper);
            var caps = active.GetPrintCapabilities(current);
            var delta = new PrintTicket
            {
                PageMediaSize = (sizes.SelectedItem as DriverChoice<PageMediaSize?>)?.Value,
                PageOrientation = (orientation.SelectedItem as DriverChoice<PageOrientation?>)?.Value,
                PageMediaType = (medium.SelectedItem as DriverChoice<PageMediaType?>)?.Value,
                OutputQuality = (quality.SelectedItem as DriverChoice<OutputQuality?>)?.Value,
                OutputColor = (color.SelectedItem as DriverChoice<OutputColor?>)?.Value,
                Duplexing = (duplex.SelectedItem as DriverChoice<Duplexing?>)?.Value,
                CopyCount = copies.Int(1, maxCopies)
            };
            PrinterGeometry.ExactTicket(delta, caps, active);
            return active.MergeAndValidatePrintTicket(current, delta).ValidatedPrintTicket;
        }
    }

    private static void SetChoices<T>(ComboBox box, IEnumerable<T> entries, T? current, Func<T, string> label) where T : struct, Enum =>
        Populate(box, entries.Where(e => Convert.ToInt32(e) != 0).Distinct().Select(e => new DriverChoice<T?>(label(e), e)), v => v.Equals(current));

    private static void Populate<T>(ComboBox box, IEnumerable<DriverChoice<T>> entries, Predicate<T> selected)
    {
        var options = entries.ToArray();
        var fallback = new DriverChoice<T>("Selon le pilote", default!);
        box.ItemsSource = new[] { fallback }.Concat(options);
        box.SelectedItem = options.FirstOrDefault(e => selected(e.Value)) ?? fallback;
        box.IsEnabled = options.Length > 0;
    }
}
