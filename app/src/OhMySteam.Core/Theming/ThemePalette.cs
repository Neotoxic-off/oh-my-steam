using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OhMySteam.Core.Theming;

/// <summary>Pulls a theme's palette out of its CSS so it can be reused on Steam's web pages.</summary>
public static partial class ThemePalette
{
    /// <summary>The variables shown as a theme's colour swatches, in display order.</summary>
    private static readonly string[] SwatchVariables =
        ["--adw-window-bg", "--adw-sidebar-bg", "--adw-view-bg", "--adw-accent-bg-dark", "--adw-window-fg"];

    [GeneratedRegex(@"(?<name>--adw-[a-z-]+)\s*:\s*(?<value>[^;}]*)")]
    private static partial Regex Declaration();

    [GeneratedRegex("#[0-9a-fA-F]{6}(?![0-9a-fA-F])")]
    private static partial Regex HexColour();

    /// <summary>Returns up to five <c>#rrggbb</c> colours a theme sets on its main surfaces.</summary>
    /// <remarks>shortcut: takes the last 6-digit hex in each value (the dark side of <c>light-dark()</c>,
    /// the fallback of <c>var()</c>) and skips rgba/named colours; resolve real CSS values if themes need it.</remarks>
    public static IReadOnlyList<string> ExtractSwatches(string css)
    {
        ArgumentNullException.ThrowIfNull(css);

        Dictionary<string, string> declarations = new(StringComparer.Ordinal);
        foreach (Match match in Declaration().Matches(css))
        {
            declarations[match.Groups["name"].Value] = match.Groups["value"].Value;
        }

        List<string> swatches = [];
        foreach (string variable in SwatchVariables)
        {
            if (declarations.TryGetValue(variable, out string? value) && HexColour().Matches(value) is { Count: > 0 } colours)
            {
                swatches.Add(colours[^1].Value);
            }
        }

        return swatches;
    }

    /// <summary>True when a <c>#rrggbb</c> colour reads as dark (perceived brightness below half).</summary>
    /// <exception cref="ArgumentException">The value is not <c>#rrggbb</c>.</exception>
    public static bool IsDark(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        if (hex.Length != 7 || hex[0] != '#'
            || !int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            throw new ArgumentException($"Expected a #rrggbb colour, got '{hex}'.", nameof(hex));
        }

        int red = (rgb >> 16) & 0xFF;
        int green = (rgb >> 8) & 0xFF;
        int blue = rgb & 0xFF;
        return (299 * red) + (587 * green) + (114 * blue) < 128_000;
    }

    /// <summary>Returns the first top-level <c>:root { ... }</c> block of <paramref name="css"/>
    /// (braces included), or null when there is none. Nested braces inside the block are kept.</summary>
    public static string? ExtractRootBlock(string css)
    {
        ArgumentNullException.ThrowIfNull(css);

        int marker = css.IndexOf(":root", StringComparison.Ordinal);
        while (marker >= 0)
        {
            int open = css.IndexOf('{', marker);
            if (open < 0)
            {
                return null;
            }

            // Only accept a selector that is exactly ":root" before the brace (ignore ":root[...]" etc.).
            string selector = css[marker..open].Trim();
            if (selector == ":root")
            {
                int depth = 0;
                for (int i = open; i < css.Length; i++)
                {
                    if (css[i] == '{')
                    {
                        depth++;
                    }
                    else if (css[i] == '}')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            return css[marker..(i + 1)];
                        }
                    }
                }

                return null;
            }

            marker = css.IndexOf(":root", open, StringComparison.Ordinal);
        }

        return null;
    }
}
