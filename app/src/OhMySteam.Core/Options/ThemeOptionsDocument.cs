using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OhMySteam.Core.Options;

/// <summary>Raw JSON shape of a theme's settings manifest, before validation.</summary>
public sealed class ThemeOptionsDocument
{
    [JsonPropertyName("sections")]
    public IReadOnlyList<SectionDocument>? Sections { get; init; }
}

/// <summary>Raw JSON shape of one section.</summary>
public sealed class SectionDocument
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("options")]
    public IReadOnlyList<OptionDocument>? Options { get; init; }
}

/// <summary>Raw JSON shape of one option.</summary>
public sealed class OptionDocument
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("label")]
    public string? Label { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("default")]
    public string? Default { get; init; }

    [JsonPropertyName("variable")]
    public string? Variable { get; init; }

    [JsonPropertyName("css")]
    public string? Css { get; init; }

    [JsonPropertyName("values")]
    public IReadOnlyList<ValueDocument>? Values { get; init; }
}

/// <summary>Raw JSON shape of one select choice.</summary>
public sealed class ValueDocument
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("label")]
    public string? Label { get; init; }

    [JsonPropertyName("css")]
    public string? Css { get; init; }
}
