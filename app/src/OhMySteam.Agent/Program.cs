using System;
using System.Runtime.Versioning;
using System.Security.Principal;

// The per-user agent. The native loader (version.dll) starts it in the background and bridges
// Steam's CDP pipe to a named pipe scoped to this user's SID. The agent sanitizes theme CSS and
// injects the loader through a CdpSession (see AgentHost). Connecting that named pipe is the live
// Steam integration step; run from here it only reports the pipe it will connect to.

[SupportedOSPlatform("windows")]
static string PipeName()
{
    using var identity = WindowsIdentity.GetCurrent();
    string sid = identity.User?.Value ?? "unknown";
    return $"oh-my-steam.{sid}";
}

if (OperatingSystem.IsWindows())
{
    Console.Error.WriteLine($"oh-my-steam agent: will connect to \\\\.\\pipe\\{PipeName()}");
}

return 0;
