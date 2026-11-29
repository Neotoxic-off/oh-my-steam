using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OhMySteam.Core.Theming;

/// <summary>Raw shape of <c>theme.json</c> as read from disk, before validation into <see cref="ThemeManifest"/>.</summary>
public sealed class ThemeDocument
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("tags")]
    public IReadOnlyList<string>? Tags { get; init; }
}
