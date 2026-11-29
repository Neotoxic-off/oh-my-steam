using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OhMySteam.Core.Theming;

/// <summary>Describes a theme's layout from the <c>--oms-*</c> presets it sets (see <c>themes/_layout.css</c>).</summary>
public static partial class ThemeTraits
{
    /// <summary>A label for each non-default preset value, in display order. Defaults (top nav, left list,
    /// banner hero, left Play, square icons, right controls, underline tabs) get none.</summary>
    private static readonly (string Preset, string Value, string Label)[] Labels =
    [
        ("--oms-nav", "rail", "Rail nav"),
        ("--oms-nav", "bottom", "Bottom nav"),
        ("--oms-sidebar", "right", "List on right"),
        ("--oms-sidebar", "floating", "Floating list"),
        ("--oms-hero", "tall", "Tall hero"),
        ("--oms-hero", "none", "No hero"),
        ("--oms-play", "center", "Centred Play"),
        ("--oms-play", "floating", "Floating Play"),
        ("--oms-icons", "round", "Round icons"),
        ("--oms-icons", "hex", "Hex icons"),
        ("--oms-controls", "left", "Controls left"),
        ("--oms-tabs", "pill", "Pill tabs"),
        ("--oms-tabs", "segmented", "Segmented tabs"),
    ];

    [GeneratedRegex(@"(?<name>--oms-[a-z]+)\s*:\s*(?<value>[a-z]+)")]
    private static partial Regex Preset();

    /// <summary>Labels of the presets <paramref name="css"/> sets away from the default; the last
    /// declaration of a preset wins, as in the cascade.</summary>
    /// <remarks>shortcut: reads declarations anywhere in the file, not only on :root; scope them if
    /// themes start setting presets on other selectors.</remarks>
    public static IReadOnlyList<string> Describe(string css)
    {
        ArgumentNullException.ThrowIfNull(css);

        Dictionary<string, string> presets = new(StringComparer.Ordinal);
        foreach (Match match in Preset().Matches(css))
        {
            presets[match.Groups["name"].Value] = match.Groups["value"].Value;
        }

        List<string> traits = [];
        foreach ((string preset, string value, string label) in Labels)
        {
            if (presets.TryGetValue(preset, out string? chosen) && chosen == value)
            {
                traits.Add(label);
            }
        }

        return traits;
    }
}
