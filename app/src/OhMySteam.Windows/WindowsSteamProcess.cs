using System.Diagnostics;
using OhMySteam.Core.Install;

namespace OhMySteam.Windows;

/// <summary>Sees and starts the Steam client through <see cref="Process"/>.</summary>
public sealed class WindowsSteamProcess : ISteamProcess
{
    private const string SteamProcessName = "steam";

    public bool IsRunning()
    {
        Process[] processes = Process.GetProcessesByName(SteamProcessName);
        foreach (Process process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }

    public void Start(string steamExecutable, string arguments)
    {
        using Process? process = Process.Start(new ProcessStartInfo(steamExecutable, arguments) { UseShellExecute = false });
    }
}
