using System;
using System.Linq;

namespace OhMySteam.Core.Store;

/// <summary>The gallery's search and filter pills: free text, a kind tag and a tone.</summary>
/// <param name="Query">Text matched against name and description, case-insensitive; blank matches all.</param>
/// <param name="Kind">A <see cref="Theming.ThemeTags"/> value the theme must carry, or null for any.</param>
/// <param name="Dark">True for dark themes only, false for light only, null for both.</param>
public sealed record ThemeFilter(string Query, string? Kind, bool? Dark)
{
    /// <summary>True when <paramref name="entry"/>, whose tone is <paramref name="isDark"/>, passes every filter.</summary>
    public bool Matches(StoreEntry entry, bool isDark)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string query = Query.Trim();
        bool textMatches = query.Length == 0
            || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || (entry.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
        bool kindMatches = Kind is null || entry.Tags.Contains(Kind, StringComparer.Ordinal);
        bool toneMatches = Dark is null || Dark == isDark;
        return textMatches && kindMatches && toneMatches;
    }
}
