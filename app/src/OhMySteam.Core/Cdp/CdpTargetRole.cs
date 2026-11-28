using System;

namespace OhMySteam.Core.Cdp;

/// <summary>What a CDP target is, so the agent injects the right thing into each.</summary>
public enum CdpTargetRole
{
    /// <summary>Not a target we theme.</summary>
    Ignore,

    /// <summary>Steam's SharedJSContext: the client UI, where the loader, theme and panel go.</summary>
    SharedContext,

    /// <summary>A Store or Community web page, where the web stylesheet goes.</summary>
    Web,

    /// <summary>The login / account-select window, themed with sanitized CSS only.</summary>
    Login,
}

/// <summary>Classifies CDP targets by their type, title and URL.</summary>
public static class CdpTargetClassifier
{
    private const string LoopbackHost = "steamloopback.host";

    /// <summary>Decides what a target is from its CDP fields.</summary>
    public static CdpTargetRole Classify(string type, string title, string address)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(address);

        if (type != "page")
        {
            return CdpTargetRole.Ignore;
        }

        string? host = HostOf(address);

        if (title == "SharedJSContext" && string.Equals(host, LoopbackHost, StringComparison.OrdinalIgnoreCase))
        {
            return CdpTargetRole.SharedContext;
        }

        if (host is not null && (host.Equals("store.steampowered.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase)))
        {
            return CdpTargetRole.Web;
        }

        if (title.StartsWith("Sign in to Steam", StringComparison.Ordinal))
        {
            return CdpTargetRole.Login;
        }

        return CdpTargetRole.Ignore;
    }

    private static string? HostOf(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed) ? parsed.Host : null;
}
