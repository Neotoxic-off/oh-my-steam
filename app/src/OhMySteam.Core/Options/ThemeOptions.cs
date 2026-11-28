using System.Collections.Generic;

namespace OhMySteam.Core.Options;

/// <summary>One choice of a <see cref="ThemeOptionType.Select"/> option.</summary>
/// <param name="Id">Stable id, unique within its option.</param>
/// <param name="Label">What the user sees.</param>
/// <param name="Css">CSS applied when this choice is active, or null for "no change".</param>
public sealed record OptionValue(string Id, string Label, string? Css);

/// <summary>A single configurable option in a theme's settings manifest.</summary>
/// <param name="Id">Stable id, unique across the manifest.</param>
/// <param name="Label">What the user sees.</param>
/// <param name="Type">How it is presented and applied.</param>
/// <param name="Default">The default value: "on"/"off" for a toggle, a hex colour, or a choice id.</param>
/// <param name="CssVariable">For a colour option, the CSS variable it writes (e.g. "--oms-accent").</param>
/// <param name="Css">For a toggle, the CSS applied while it is on.</param>
/// <param name="Values">For a select, its choices.</param>
public sealed record ThemeOption(
    string Id,
    string Label,
    ThemeOptionType Type,
    string Default,
    string? CssVariable,
    string? Css,
    IReadOnlyList<OptionValue> Values);

/// <summary>A titled group of options in the settings menu.</summary>
public sealed record OptionSection(string Title, IReadOnlyList<ThemeOption> Options);

/// <summary>A theme's settings manifest: the sections and options the in-Steam menu renders.</summary>
public sealed record ThemeOptionsManifest(IReadOnlyList<OptionSection> Sections);
