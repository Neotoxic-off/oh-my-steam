namespace OhMySteam.Core.Theming;

/// <summary>A single reason a theme's CSS was rejected, with where it was found.</summary>
/// <param name="Rule">Stable rule id, e.g. "remote-url" or "attribute-exfil".</param>
/// <param name="Index">Zero-based character offset of the offending token.</param>
/// <param name="Detail">Human-readable detail for the settings page and logs.</param>
public sealed record CssViolation(string Rule, int Index, string Detail);
