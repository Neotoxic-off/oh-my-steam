using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.App.ViewModels;

/// <summary>One theme in the gallery: its catalogue entry and, once downloaded, its checked overlay CSS.</summary>
public partial class ThemeCardViewModel : ObservableObject
{
    /// <summary>Layout traits shown on the card, before the tone.</summary>
    private const int CardTraitCount = 2;

    public ThemeCardViewModel(StoreEntry entry)
    {
        Entry = entry;
        Swatches = ThemeSwatches.None;
        Traits = [];
    }

    public StoreEntry Entry { get; }

    public string Name => Entry.Name;

    public string Byline => $"by {Entry.Author} · v{Entry.Version}";

    public string Description => Entry.Description ?? string.Empty;

    /// <summary>The overlay CSS, set only after it matched its pinned hash and passed the CSS filter.</summary>
    [ObservableProperty]
    public partial string? OverlayCss { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDark))]
    [NotifyPropertyChangedFor(nameof(TraitsLine))]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial ThemeSwatches Swatches { get; set; }

    /// <summary>Labels of the layout presets the theme picks, e.g. "Rail nav".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TraitsLine))]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial IReadOnlyList<string> Traits { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    public partial bool IsActive { get; set; }

    /// <summary>True for the gallery's selected theme; drives the card's accent border.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Dark unless the theme's window background is light; a theme without one counts as dark.</summary>
    public bool IsDark => Swatches.WindowBackground is not string background || ThemePalette.IsDark(background);

    private string Tone => IsDark ? "dark" : "light";

    /// <summary>The card's short description, e.g. "Rail nav · Floating list · dark".</summary>
    public string TraitsLine => string.Join(" · ", Traits.Take(CardTraitCount).Append(Tone));

    /// <summary>What a screen reader announces for the card.</summary>
    public string AccessibleName => $"{Name}, {TraitsLine}{(IsActive ? ", active" : string.Empty)}";

    /// <summary>The list item's automation name falls back to this.</summary>
    public override string ToString() => AccessibleName;

    partial void OnOverlayCssChanged(string? value)
    {
        Swatches = value is null ? ThemeSwatches.None : ThemePalette.ExtractSwatches(value);
        Traits = value is null ? [] : ThemeTraits.Describe(value);
    }
}
