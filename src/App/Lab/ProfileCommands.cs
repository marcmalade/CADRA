using System.IO;
using System.Windows.Interop;
using Cadra.Lab;

namespace Cadra;

public partial class MainWindow
{
    private string? _proofProfile;
    private string? _displayProfile;
    private bool _useDisplayProfile;

    private void RefreshMonitorProfile()
    {
        if (!_useDisplayProfile) return;
        var current = Profiles.MonitorProfile(new WindowInteropHelper(this).Handle);
        if (current == _displayProfile) return;
        _displayProfile = current;
        _lastPreview = null;
        RefreshLabPreview();
    }

    private void ProofDialog()
    {
        using var form = new Form(this, "Profils ICC", 510);
        var choice = form.Choice("Épreuve d’impression", new[] { "Aucune", "Choisir un profil ICC…", "Garder le profil courant" },
            _proofProfile is null ? "Aucune" : "Garder le profil courant");
        if (_proofProfile is not null) form.Text(Path.GetFileName(_proofProfile));
        var useDisplay = form.Flag("Appliquer le profil Windows de cet écran dans Ajuster", _useDisplayProfile);
        var system = Profiles.MonitorProfile(new WindowInteropHelper(this).Handle);
        if (system is not null) form.Text("Écran · " + Path.GetFileName(system));
        form.Text("L’épreuve ICC s’affiche dans Ajuster et peut être activée dans les paramètres de l’aperçu d’impression.");
        if (!form.Show()) return;
        if (choice.SelectedIndex == 0) _proofProfile = null;
        if (choice.SelectedIndex == 1)
        {
            var path = OpenFile("Profils ICC|*.icc;*.icm");
            if (path is not null)
            {
                var model = Profiles.ColorModel(path);
                if (model is not ("RGB " or "CMYK")) throw new NotSupportedException("Utilisez un profil RVB ou CMJN.");
                _proofProfile = path;
            }
        }
        _useDisplayProfile = useDisplay.IsChecked == true;
        _displayProfile = _useDisplayProfile ? system : null;
        _prefs = _prefs with { DisplayIcc = _useDisplayProfile, ProofIcc = _proofProfile };
        PersistSettings();
        _lastPreview = null;
        RefreshLabPreview();
        RefreshPrintPreview();
    }
}
