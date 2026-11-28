using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OhMySteam.Core.Cdp;
using OhMySteam.Core.Theming;

namespace OhMySteam.Agent;

/// <summary>Attaches to Steam's SharedJSContext over the loader pipe and injects a theme.</summary>
internal sealed class SteamThemeInjector(CdpSession session, string loaderJs, string? panelJs = null)
{
    private readonly CdpSession _session = session;
    private readonly string _loaderJs = loaderJs;
    private readonly string? _panelJs = panelJs;

    /// <summary>Sanitizes the CSS, finds and attaches to SharedJSContext, then runs the loader.</summary>
    /// <returns>The loader's own report string, or a message explaining why nothing was injected.</returns>
    public async Task<string> InjectAsync(string themeCss, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(themeCss);

        CssSanitizeResult inspection = CssSanitizer.Inspect(themeCss);
        if (!inspection.IsSafe)
        {
            return $"theme rejected: {inspection.Violations.Count} violation(s)";
        }

        string? targetId = await FindSharedContextAsync(cancellationToken).ConfigureAwait(false);
        if (targetId is null)
        {
            return "SharedJSContext not found";
        }

        string attachParams = $$"""{"targetId":"{{targetId}}","flatten":true}""";
        string attachResponse = await _session.SendAsync("Target.attachToTarget", attachParams, cancellationToken)
            .ConfigureAwait(false);
        string? sessionId = CdpTargets.ReadSessionId(attachResponse);
        if (sessionId is null)
        {
            return "could not attach to SharedJSContext";
        }

        string evaluateParams = InjectionScript.BuildEvaluateParams(_loaderJs, themeCss);
        string response = await _session.SendAsync("Runtime.evaluate", evaluateParams, cancellationToken, sessionId)
            .ConfigureAwait(false);

        if (_panelJs is not null)
        {
            string panelParams = $$"""{"expression":{{JsonSerializer.Serialize(_panelJs)}},"returnByValue":true,"awaitPromise":true}""";
            await _session.SendAsync("Runtime.evaluate", panelParams, cancellationToken, sessionId).ConfigureAwait(false);
        }

        return ReadEvaluateResult(response);
    }

    private async Task<string?> FindSharedContextAsync(CancellationToken cancellationToken)
    {
        // Steam can take a few seconds after launch to create SharedJSContext, so poll briefly.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            string response = await _session.SendAsync("Target.getTargets", null, cancellationToken)
                .ConfigureAwait(false);
            string? targetId = CdpTargets.FindSharedContextTargetId(response);
            if (targetId is not null)
            {
                return targetId;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private static string ReadEvaluateResult(string response)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(response);
            if (document.RootElement.TryGetProperty("result", out JsonElement outer)
                && outer.TryGetProperty("result", out JsonElement inner)
                && inner.TryGetProperty("value", out JsonElement value))
            {
                return value.GetString() ?? "injected";
            }
        }
        catch (JsonException)
        {
            // fall through
        }

        return "injected";
    }
}
