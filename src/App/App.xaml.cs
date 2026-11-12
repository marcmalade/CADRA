using System.IO;
using System.Windows;

namespace Cadra;

public partial class App : Application
{
    internal static string ProfilePath { get; } = Environment.GetEnvironmentVariable("CADRA_DATA") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Seventh Moon Labs", "CADRA");

    private FileStream? _profileLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--cadra-filter-v1")
        {
            Shutdown(Cadra.Lab.ExtensionRunner.Worker(e.Args));
            return;
        }
        try
        {
            Directory.CreateDirectory(ProfilePath);
            _profileLock = new FileStream(Path.Combine(ProfilePath, "session.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            MessageBox.Show("Ce profil est déjà ouvert ou son dossier de données est inaccessible.", "CADRA",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(1);
            return;
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show("Le dossier de données de CADRA est inaccessible.", "CADRA",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _profileLock?.Dispose();
        base.OnExit(e);
    }
}
