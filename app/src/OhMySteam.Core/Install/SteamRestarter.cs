using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OhMySteam.Core.Install;

/// <summary>Restarts Steam so a newly applied theme loads: asks a running Steam to shut down, waits
/// for it to exit, then starts it again. Only ever run on the user's explicit request.</summary>
public sealed class SteamRestarter
{
    private const string SteamExecutable = "steam.exe";
    private const string ShutdownArgument = "-shutdown";

    private readonly ISteamProcess _process;
    private readonly ISteamLocator _locator;
    private readonly TimeSpan _pollInterval;
    private readonly int _maxPolls;

    /// <param name="process">Sees and starts the Steam process.</param>
    /// <param name="locator">Finds the Steam directory.</param>
    /// <param name="pollInterval">Wait between two "is Steam still running" checks.</param>
    /// <param name="maxPolls">Checks before giving up; the timeout is <paramref name="pollInterval"/> times this.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pollInterval"/> is negative or
    /// <paramref name="maxPolls"/> is not positive.</exception>
    public SteamRestarter(ISteamProcess process, ISteamLocator locator, TimeSpan pollInterval, int maxPolls)
    {
        ArgumentNullException.ThrowIfNull(process);
        ArgumentNullException.ThrowIfNull(locator);
        ArgumentOutOfRangeException.ThrowIfLessThan(pollInterval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPolls);
        _process = process;
        _locator = locator;
        _pollInterval = pollInterval;
        _maxPolls = maxPolls;
    }

    /// <summary>Shuts a running Steam down, waits for it to exit, then starts Steam.</summary>
    /// <exception cref="InvalidOperationException">Steam is not installed.</exception>
    /// <exception cref="TimeoutException">Steam was still running after every check.</exception>
    /// <exception cref="OperationCanceledException">Cancelled while waiting for Steam to exit; Steam is not started.</exception>
    public async Task RestartAsync(CancellationToken cancellationToken)
    {
        string steamDirectory = _locator.FindSteamDirectory()
            ?? throw new InvalidOperationException("Steam was not found, so it cannot be restarted.");
        string executable = Path.Combine(steamDirectory, SteamExecutable);

        if (_process.IsRunning())
        {
            _process.Start(executable, ShutdownArgument);
            await WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }

        _process.Start(executable, string.Empty);
    }

    private async Task WaitForExitAsync(CancellationToken cancellationToken)
    {
        for (int poll = 0; poll < _maxPolls; poll++)
        {
            await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
            if (!_process.IsRunning())
            {
                return;
            }
        }

        throw new TimeoutException(
            $"Steam was still running {(_pollInterval * _maxPolls).TotalSeconds:0} seconds after the shutdown request. Close it, then apply again.");
    }
}
