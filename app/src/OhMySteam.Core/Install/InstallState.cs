using System.Collections.Generic;

namespace OhMySteam.Core.Install;

/// <summary>What the installer found on this machine: whether Steam is present, whether our loader
/// is installed, and whether another client mod would conflict.</summary>
/// <param name="SteamDirectory">The Steam directory, or null if Steam was not found.</param>
/// <param name="LoaderInstalled">True when our <c>version.dll</c> is present in the Steam directory.</param>
/// <param name="Conflicts">Names of conflicting mod files found in the Steam directory (e.g. Millennium).</param>
public sealed record InstallState(string? SteamDirectory, bool LoaderInstalled, IReadOnlyList<string> Conflicts)
{
    /// <summary>True when Steam was located.</summary>
    public bool SteamFound => SteamDirectory is not null;

    /// <summary>True when another client mod occupies the Steam directory.</summary>
    public bool HasConflict => Conflicts.Count > 0;
}
