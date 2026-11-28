using Microsoft.UI.Xaml;

namespace OhMySteam.App;

/// <summary>Application entry point. Opens the installer/manager window.</summary>
public partial class App : Application
{
    private Window? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
