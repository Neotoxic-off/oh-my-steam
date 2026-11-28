namespace OhMySteam.Core.Install;

/// <summary>Finds the Steam install directory (on Windows, from the registry).</summary>
public interface ISteamLocator
{
    /// <summary>The Steam directory, or null if Steam is not installed.</summary>
    string? FindSteamDirectory();
}
