using AwesomeAssertions;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Theming;

public sealed class ThemePaletteTests
{
    [Fact]
    public void ExtractRootBlock_ReturnsTheRootBlockWithBraces()
    {
        const string Css = "/* c */\n:root {\n  --oms-bg: #0a0a0a;\n}\nbody { background: var(--oms-bg); }";

        string? root = ThemePalette.ExtractRootBlock(Css);

        root.Should().Be(":root {\n  --oms-bg: #0a0a0a;\n}");
    }

    [Fact]
    public void ExtractRootBlock_KeepsNestedBraces()
    {
        const string Css = ":root { --a: 1; } .x { color: red; }";

        ThemePalette.ExtractRootBlock(Css).Should().Be(":root { --a: 1; }");
    }

    [Fact]
    public void ExtractRootBlock_SkipsRootWithAttributeSelector()
    {
        const string Css = ":root[data-theme=\"dark\"] { --a: 1; } :root { --b: 2; }";

        ThemePalette.ExtractRootBlock(Css).Should().Be(":root { --b: 2; }");
    }

    [Fact]
    public void ExtractRootBlock_WhenNone_ReturnsNull()
    {
        ThemePalette.ExtractRootBlock("body { color: red; }").Should().BeNull();
    }

    [Fact]
    public void ExtractSwatches_ReturnsEachSurfaceColourInItsRole()
    {
        const string Css = """
            :root{color-scheme:dark !important}
            :root {
                --adw-window-fg: #eceff4 !important;
                --adw-accent-bg-dark: var(--adw-system-accent, #88c0d0) !important;
                --adw-view-bg: light-dark(#ffffff, #3b4252) !important;
                --adw-sidebar-bg: rgba(0, 0, 0, 0.5) !important;
                --adw-window-bg: #2e3440 !important;
                --adw-card-bg: #123456 !important;
            }
            """;

        ThemePalette.ExtractSwatches(Css).Should().Be(new ThemeSwatches("#2e3440", null, "#3b4252", "#88c0d0", "#eceff4"));
    }

    [Fact]
    public void ExtractSwatches_IgnoresEightDigitHex()
    {
        ThemePalette.ExtractSwatches(":root { --adw-window-bg: #11223344; }").Should().Be(ThemeSwatches.None);
    }

    [Fact]
    public void ExtractSwatches_WithoutAccent_KeepsAccentSlotEmptyAndOthersInPlace()
    {
        const string Css = ":root { --adw-window-bg: #0b0b0b; --adw-sidebar-bg: #141414; --adw-view-bg: #101010; --adw-window-fg: #ffffff; }";

        ThemePalette.ExtractSwatches(Css).Should().Be(new ThemeSwatches("#0b0b0b", "#141414", "#101010", null, "#ffffff"));
    }

    [Theory]
    [InlineData("#000000", true)]
    [InlineData("#2e3440", true)]
    [InlineData("#7f7f7f", true)]
    [InlineData("#808080", false)]
    [InlineData("#f4f8fd", false)]
    [InlineData("#FFFFFF", false)]
    public void IsDark_ComparesPerceivedBrightnessToHalf(string hex, bool expected)
    {
        ThemePalette.IsDark(hex).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ffffff")]
    [InlineData("#fff")]
    [InlineData("# fffff")]
    [InlineData("#gggggg")]
    [InlineData("#11223344")]
    public void IsDark_WithMalformedColour_ThrowsArgumentException(string hex)
    {
        Action act = () => ThemePalette.IsDark(hex);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(hex));
    }
}
