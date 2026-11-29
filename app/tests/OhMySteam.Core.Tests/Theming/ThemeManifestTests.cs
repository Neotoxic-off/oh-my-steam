using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Theming;

public sealed class ThemeManifestTests
{
    [Fact]
    public void TryParse_WithValidManifest_ReturnsManifest()
    {
        const string Json = """
            { "id": "onyx", "name": "Onyx", "version": "0.1.0", "author": "oh-my-steam", "description": "Dark", "tags": ["classic"] }
            """;

        bool ok = ThemeManifest.TryParse(Json, out ThemeManifest? manifest, out _);

        ok.Should().BeTrue();
        manifest.Should().BeEquivalentTo(new ThemeManifest("onyx", "Onyx", "0.1.0", "oh-my-steam", "Dark", ["classic"]));
    }

    [Theory]
    [InlineData("{ \"id\": \"Onyx\", \"name\": \"X\", \"version\": \"1\", \"author\": \"a\" }", "id")]
    [InlineData("{ \"id\": \"onyx\\n\", \"name\": \"X\", \"version\": \"1\", \"author\": \"a\" }", "id")]
    [InlineData("{ \"id\": \"bad id\", \"name\": \"X\", \"version\": \"1\", \"author\": \"a\" }", "id")]
    [InlineData("{ \"id\": \"ok\", \"name\": \"\", \"version\": \"1\", \"author\": \"a\" }", "name")]
    [InlineData("{ \"id\": \"ok\", \"name\": \"X\", \"author\": \"a\" }", "version")]
    [InlineData("{ \"id\": \"ok\", \"name\": \"X\", \"version\": \"1\" }", "author")]
    [InlineData("{ \"id\": \"ok\", \"name\": \"X\", \"version\": \"1\", \"author\": \"a\", \"tags\": [\"retro\"] }", "tags")]
    [InlineData("{ \"id\": \"ok\", \"name\": \"X\", \"version\": \"1\", \"author\": \"a\", \"tags\": [\"anime\", \"anime\"] }", "tags")]
    public void TryParse_WithInvalidField_FailsAndNamesIt(string json, string field)
    {
        bool ok = ThemeManifest.TryParse(json, out ThemeManifest? manifest, out IReadOnlyList<string> errors);

        ok.Should().BeFalse();
        manifest.Should().BeNull();
        errors.Should().Contain(e => e.Contains(field));
    }

    [Fact]
    public void TryParse_WithoutTags_ReturnsEmptyTags()
    {
        bool ok = ThemeManifest.TryParse("""{ "id": "ok", "name": "X", "version": "1", "author": "a" }""", out ThemeManifest? manifest, out _);

        ok.Should().BeTrue();
        (manifest?.Tags).Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void TryParse_WithMalformedJson_FailsGracefully()
    {
        bool ok = ThemeManifest.TryParse("{ not json", out _, out IReadOnlyList<string> errors);

        ok.Should().BeFalse();
        errors.Should().ContainSingle();
    }

    [Fact]
    public void TryParse_WithIdAtMaxLength_Accepts()
    {
        string id = new('a', 64);
        string json = $$"""{ "id": "{{id}}", "name": "X", "version": "1", "author": "a" }""";

        ThemeManifest.TryParse(json, out _, out _).Should().BeTrue();
    }

    [Fact]
    public void TryParse_WithIdOverMaxLength_Rejects()
    {
        string id = new('a', 65);
        string json = $$"""{ "id": "{{id}}", "name": "X", "version": "1", "author": "a" }""";

        ThemeManifest.TryParse(json, out _, out _).Should().BeFalse();
    }
}
