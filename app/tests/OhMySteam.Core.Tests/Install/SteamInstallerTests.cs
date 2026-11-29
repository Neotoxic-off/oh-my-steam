using System;
using System.IO;
using AwesomeAssertions;
using OhMySteam.Core.Install;

namespace OhMySteam.Core.Tests.Install;

public sealed class SteamInstallerTests
{
    private const string SteamDir = @"C:\Program Files (x86)\Steam";

    [Fact]
    public void Detect_WhenSteamMissing_ReportsNotFound()
    {
        SteamInstaller installer = new SteamInstaller(new FakeFileSystem(), new FakeLocator(null));

        InstallState state = installer.Detect();

        state.SteamFound.Should().BeFalse();
        state.LoaderInstalled.Should().BeFalse();
    }

    [Fact]
    public void Detect_WhenLoaderPresent_ReportsInstalled()
    {
        FakeFileSystem fs = new FakeFileSystem(Path.Combine(SteamDir, "version.dll"));
        SteamInstaller installer = new SteamInstaller(fs, new FakeLocator(SteamDir));

        installer.Detect().LoaderInstalled.Should().BeTrue();
    }

    [Fact]
    public void Detect_WhenAnotherClientModPresent_ReportsConflict()
    {
        FakeFileSystem fs = new FakeFileSystem(Path.Combine(SteamDir, "user32.dll"));
        SteamInstaller installer = new SteamInstaller(fs, new FakeLocator(SteamDir));

        InstallState state = installer.Detect();

        state.HasConflict.Should().BeTrue();
        state.Conflicts.Should().Contain("user32.dll");
    }

    [Fact]
    public void Install_CopiesLoaderIntoSteamDirectory()
    {
        FakeFileSystem fs = new FakeFileSystem();
        SteamInstaller installer = new SteamInstaller(fs, new FakeLocator(SteamDir));

        installer.Install(@"C:\build\version.dll", isElevated: false);

        fs.FileExists(Path.Combine(SteamDir, "version.dll")).Should().BeTrue();
    }

    [Fact]
    public void Install_WhenElevated_Refuses()
    {
        SteamInstaller installer = new SteamInstaller(new FakeFileSystem(), new FakeLocator(SteamDir));

        Action act = () => installer.Install(@"C:\build\version.dll", isElevated: true);

        act.Should().Throw<InvalidOperationException>().WithMessage("*elevated*");
    }

    [Fact]
    public void Install_WhenConflict_Refuses()
    {
        FakeFileSystem fs = new FakeFileSystem(Path.Combine(SteamDir, "user32.dll"));
        SteamInstaller installer = new SteamInstaller(fs, new FakeLocator(SteamDir));

        Action act = () => installer.Install(@"C:\build\version.dll", isElevated: false);

        act.Should().Throw<InvalidOperationException>().WithMessage("*mod*");
    }

    [Fact]
    public void RestoreStock_RemovesLoader()
    {
        string loader = Path.Combine(SteamDir, "version.dll");
        FakeFileSystem fs = new FakeFileSystem(loader);
        SteamInstaller installer = new SteamInstaller(fs, new FakeLocator(SteamDir));

        installer.RestoreStock();

        fs.FileExists(loader).Should().BeFalse();
    }

    private sealed class FakeLocator(string? directory) : ISteamLocator
    {
        public string? FindSteamDirectory() => directory;
    }

}
