using System.Collections.Generic;

namespace OhMySteam.Core.Theming;

/// <summary>The kind tags a theme may carry in <c>theme.json</c>.</summary>
public static class ThemeTags
{
    /// <summary>Palette and mood inspired by an anime character.</summary>
    public const string Anime = "anime";

    /// <summary>A port or original colour scheme with no character.</summary>
    public const string Classic = "classic";

    public static IReadOnlyList<string> Known { get; } = [Anime, Classic];
}
