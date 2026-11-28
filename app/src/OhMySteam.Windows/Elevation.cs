using System.Runtime.Versioning;
using System.Security.Principal;

namespace OhMySteam.Windows;

/// <summary>Tells whether this process is running as administrator, so the app can refuse to.</summary>
public static class Elevation
{
    [SupportedOSPlatform("windows")]
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
