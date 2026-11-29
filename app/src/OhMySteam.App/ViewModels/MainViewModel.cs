using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OhMySteam.Core.Install;

namespace OhMySteam.App.ViewModels;

/// <summary>How the header's status pill is tinted.</summary>
public enum HookHealth
{
    Good,
    Warning,
    Error,
}

/// <summary>Drives the header: detect Steam, install, repair or restore the loader.</summary>
/// <remarks>Thin view glue over <see cref="SteamInstaller"/>, which carries the tested behaviour.</remarks>
public partial class MainViewModel : ObservableObject
{
    private readonly SteamInstaller _installer;
    private readonly ISteamProcess _steam;
    private readonly string _loaderSourcePath;
    private readonly bool _isElevated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(CanRepair))]
    [NotifyPropertyChangedFor(nameof(CanRestore))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial InstallState? State { get; set; }

    /// <summary>The header pill's text, e.g. "Hook installed · Steam closed".</summary>
    [ObservableProperty]
    public partial string Pill { get; set; }

    [ObservableProperty]
    public partial HookHealth Health { get; set; }

    /// <summary>The outcome of the last action, or a hint about what to do next.</summary>
    [ObservableProperty]
    public partial string Status { get; set; }

    public MainViewModel(SteamInstaller installer, ISteamProcess steam, string loaderSourcePath, bool isElevated)
    {
        ArgumentNullException.ThrowIfNull(installer);
        ArgumentNullException.ThrowIfNull(steam);
        _installer = installer;
        _steam = steam;
        _loaderSourcePath = loaderSourcePath;
        _isElevated = isElevated;
        Pill = string.Empty;
        Status = string.Empty;
        Refresh();
    }

    private bool CanChangeLoader => State is { SteamFound: true, HasConflict: false } && !_isElevated;

    /// <summary>Install is possible when Steam is present, nothing conflicts and we are not elevated.</summary>
    public bool CanInstall => CanChangeLoader && State is { LoaderInstalled: false };

    /// <summary>Repair re-copies an installed loader, e.g. after a Steam update replaced it.</summary>
    public bool CanRepair => CanChangeLoader && State is { LoaderInstalled: true };

    /// <summary>Restore is possible when the loader is installed.</summary>
    public bool CanRestore => State is { LoaderInstalled: true };

    [RelayCommand]
    private void Refresh()
    {
        State = _installer.Detect();
        string steam = _steam.IsRunning() ? "Steam running" : "Steam closed";
        (Pill, Health) = State switch
        {
            { SteamFound: false } => ("Steam not found", HookHealth.Error),
            { HasConflict: true } => ($"Conflict: {string.Join(", ", State.Conflicts)}", HookHealth.Error),
            { LoaderInstalled: true } => ($"Hook installed · {steam}", HookHealth.Good),
            _ => ($"Not installed · {steam}", HookHealth.Warning),
        };
        if (_isElevated && !State.LoaderInstalled)
        {
            Status = "Restart oh-my-steam without administrator rights to install.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private void Install() => CopyLoader("Installed. Restart Steam once to load it.");

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private void Repair() => CopyLoader("Repaired. Restart Steam once to load it.");

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private void Restore()
    {
        try
        {
            _installer.RestoreStock();
            Status = "Restored stock Steam. Restart Steam to finish.";
        }
        catch (IOException exception)
        {
            Status = $"Could not remove the loader (close Steam first): {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            Status = $"Could not remove the loader (close Steam first): {exception.Message}";
        }

        Refresh();
    }

    private void CopyLoader(string success)
    {
        try
        {
            _installer.Install(_loaderSourcePath, _isElevated);
            Status = success;
        }
        catch (InvalidOperationException exception)
        {
            Status = exception.Message;
        }
        catch (IOException exception)
        {
            Status = $"Could not copy the loader (close Steam first): {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            Status = $"Could not copy the loader: {exception.Message}";
        }

        Refresh();
    }
}
