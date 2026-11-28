using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OhMySteam.Core.Store;

/// <summary>The store catalogue: a schema version and the list of available themes.</summary>
public sealed class StoreIndex
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("themes")]
    public IReadOnlyList<StoreEntry> Themes { get; init; } = [];
}
