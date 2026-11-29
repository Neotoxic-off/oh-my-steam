using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.App.ViewModels;

/// <summary>One colour swatch of a theme card, as <c>#rrggbb</c>.</summary>
public sealed record ThemeSwatch(string Hex);

/// <summary>One theme in the gallery: its catalogue entry and, once downloaded, its checked overlay CSS.</summary>
public partial class ThemeCardViewModel : ObservableObject
{
    public ThemeCardViewModel(StoreEntry entry)
    {
        Entry = entry;
        Swatches = [];
    }

    public StoreEntry Entry { get; }

    public string Name => Entry.Name;

    public string Byline => $"by {Entry.Author} · v{Entry.Version}";

    public string Description => Entry.Description ?? string.Empty;

    /// <summary>The overlay CSS, set only after it matched its pinned hash and passed the CSS filter.</summary>
    [ObservableProperty]
    public partial string? OverlayCss { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ThemeSwatch> Swatches { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    partial void OnOverlayCssChanged(string? value) =>
        Swatches = value is null ? [] : ThemePalette.ExtractSwatches(value).Select(hex => new ThemeSwatch(hex)).ToList();
}
