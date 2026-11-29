using System;
using System.Collections.Generic;
using System.IO;
using AwesomeAssertions;
using OhMySteam.Core.Tests.Install;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Theming;

public sealed class ThemeActivatorTests
{
    private const string ActiveDir = @"C:\Users\me\AppData\Local\oh-my-steam\active";
    private const string Overlay = ":root { --adw-window-bg: #000000 !important; }";

    private static readonly ThemeRuntime Runtime = new("/* base */", "/* layout */", "/* loader */", "/* web */");

    [Fact]
    public void Activate_WritesThemeLoaderWebAndId()
    {
        FakeFileSystem fs = new FakeFileSystem();
        ThemeActivator activator = new ThemeActivator(fs, ActiveDir, Runtime);

        activator.Activate("nord", Overlay);

        fs.Files.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            [Path.Combine(ActiveDir, "theme.css")] = "/* base */\n/* layout */\n" + Overlay,
            [Path.Combine(ActiveDir, "loader.js")] = "/* loader */",
            [Path.Combine(ActiveDir, "web.css")] = "/* web */",
            [Path.Combine(ActiveDir, "theme.id")] = "nord",
        });
    }

    [Fact]
    public void Activate_WritesEveryFileThroughATempFile()
    {
        FakeFileSystem fs = new FakeFileSystem();
        ThemeActivator activator = new ThemeActivator(fs, ActiveDir, Runtime);

        activator.Activate("nord", Overlay);

        fs.Writes.Should().HaveCount(4).And.OnlyContain(path => path.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public void Activate_ReplacesAPreviousTheme()
    {
        FakeFileSystem fs = new FakeFileSystem();
        ThemeActivator activator = new ThemeActivator(fs, ActiveDir, Runtime);
        activator.Activate("nord", Overlay);

        activator.Activate("dracula", Overlay);

        activator.ReadActiveThemeId().Should().Be("dracula");
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("Nord")]
    [InlineData("")]
    public void Activate_WithInvalidId_Throws(string themeId)
    {
        ThemeActivator activator = new ThemeActivator(new FakeFileSystem(), ActiveDir, Runtime);

        Action act = () => activator.Activate(themeId, Overlay);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(themeId));
    }

    [Fact]
    public void Activate_WithUnsafeOverlay_ThrowsAndWritesNothing()
    {
        FakeFileSystem fs = new FakeFileSystem();
        ThemeActivator activator = new ThemeActivator(fs, ActiveDir, Runtime);

        Action act = () => activator.Activate("nord", "@import url(https://evil.example/x.css);");

        act.Should().Throw<ArgumentException>().WithParameterName("overlayCss");
        fs.Files.Should().BeEmpty();
    }

    [Fact]
    public void Activate_WhenAMoveFails_ThrowsAndKeepsThePreviousThemeId()
    {
        FakeFileSystem fs = new FakeFileSystem { FailingMove = 6 };
        ThemeActivator activator = new ThemeActivator(fs, ActiveDir, Runtime);
        activator.Activate("nord", Overlay);

        Action act = () => activator.Activate("dracula", Overlay);

        act.Should().Throw<IOException>().WithMessage("*loader.js is in use.");
        activator.ReadActiveThemeId().Should().Be("nord");
    }

    [Fact]
    public void ReadActiveThemeId_WhenNothingApplied_ReturnsNull()
    {
        ThemeActivator activator = new ThemeActivator(new FakeFileSystem(), ActiveDir, Runtime);

        activator.ReadActiveThemeId().Should().BeNull();
    }
}
