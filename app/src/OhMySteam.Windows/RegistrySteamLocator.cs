using System.IO;
using Microsoft.Win32;
using OhMySteam.Core.Install;

namespace OhMySteam.Windows;

/// <summary>Finds Steam from the registry, the way Steam itself records its location.</summary>
public sealed class RegistrySteamLocator : ISteamLocator
{
    /// <summary>Reads <c>HKCU\Software\Valve\Steam\SteamPath</c>, then the 32-bit HKLM fallback, and
    /// returns the directory only when <c>steam.exe</c> is actually there.</summary>
    public string? FindSteamDirectory()
    {
        string? path = ReadValue(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            ?? ReadValue(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");

        if (path is null)
        {
            return null;
        }

        string normalized = Path.GetFullPath(path);
        return File.Exists(Path.Combine(normalized, "steam.exe")) ? normalized : null;
    }

    private static string? ReadValue(RegistryKey root, string subKey, string name)
    {
        using RegistryKey? key = root.OpenSubKey(subKey);
        return key?.GetValue(name) as string;
    }
}
