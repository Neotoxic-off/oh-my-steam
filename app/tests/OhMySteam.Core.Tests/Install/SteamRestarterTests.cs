using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using OhMySteam.Core.Install;

namespace OhMySteam.Core.Tests.Install;

public sealed class SteamRestarterTests
{
    private const string SteamDir = @"C:\Steam";
    private static readonly string SteamExe = Path.Combine(SteamDir, "steam.exe");

    [Fact]
    public async Task RestartAsync_WhenSteamClosed_StartsItOnly()
    {
        FakeSteamProcess process = new FakeSteamProcess(runningChecks: 0);

        await Restarter(process, SteamDir, maxPolls: 3).RestartAsync(CancellationToken.None);

        process.Starts.Should().Equal((SteamExe, string.Empty));
    }

    [Fact]
    public async Task RestartAsync_WhenSteamRuns_ShutsDownWaitsThenStarts()
    {
        FakeSteamProcess process = new FakeSteamProcess(runningChecks: 3);

        await Restarter(process, SteamDir, maxPolls: 5).RestartAsync(CancellationToken.None);

        process.Starts.Should().Equal((SteamExe, "-shutdown"), (SteamExe, string.Empty));
        process.Checks.Should().Be(4);
    }

    [Fact]
    public async Task RestartAsync_WhenSteamNeverExits_ThrowsTimeoutAndDoesNotStart()
    {
        FakeSteamProcess process = new FakeSteamProcess(runningChecks: int.MaxValue);

        Func<Task> act = () => Restarter(process, SteamDir, maxPolls: 3).RestartAsync(CancellationToken.None);

        await act.Should().ThrowAsync<TimeoutException>();
        process.Starts.Should().Equal((SteamExe, "-shutdown"));
    }

    [Fact]
    public async Task RestartAsync_WhenSteamMissing_ThrowsInvalidOperation()
    {
        FakeSteamProcess process = new FakeSteamProcess(runningChecks: 0);

        Func<Task> act = () => Restarter(process, steamDirectory: null, maxPolls: 3).RestartAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        process.Starts.Should().BeEmpty();
    }

    [Fact]
    public async Task RestartAsync_WhenCancelledWhileWaiting_ThrowsOperationCanceledAndDoesNotStartSteam()
    {
        FakeSteamProcess process = new FakeSteamProcess(runningChecks: int.MaxValue);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        Func<Task> act = () => Restarter(process, SteamDir, maxPolls: 3).RestartAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        process.Starts.Should().Equal((SteamExe, "-shutdown"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithMaxPollsNotPositive_ThrowsArgumentOutOfRange(int maxPolls)
    {
        Action act = () => _ = new SteamRestarter(new FakeSteamProcess(0), new FakeLocator(SteamDir), TimeSpan.Zero, maxPolls);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(maxPolls));
    }

    [Fact]
    public void Constructor_WithNegativePollInterval_ThrowsArgumentOutOfRange()
    {
        Action act = () => _ = new SteamRestarter(new FakeSteamProcess(0), new FakeLocator(SteamDir), TimeSpan.FromMilliseconds(-1), 1);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("pollInterval");
    }

    private static SteamRestarter Restarter(FakeSteamProcess process, string? steamDirectory, int maxPolls) =>
        new(process, new FakeLocator(steamDirectory), TimeSpan.Zero, maxPolls);

    /// <summary>Reports Steam running for the first <c>runningChecks</c> checks, then closed.</summary>
    private sealed class FakeSteamProcess(int runningChecks) : ISteamProcess
    {
        public List<(string Executable, string Arguments)> Starts { get; } = [];

        public int Checks { get; private set; }

        public bool IsRunning() => Checks++ < runningChecks;

        public void Start(string steamExecutable, string arguments) => Starts.Add((steamExecutable, arguments));
    }

    private sealed class FakeLocator(string? directory) : ISteamLocator
    {
        public string? FindSteamDirectory() => directory;
    }
}
