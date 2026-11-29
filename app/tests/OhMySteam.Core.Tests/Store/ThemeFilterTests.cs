using AwesomeAssertions;
using OhMySteam.Core.Store;

namespace OhMySteam.Core.Tests.Store;

public sealed class ThemeFilterTests
{
    private static readonly StoreEntry Gojo = new()
    {
        Name = "Gojo Infinity",
        Description = "Deep night navy with an ice-blue glow",
        Tags = ["anime"],
    };

    private static readonly StoreEntry Nord = new() { Name = "Nord", Tags = ["classic"] };

    [Theory]
    [InlineData("", null, null, true)]
    [InlineData("  gojo ", null, null, true)]
    [InlineData("ICE-BLUE", null, null, true)]
    [InlineData("dracula", null, null, false)]
    [InlineData("", "anime", null, true)]
    [InlineData("", "classic", null, false)]
    [InlineData("", null, true, true)]
    [InlineData("", null, false, false)]
    [InlineData("navy", "anime", true, true)]
    public void Matches_AppliesTextKindAndTone(string query, string? kind, bool? dark, bool expected)
    {
        new ThemeFilter(query, kind, dark).Matches(Gojo, isDark: true).Should().Be(expected);
    }

    [Fact]
    public void Matches_WithQueryAndNoDescription_MatchesOnNameOnly()
    {
        new ThemeFilter("glow", null, null).Matches(Nord, isDark: true).Should().BeFalse();
    }

    [Fact]
    public void Matches_WithKindAndUntaggedEntry_Rejects()
    {
        new ThemeFilter(string.Empty, "anime", null).Matches(new StoreEntry { Name = "Old" }, isDark: true).Should().BeFalse();
    }
}
