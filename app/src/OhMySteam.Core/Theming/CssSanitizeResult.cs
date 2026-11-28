using System.Collections.Generic;

namespace OhMySteam.Core.Theming;

/// <summary>Outcome of inspecting a theme's CSS. Fails closed: any violation means do not inject.</summary>
public sealed record CssSanitizeResult(bool IsSafe, IReadOnlyList<CssViolation> Violations)
{
    /// <summary>A result with no violations.</summary>
    public static CssSanitizeResult Safe { get; } = new(true, []);

    /// <summary>Builds a rejected result from the collected violations.</summary>
    public static CssSanitizeResult Rejected(IReadOnlyList<CssViolation> violations) => new(false, violations);
}
