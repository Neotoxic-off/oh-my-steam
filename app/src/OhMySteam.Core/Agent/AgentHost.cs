using System;
using System.Threading;
using System.Threading.Tasks;
using OhMySteam.Core.Cdp;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Agent;

/// <summary>Applies themes to an attached Steam target over a CDP session.</summary>
/// <remarks>The session must already be attached to the verified SharedJSContext target, which the
/// native loader's pipe provides. Target discovery and the settings-page channel are wired in the
/// live Steam step.</remarks>
public sealed class AgentHost(CdpSession session, string loaderJs)
{
    private readonly CdpSession _session = session;
    private readonly string _loaderJs = loaderJs;

    /// <summary>Sanitizes <paramref name="themeCss"/> and injects it only if it is safe.</summary>
    /// <returns>The sanitizer result; when it is not safe, nothing is injected.</returns>
    public async Task<CssSanitizeResult> ApplyThemeAsync(string themeCss, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(themeCss);

        CssSanitizeResult inspection = CssSanitizer.Inspect(themeCss);
        if (!inspection.IsSafe)
        {
            return inspection;
        }

        await _session.SendAsync("Runtime.enable", null, cancellationToken).ConfigureAwait(false);
        string parameters = InjectionScript.BuildEvaluateParams(_loaderJs, themeCss);
        await _session.SendAsync("Runtime.evaluate", parameters, cancellationToken).ConfigureAwait(false);
        return inspection;
    }
}
