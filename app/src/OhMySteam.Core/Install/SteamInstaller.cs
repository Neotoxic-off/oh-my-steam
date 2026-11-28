using System;
using System.Collections.Generic;
using System.IO;

namespace OhMySteam.Core.Install;

/// <summary>
/// Installs and removes the native loader (<c>version.dll</c>) in the Steam directory, and reports
/// what is currently there. It never runs elevated and refuses to overwrite another client mod.
/// </summary>
public sealed class SteamInstaller(IFileSystem fileSystem, ISteamLocator locator)
{
    /// <summary>The file Steam loads as the native loader.</summary>
    public const string LoaderFileName = "version.dll";

    // Proxy DLLs other Steam client mods drop into the Steam directory (Millennium). If one is
    // present, both tools would hook the same process, so we refuse rather than fight it.
    private static readonly string[] ConflictFiles = ["user32.dll", "wsock32.dll"];

    private readonly IFileSystem _fileSystem = fileSystem;
    private readonly ISteamLocator _locator = locator;

    /// <summary>Inspects the Steam directory for Steam, our loader and conflicting mods.</summary>
    public InstallState Detect()
    {
        string? steamDir = _locator.FindSteamDirectory();
        if (steamDir is null)
        {
            return new InstallState(null, false, []);
        }

        bool installed = _fileSystem.FileExists(Path.Combine(steamDir, LoaderFileName));
        List<string> conflicts = [];
        foreach (string file in ConflictFiles)
        {
            if (_fileSystem.FileExists(Path.Combine(steamDir, file)))
            {
                conflicts.Add(file);
            }
        }

        return new InstallState(steamDir, installed, conflicts);
    }

    /// <summary>Copies the loader into the Steam directory.</summary>
    /// <param name="loaderSourcePath">Path to the built <c>version.dll</c> to install.</param>
    /// <param name="isElevated">Whether this process is running as administrator.</param>
    /// <exception cref="InvalidOperationException">Steam is missing, a conflict exists, or the process is elevated.</exception>
    public void Install(string loaderSourcePath, bool isElevated)
    {
        ArgumentException.ThrowIfNullOrEmpty(loaderSourcePath);
        if (isElevated)
        {
            throw new InvalidOperationException(
                "Do not run elevated: the Steam directory is user-writable and elevation only widens risk.");
        }

        InstallState state = Detect();
        if (state.SteamDirectory is null)
        {
            throw new InvalidOperationException("Steam was not found.");
        }

        if (state.HasConflict)
        {
            throw new InvalidOperationException(
                $"Another Steam client mod is installed ({string.Join(", ", state.Conflicts)}). Remove it first.");
        }

        _fileSystem.CopyFile(loaderSourcePath, Path.Combine(state.SteamDirectory, LoaderFileName), overwrite: true);
    }

    /// <summary>Removes the loader, returning Steam to stock. Safe to call when nothing is installed.</summary>
    public void RestoreStock()
    {
        string? steamDir = _locator.FindSteamDirectory();
        if (steamDir is null)
        {
            return;
        }

        string loader = Path.Combine(steamDir, LoaderFileName);
        if (_fileSystem.FileExists(loader))
        {
            _fileSystem.DeleteFile(loader);
        }
    }
}
