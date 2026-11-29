namespace OhMySteam.Core.Install;

/// <summary>Sees and starts the Steam client process (on Windows, through <c>System.Diagnostics.Process</c>).</summary>
public interface ISteamProcess
{
    /// <summary>True while any <c>steam.exe</c> process runs.</summary>
    bool IsRunning();

    /// <summary>Starts <paramref name="steamExecutable"/> with <paramref name="arguments"/> and returns at once.</summary>
    void Start(string steamExecutable, string arguments);
}
