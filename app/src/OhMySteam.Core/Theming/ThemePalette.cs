using System;

namespace OhMySteam.Core.Theming;

/// <summary>Pulls a theme's palette out of its CSS so it can be reused on Steam's web pages.</summary>
public static class ThemePalette
{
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
