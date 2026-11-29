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

    /// <summary>Dark unless the theme's window background is light; a theme without swatches yet counts as dark.</summary>
    public bool IsDark => Swatches.Count == 0 || ThemePalette.IsDark(Swatches[0].Hex);

    public string ModeLabel => IsDark ? "Dark" : "Light";

    /// <summary>What a screen reader announces for the card.</summary>
    public string AccessibleName => $"{Name}, {(IsDark ? "dark" : "light")} theme{(IsActive ? ", active" : string.Empty)}";

    /// <summary>The overlay CSS, set only after it matched its pinned hash and passed the CSS filter.</summary>
    [ObservableProperty]
    public partial string? OverlayCss { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDark))]
    [NotifyPropertyChangedFor(nameof(ModeLabel))]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial IReadOnlyList<ThemeSwatch> Swatches { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial bool IsActive { get; set; }

    /// <summary>True for the gallery's selected theme; drives the card's selection ring.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>The list item's automation name falls back to this.</summary>
    public override string ToString() => AccessibleName;

    partial void OnOverlayCssChanged(string? value) =>
        Swatches = value is null ? [] : ThemePalette.ExtractSwatches(value).Select(hex => new ThemeSwatch(hex)).ToList();
}
