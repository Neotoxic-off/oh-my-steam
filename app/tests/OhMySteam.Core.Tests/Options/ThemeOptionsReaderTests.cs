using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using OhMySteam.Core.Options;

namespace OhMySteam.Core.Tests.Options;

public sealed class ThemeOptionsReaderTests
{
    private const string Valid = """
        { "sections": [
          { "title": "General", "options": [
            { "id": "accent", "label": "Accent", "type": "color", "variable": "--oms-accent", "default": "#26bbff" },
            { "id": "rounded", "label": "Rounded corners", "type": "toggle", "default": "on", "css": ".x{border-radius:12px}" },
            { "id": "density", "label": "Density", "type": "select", "default": "cozy", "values": [
              { "id": "compact", "label": "Compact", "css": ".y{gap:4px}" },
              { "id": "cozy", "label": "Cozy" } ] }
          ] } ] }
        """;

    [Fact]
    public void TryParse_WithValidManifest_BuildsTheModel()
    {
        bool ok = ThemeOptionsReader.TryParse(Valid, out ThemeOptionsManifest? manifest, out _);

        ok.Should().BeTrue();
        manifest!.Sections.Should().ContainSingle();
        OptionSection section = manifest.Sections[0];
        section.Title.Should().Be("General");
        section.Options.Select(o => o.Type).Should()
            .Equal(ThemeOptionType.Color, ThemeOptionType.Toggle, ThemeOptionType.Select);
        section.Options[2].Values.Select(v => v.Id).Should().Equal("compact", "cozy");
    }

    [Theory]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"Bad\", \"label\": \"x\", \"type\": \"toggle\", \"default\": \"on\", \"css\": \".a{}\" } ] } ] }", "id")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"blink\", \"default\": \"on\" } ] } ] }", "unknown type")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"toggle\", \"default\": \"maybe\", \"css\": \".a{}\" } ] } ] }", "'on' or 'off'")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"toggle\", \"default\": \"on\" } ] } ] }", "needs css")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"color\", \"default\": \"blue\", \"variable\": \"--v\" } ] } ] }", "hex colour")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"color\", \"default\": \"#fff\" } ] } ] }", "CSS variable")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"select\", \"default\": \"z\", \"values\": [ { \"id\": \"p\", \"label\": \"P\" } ] } ] } ] }", "at least two")]
    [InlineData("{ \"sections\": [ { \"title\": \"S\", \"options\": [ { \"id\": \"a\", \"label\": \"x\", \"type\": \"select\", \"default\": \"z\", \"values\": [ { \"id\": \"p\", \"label\": \"P\" }, { \"id\": \"q\", \"label\": \"Q\" } ] } ] } ] }", "not one of its choices")]
    public void TryParse_WithInvalidOption_ReportsTheReason(string json, string fragment)
    {
        bool ok = ThemeOptionsReader.TryParse(json, out ThemeOptionsManifest? manifest, out IReadOnlyList<string> errors);

        ok.Should().BeFalse();
        manifest.Should().BeNull();
        errors.Should().Contain(e => e.Contains(fragment));
    }

    [Fact]
    public void TryParse_WithDuplicateOptionId_Rejects()
    {
        const string Json = """
            { "sections": [ { "title": "S", "options": [
              { "id": "a", "label": "x", "type": "toggle", "default": "on", "css": ".a{}" },
              { "id": "a", "label": "y", "type": "toggle", "default": "off", "css": ".b{}" } ] } ] }
            """;

        ThemeOptionsReader.TryParse(Json, out _, out IReadOnlyList<string> errors).Should().BeFalse();
        errors.Should().Contain(e => e.Contains("duplicate"));
    }

    [Fact]
    public void TryParse_WithMalformedJson_FailsGracefully()
    {
        ThemeOptionsReader.TryParse("{ not json", out _, out IReadOnlyList<string> errors).Should().BeFalse();
        errors.Should().ContainSingle();
    }
}
