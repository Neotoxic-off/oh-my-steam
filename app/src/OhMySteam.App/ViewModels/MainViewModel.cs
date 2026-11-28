using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OhMySteam.Core.Install;

namespace OhMySteam.App.ViewModels;

/// <summary>Drives the installer/manager window: detect Steam, install or restore the loader.</summary>
/// <remarks>Thin view glue over <see cref="SteamInstaller"/>, which carries the tested behaviour.</remarks>
public partial class MainViewModel : ObservableObject
{
    private readonly SteamInstaller _installer;
    private readonly string _loaderSourcePath;
    private readonly bool _isElevated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(CanRestore))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial InstallState? State { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    public MainViewModel(SteamInstaller installer, string loaderSourcePath, bool isElevated)
    {
        ArgumentNullException.ThrowIfNull(installer);
        _installer = installer;
        _loaderSourcePath = loaderSourcePath;
        _isElevated = isElevated;
        Status = "Ready.";
        Refresh();
    }

    /// <summary>Install is possible when Steam is present, nothing conflicts and we are not elevated.</summary>
    public bool CanInstall =>
        State is { SteamFound: true, HasConflict: false, LoaderInstalled: false } && !_isElevated;

    /// <summary>Restore is possible when the loader is installed.</summary>
    public bool CanRestore => State is { LoaderInstalled: true };

    [RelayCommand]
    private void Refresh()
    {
        State = _installer.Detect();
        Status = State switch
        {
            { SteamFound: false } => "Steam was not found.",
            { HasConflict: true } => $"Another Steam mod is installed: {string.Join(", ", State.Conflicts)}.",
            { LoaderInstalled: true } => "oh-my-steam is installed.",
            _ when _isElevated => "Restart without administrator to install.",
            _ => "Ready to install.",
        };
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private void Install()
    {
        try
        {
            _installer.Install(_loaderSourcePath, _isElevated);
            Status = "Installed. Restart Steam once to apply.";
        }
        catch (InvalidOperationException exception)
        {
            Status = exception.Message;
        }

        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private void Restore()
    {
        _installer.RestoreStock();
        Status = "Restored stock Steam. Restart Steam to finish.";
        Refresh();
    }
}
