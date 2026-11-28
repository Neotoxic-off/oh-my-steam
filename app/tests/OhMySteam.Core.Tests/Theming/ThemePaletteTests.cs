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
}
