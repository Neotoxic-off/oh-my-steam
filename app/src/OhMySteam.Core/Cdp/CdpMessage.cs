using System;
using System.Text.Json;

namespace OhMySteam.Core.Cdp;

/// <summary>Builds CDP command messages and reads their responses, correlated by the <c>id</c> field.</summary>
public static class CdpMessage
{
    /// <summary>Serializes a CDP command. <paramref name="paramsJson"/> is a ready JSON object, or
    /// null; <paramref name="sessionId"/> routes the command to an attached target (flat protocol).</summary>
    public static string BuildCommand(int id, string method, string? paramsJson = null, string? sessionId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        using MemoryStream stream = new System.IO.MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", id);
            writer.WriteString("method", method);
            if (sessionId is not null)
            {
                writer.WriteString("sessionId", sessionId);
            }

            if (paramsJson is not null)
            {
                writer.WritePropertyName("params");
                using JsonDocument document = JsonDocument.Parse(paramsJson);
                document.RootElement.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Reads a CDP message's <c>id</c> if it is a command response (has an id). Events have none.</summary>
    public static bool TryReadResponseId(string json, out int id, out bool isError)
    {
        ArgumentNullException.ThrowIfNull(json);
        id = 0;
        isError = false;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("id", out JsonElement idElement)
                || !idElement.TryGetInt32(out id))
            {
                return false;
            }

            isError = root.TryGetProperty("error", out _);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
