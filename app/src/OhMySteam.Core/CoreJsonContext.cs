using System.Text.Json.Serialization;
using OhMySteam.Core.Agent;
using OhMySteam.Core.Options;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core;

/// <summary>Source-generated JSON contracts for every DTO the Core reads or writes, so the agent
/// stays reflection-free and trim/AOT-safe.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ThemeDocument))]
[JsonSerializable(typeof(StoreIndex))]
[JsonSerializable(typeof(StoreEntry))]
[JsonSerializable(typeof(AgentCommandDocument))]
[JsonSerializable(typeof(ThemeOptionsDocument))]
public sealed partial class CoreJsonContext : JsonSerializerContext;
