using AwesomeAssertions;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Theming;

public sealed class ThemeTraitsTests
{
    [Theory]
    [InlineData("", new string[0])]
    [InlineData(":root { --oms-nav: top; --oms-icons: square; --oms-tabs: underline; }", new string[0])]
    [InlineData(":root { --oms-nav: rail; --oms-sidebar: floating; }", new[] { "Rail nav", "Floating list" })]
    [InlineData(":root { --oms-tabs: pill; --oms-nav: bottom; }", new[] { "Bottom nav", "Pill tabs" })]
    [InlineData(":root { --oms-hero: tall; --oms-play: center; --oms-icons: round; --oms-controls: left; }",
        new[] { "Tall hero", "Centred Play", "Round icons", "Controls left" })]
    [InlineData(":root { --oms-nav: rail; } :root { --oms-nav: top; }", new string[0])]
    [InlineData(":root { --oms-nav: sideways; --oms-wallpaper: none; }", new string[0])]
    public void Describe_LabelsNonDefaultPresetsInDisplayOrder(string css, string[] expected)
    {
        ThemeTraits.Describe(css).Should().Equal(expected);
    }
}
