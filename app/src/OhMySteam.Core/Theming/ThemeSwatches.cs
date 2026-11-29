namespace OhMySteam.Core.Theming;

/// <summary>A theme's main surface colours as <c>#rrggbb</c>, each null when the theme does not set it.</summary>
/// <param name="WindowBackground"><c>--adw-window-bg</c>.</param>
/// <param name="Sidebar"><c>--adw-sidebar-bg</c>.</param>
/// <param name="View"><c>--adw-view-bg</c>.</param>
/// <param name="Accent"><c>--adw-accent-bg-dark</c>.</param>
/// <param name="Foreground"><c>--adw-window-fg</c>.</param>
public sealed record ThemeSwatches(string? WindowBackground, string? Sidebar, string? View, string? Accent, string? Foreground)
{
    public static ThemeSwatches None { get; } = new(null, null, null, null, null);
}
