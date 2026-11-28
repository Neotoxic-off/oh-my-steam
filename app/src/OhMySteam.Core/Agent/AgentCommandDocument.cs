using System.Text.Json.Serialization;

namespace OhMySteam.Core.Agent;

/// <summary>Raw shape of a settings-page command, before validation into <see cref="AgentCommand"/>.</summary>
public sealed class AgentCommandDocument
{
    [JsonPropertyName("op")]
    public string? Op { get; init; }

    [JsonPropertyName("id")]
    public string? Id { get; init; }
}
