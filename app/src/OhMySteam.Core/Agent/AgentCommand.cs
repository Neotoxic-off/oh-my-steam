using System;
using System.Collections.Generic;
using System.Text.Json;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Agent;

/// <summary>What the in-Steam settings page may ask the agent to do.</summary>
public enum AgentOp
{
    /// <summary>List installed themes and the store index.</summary>
    List,

    /// <summary>Apply an installed theme by id.</summary>
    Apply,

    /// <summary>Download and install a store theme by id.</summary>
    Install,

    /// <summary>Remove an installed theme by id.</summary>
    Remove,

    /// <summary>Turn theming off and restore stock Steam.</summary>
    Off,
}

/// <summary>
/// A validated command from the settings page. The page is untrusted (it shares a process with
/// Steam's own web content), so only this exact shape is accepted: a known op and, where one is
/// needed, a theme id — never a path, URL or CSS.
/// </summary>
public sealed record AgentCommand(AgentOp Op, string? Id)
{
    private static readonly Dictionary<string, AgentOp> Ops = new(StringComparer.Ordinal)
    {
        ["list"] = AgentOp.List,
        ["apply"] = AgentOp.Apply,
        ["install"] = AgentOp.Install,
        ["remove"] = AgentOp.Remove,
        ["off"] = AgentOp.Off,
    };

    /// <summary>Parses and validates one command message. On failure, returns false with a reason.</summary>
    public static bool TryParse(string json, out AgentCommand? command, out string? error)
    {
        ArgumentNullException.ThrowIfNull(json);
        command = null;

        AgentCommandDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, CoreJsonContext.Default.AgentCommandDocument);
        }
        catch (JsonException exception)
        {
            error = $"Malformed command: {exception.Message}";
            return false;
        }

        if (document?.Op is null || !Ops.TryGetValue(document.Op, out AgentOp op))
        {
            error = "Unknown command.";
            return false;
        }

        bool needsId = op is AgentOp.Apply or AgentOp.Install or AgentOp.Remove;
        if (needsId)
        {
            if (document.Id is null || !ThemeManifest.IdPattern().IsMatch(document.Id))
            {
                error = "Command requires a valid theme id.";
                return false;
            }

            command = new AgentCommand(op, document.Id);
        }
        else
        {
            command = new AgentCommand(op, null);
        }

        error = null;
        return true;
    }
}
