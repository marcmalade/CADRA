using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cadra;

public partial class MainWindow
{
    private readonly DispatcherTimer _helpTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private ManualReader? _manual;
    private MenuItem? _contextHelpMenu;

    private void InitHelp()
    {
        _helpTimer.Tick += (_, _) => RefreshHint();
        Closed += (_, _) => _helpTimer.Stop();
        UpdateHelpMode();
    }

    private void ShowManual(bool english, string? chapter = null)
    {
        _manual ??= new(this, () => _manual = null);
        _manual.Show(english, chapter);
    }

    private void ToggleContextHelp()
    {
        _prefs = _prefs with { ContextHelp = !_prefs.ContextHelp };
        UpdateHelpMode();
        PersistSettings();
    }

    private void UpdateHelpMode()
    {
        var active = _prefs.ContextHelp;
        HelpStrip.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        HelpToggle.BorderBrush = active ? new SolidColorBrush(Color.FromRgb(111, 204, 221)) : (Brush)FindResource("Line");
        if (_contextHelpMenu is not null)
        {
            _contextHelpMenu.IsChecked = active;
            _contextHelpMenu.Header = active ? "Aide contextuelle  ✓" : "Aide contextuelle  ?";
        }
        if (active) { RefreshHint(); _helpTimer.Start(); }
        else _helpTimer.Stop();
    }

    private void RefreshHint()
    {
        var hint = ContextHelp.Describe(Mouse.DirectlyOver as DependencyObject);
        HelpHintTitle.Text = hint is { Title.Length: > 0 } item ? item.Title : "Aide contextuelle";
        HelpHintText.Text = hint?.Description ?? "Survole une commande, un champ ou un menu pour lire son rôle.";
    }
}
