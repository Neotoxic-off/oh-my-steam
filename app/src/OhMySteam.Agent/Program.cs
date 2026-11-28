using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using OhMySteam.Agent;
using OhMySteam.Core.Cdp;

// The per-user agent. The native loader (version.dll) bridges Steam's CDP pipe to a named pipe
// scoped to this user's SID. This agent connects to it, attaches to SharedJSContext and injects a
// theme.
//
//   agent <theme.css>   apply a theme now, then exit

if (!OperatingSystem.IsWindows())
{
    await Console.Error.WriteLineAsync("oh-my-steam agent runs on Windows only.").ConfigureAwait(false);
    return 2;
}

return await RunAsync(args).ConfigureAwait(false);

[SupportedOSPlatform("windows")]
static async Task<int> RunAsync(string[] args)
{
    if (args is not [string themePath] || !File.Exists(themePath))
    {
        await Console.Error.WriteLineAsync("usage: agent <theme.css>").ConfigureAwait(false);
        return 2;
    }

    string pipeName = PipeName();
    await using NamedPipeClientStream pipe =
        new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
    try
    {
        await pipe.ConnectAsync(5000).ConfigureAwait(false);
    }
    catch (TimeoutException)
    {
        await Console.Error
            .WriteLineAsync($"could not connect to \\\\.\\pipe\\{pipeName}; is Steam running with the loader?")
            .ConfigureAwait(false);
        return 1;
    }

    using CdpSession cdpSession = new CdpSession(pipe);
    using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    Task receiveLoop = cdpSession.ReceiveLoopAsync(cts.Token);

    string loaderJs = await File.ReadAllTextAsync(LoaderPath(), cts.Token).ConfigureAwait(false);
    string themeCss = await File.ReadAllTextAsync(themePath, cts.Token).ConfigureAwait(false);
    string panelPath = Path.Combine(AppContext.BaseDirectory, "panel.js");
    string? panelJs = File.Exists(panelPath) ? await File.ReadAllTextAsync(panelPath, cts.Token).ConfigureAwait(false) : null;

    SteamThemeInjector injector = new SteamThemeInjector(cdpSession, loaderJs, panelJs);
    string report = await injector.InjectAsync(themeCss, cts.Token).ConfigureAwait(false);
    await Console.Error.WriteLineAsync(report).ConfigureAwait(false);
    return 0;
}

[SupportedOSPlatform("windows")]
static string PipeName()
{
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();
    string sid = identity.User?.Value ?? "unknown";
    return $"oh-my-steam.{sid}";
}

static string LoaderPath() => Path.Combine(AppContext.BaseDirectory, "loader.js");
