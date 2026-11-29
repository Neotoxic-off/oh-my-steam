using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OhMySteam.Core.Store;

/// <summary>One theme in the signed store index, pinned to an exact commit and content hash.</summary>
public sealed class StoreEntry
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("author")]
    public string Author { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Git commit the theme's files are fetched from, so an entry never follows a moving branch.</summary>
    [JsonPropertyName("commit")]
    public string Commit { get; init; } = string.Empty;

    /// <summary>Lowercase hex SHA-256 of the theme's <c>theme.css</c>, checked after download.</summary>
    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The theme's kind tags (see <see cref="Theming.ThemeTags"/>); empty in older indexes.</summary>
    [JsonPropertyName("tags")]
    public IReadOnlyList<string> Tags { get; init; } = [];

    [JsonPropertyName("previewUrl")]
    public string? Preview { get; init; }
}
