using System;
using System.Text.Json;

namespace OhMySteam.Core.Cdp;

/// <summary>Finds Steam's SharedJSContext target in a <c>Target.getTargets</c> response.</summary>
public static class CdpTargets
{
    /// <summary>Steam serves its own client UI from this host; a real web page never does.</summary>
    public const string LoopbackHost = "steamloopback.host";

    private const string SharedContextTitle = "SharedJSContext";

    /// <summary>
    /// Returns the targetId of SharedJSContext, or null if it is not present. The target is
    /// accepted only when its URL host is <see cref="LoopbackHost"/> (so a web page that sets its
    /// title to "SharedJSContext" cannot impersonate it) and its title matches.
    /// </summary>
    public static string? FindSharedContextTargetId(string getTargetsResultJson)
    {
        ArgumentNullException.ThrowIfNull(getTargetsResultJson);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(getTargetsResultJson);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("result", out JsonElement result)
                || !result.TryGetProperty("targetInfos", out JsonElement targets)
                || targets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (JsonElement target in targets.EnumerateArray())
            {
                if (IsSharedContext(target)
                    && target.TryGetProperty("targetId", out JsonElement id)
                    && id.GetString() is { } targetId)
                {
                    return targetId;
                }
            }
        }

        return null;
    }

    /// <summary>Reads the sessionId from a <c>Target.attachToTarget</c> response, or null.</summary>
    public static string? ReadSessionId(string attachResultJson)
    {
        ArgumentNullException.ThrowIfNull(attachResultJson);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(attachResultJson);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.TryGetProperty("result", out JsonElement result)
                && result.TryGetProperty("sessionId", out JsonElement sessionId))
            {
                return sessionId.GetString();
            }
        }

        return null;
    }

    private static bool IsSharedContext(JsonElement target)
    {
        if (target.TryGetProperty("title", out JsonElement title)
            && title.GetString() == SharedContextTitle
            && target.TryGetProperty("url", out JsonElement url)
            && url.GetString() is { } address
            && Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed))
        {
            return parsed.Host.Equals(LoopbackHost, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
