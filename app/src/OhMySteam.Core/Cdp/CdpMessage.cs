using System;
using System.Text.Json;

namespace OhMySteam.Core.Cdp;

/// <summary>Builds CDP command messages and reads their responses, correlated by the <c>id</c> field.</summary>
public static class CdpMessage
{
    /// <summary>Serializes a CDP command. <paramref name="paramsJson"/> is a ready JSON object, or null.</summary>
    public static string BuildCommand(int id, string method, string? paramsJson = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", id);
            writer.WriteString("method", method);
            if (paramsJson is not null)
            {
                writer.WritePropertyName("params");
                using var document = JsonDocument.Parse(paramsJson);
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
            using var document = JsonDocument.Parse(json);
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
