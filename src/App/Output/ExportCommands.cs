using System.IO;
using System.Windows;
using Cadra.Core;
using Cadra.Output;
using Microsoft.Win32;

namespace Cadra;

public partial class MainWindow
{
    private async Task Export()
    {
        var project = _vm.Project;
        using var form = new Form(this, "Exporter les planches", 520, "Choisir la destination…");
        var format = form.Choice("Format", new[] { "PDF multipage", "PNG", "JPEG", "TIFF" }, "PDF multipage");
        var current = (_vm.Index + 1).ToString();
        var range = form.Field("Pages", project.Pages.Length == 1 ? current : $"1-{project.Pages.Length}");
        range.ToolTip = $"Exemple : 1,3-5 · page active : {current}";
        var dpi = form.Number("Résolution (DPI)", 300);
        var quality = form.Number("Qualité JPEG / PDF", 94);
        var marks = form.Flag("Inclure les repères de coupe du projet", true);
        var background = form.Field("Fond (vide = projet)", "");
        background.ToolTip = "Couleur hexadécimale, par exemple #FFFFFF";
        var profile = form.Field("Profil ICC RVB (images)", "");
        profile.IsReadOnly = true;
        var browse = new System.Windows.Controls.Button { Content = "Profil ICC…", HorizontalAlignment = HorizontalAlignment.Right };
        browse.Click += (_, _) =>
        {
            var picker = new OpenFileDialog { Filter = "Profils ICC|*.icc;*.icm" };
            if (picker.ShowDialog(form.Window) == true) profile.Text = picker.FileName;
        };
        var clear = new System.Windows.Controls.Button { Content = "sRGB", HorizontalAlignment = HorizontalAlignment.Right };
        clear.Click += (_, _) => profile.Clear();
        var colorActions = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right };
        colorActions.Children.Add(browse);
        colorActions.Children.Add(clear);
        form.Add(colorActions);
        format.SelectionChanged += (_, _) => colorActions.IsEnabled = profile.IsEnabled = format.SelectedIndex != 0;
        colorActions.IsEnabled = profile.IsEnabled = false;
        var group = form.Field("Nom du lot d’images", AppTitle);
        group.ToolTip = "Pour plusieurs pages PNG, JPEG ou TIFF, CADRA crée un dossier avec des fichiers numérotés.";
        if (!form.Show()) return;

        var pages = PageExport.Range(range.Text, project.Pages.Length);
        var kind = (SheetFormat)format.SelectedIndex;
        var color = background.Text.Trim();
        if (color.Length != 0 && !System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$"))
            throw new FormatException("Le fond doit être une couleur de la forme #RRGGBB.");
        var options = new SheetExport(kind, dpi.Int(72, 1200), quality.Int(1, 100), marks.IsChecked == true,
            color.Length == 0 ? null : color,
            kind == SheetFormat.Pdf || profile.Text.Length == 0 ? null : profile.Text);
        var extension = PageExport.Extension(kind);
        string? path;
        if (kind == SheetFormat.Pdf || pages.Length == 1)
            path = SaveFile($"{format.SelectedItem}|*.{extension}", pages.Length == 1 ? $"{AppTitle} — Page {pages[0] + 1}" : AppTitle);
        else
        {
            var name = group.Text.Trim();
            if (name.Length == 0 || name is "." or ".." || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new FormatException("Indiquez un nom de dossier de lot valide.");
            var folder = new OpenFolderDialog { Title = "Dossier de destination du lot" };
            path = folder.ShowDialog(this) == true ? Path.Combine(folder.FolderName, name) : null;
        }
        if (path is null) return;
        await OutputWork("Export", pages.Length, (cancel, progress) => PageExport.Save(project, pages, options, path, cancel, progress));
    }

    private async Task<bool> OutputWork(string operation, int count, Action<CancellationToken, IProgress<int>> run)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new Progress<int>(n => Notice($"{operation} · {n} / {count} page(s)"));
        _busy = true;
        CancelImport.Visibility = Visibility.Visible;
        CancelImport.Click += Cancel;
        Notice($"{operation} · préparation");
        try
        {
            await Task.Run(() => run(cancellation.Token, progress));
            Notice($"{operation} · {count} page(s) terminée(s)");
            return true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Notice($"{operation} annulé");
            return false;
        }
        finally
        {
            CancelImport.Click -= Cancel;
            CancelImport.Visibility = Visibility.Collapsed;
            _busy = false;
        }
        void Cancel(object sender, RoutedEventArgs args) => cancellation.Cancel();
    }
}
