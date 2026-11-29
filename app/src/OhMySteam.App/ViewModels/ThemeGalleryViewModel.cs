using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OhMySteam.Core.Install;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.App.ViewModels;

/// <summary>Drives the theme gallery: load the signed catalogue, search and filter it, pick a theme,
/// apply it for the next Steam launch or apply it and restart Steam.</summary>
/// <remarks>Thin view glue over <see cref="ThemeCatalogClient"/>, <see cref="ThemeFilter"/>,
/// <see cref="ThemeActivator"/> and <see cref="SteamRestarter"/>, which carry the tested behaviour.</remarks>
public partial class ThemeGalleryViewModel : ObservableObject
{
    private readonly ThemeCatalogClient _catalog;
    private readonly ThemeActivator _activator;
    private readonly SteamRestarter _restarter;

    public ThemeGalleryViewModel(ThemeCatalogClient catalog, ThemeActivator activator, SteamRestarter restarter)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(activator);
        ArgumentNullException.ThrowIfNull(restarter);
        _catalog = catalog;
        _activator = activator;
        _restarter = restarter;
        Status = string.Empty;
        SearchText = string.Empty;
    }

    /// <summary>Every theme of the catalogue.</summary>
    public ObservableCollection<ThemeCardViewModel> Themes { get; } = [];

    /// <summary>The themes that pass the search box and the filter pills.</summary>
    public ObservableCollection<ThemeCardViewModel> VisibleThemes { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyAndRestartCommand))]
    public partial ThemeCardViewModel? SelectedTheme { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Why the catalogue could not be loaded, or null when it loaded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    public partial string? LoadError { get; set; }

    public bool HasLoadError => LoadError is not null;

    /// <summary>True once loaded with no theme to show.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public string EmptyText => Themes.Count == 0 ? "The catalogue has no themes yet." : "No theme matches.";

    public string SearchPlaceholder => $"Search {Themes.Count} themes";

    [ObservableProperty]
    public partial string SearchText { get; set; }

    /// <summary>The kind pill: a <see cref="ThemeTags"/> value, or null for All.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAllKinds), nameof(ShowAnime), nameof(ShowClassic))]
    public partial string? Kind { get; set; }

    /// <summary>The tone pill: true for Dark, false for Light, null for both.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDark), nameof(ShowLight))]
    public partial bool? Dark { get; set; }

    // Pill toggles: un-toggling the current kind falls back to All, so one kind pill is always on.
    public bool ShowAllKinds
    {
        get => Kind is null;
        set => SetKind(null);
    }

    public bool ShowAnime
    {
        get => Kind == ThemeTags.Anime;
        set => SetKind(value ? ThemeTags.Anime : null);
    }

    public bool ShowClassic
    {
        get => Kind == ThemeTags.Classic;
        set => SetKind(value ? ThemeTags.Classic : null);
    }

    public bool ShowDark
    {
        get => Dark == true;
        set => Dark = value ? true : null;
    }

    public bool ShowLight
    {
        get => Dark == false;
        set => Dark = value ? false : null;
    }

    private void SetKind(string? kind)
    {
        Kind = kind;
        // A click on the pill already on toggles it off in the view; re-raise so it shows on again.
        OnPropertyChanged(nameof(ShowAllKinds));
        OnPropertyChanged(nameof(ShowAnime));
        OnPropertyChanged(nameof(ShowClassic));
    }

    partial void OnSearchTextChanged(string value) => ShowMatches();

    partial void OnKindChanged(string? value) => ShowMatches();

    partial void OnDarkChanged(bool? value) => ShowMatches();

    partial void OnSelectedThemeChanged(ThemeCardViewModel? oldValue, ThemeCardViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }
    }

    private void ShowMatches()
    {
        ThemeFilter filter = new ThemeFilter(SearchText, Kind, Dark);
        VisibleThemes.Clear();
        foreach (ThemeCardViewModel card in Themes.Where(card => filter.Matches(card.Entry, card.IsDark)))
        {
            VisibleThemes.Add(card);
        }

        IsEmpty = !IsLoading && LoadError is null && VisibleThemes.Count == 0;
        OnPropertyChanged(nameof(EmptyText));
        // Clearing the list drops the view's selection; re-raise so it selects the theme again.
        OnPropertyChanged(nameof(SelectedTheme));
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsLoading = true;
        LoadError = null;
        IsEmpty = false;
        try
        {
            StoreResult<StoreIndex> result = await _catalog.FetchIndexAsync(cancellationToken);
            if (result.Value is null)
            {
                LoadError = result.Error ?? "The theme catalogue could not be loaded.";
                return;
            }

            await ShowCatalogAsync(result.Value, cancellationToken);
        }
        finally
        {
            IsLoading = false;
            ShowMatches();
        }
    }

    private async Task ShowCatalogAsync(StoreIndex index, CancellationToken cancellationToken)
    {
        string? activeId = _activator.ReadActiveThemeId();
        Themes.Clear();
        foreach (StoreEntry entry in index.Themes)
        {
            Themes.Add(new ThemeCardViewModel(entry) { IsActive = entry.Id == activeId });
        }

        OnPropertyChanged(nameof(SearchPlaceholder));
        await Task.WhenAll(Themes.Select(card => DownloadAsync(card, cancellationToken)));
        SelectedTheme = Themes.FirstOrDefault(card => card.IsActive) ?? Themes.FirstOrDefault();
    }

    private async Task DownloadAsync(ThemeCardViewModel card, CancellationToken cancellationToken)
    {
        StoreResult<string> result = await _catalog.DownloadThemeAsync(card.Entry, cancellationToken);
        card.OverlayCss = result.Value;
        card.Error = result.Error;
    }

    private bool CanApply() => SelectedTheme?.OverlayCss is not null;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (await ApplySelectedAsync() is ThemeCardViewModel card)
        {
            Status = $"Applied {card.Name}. It loads the next time Steam starts.";
        }
    }

    /// <summary>Only on this explicit click does the app shut Steam down and start it again.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAndRestartAsync(CancellationToken cancellationToken)
    {
        if (await ApplySelectedAsync() is not ThemeCardViewModel card)
        {
            return;
        }

        Status = $"Applied {card.Name}. Restarting Steam...";
        try
        {
            await _restarter.RestartAsync(cancellationToken);
            Status = $"Applied {card.Name}. Steam is starting with it.";
        }
        catch (InvalidOperationException exception)
        {
            Status = $"Applied {card.Name}, but {exception.Message}";
        }
        catch (TimeoutException exception)
        {
            Status = $"Applied {card.Name}, but {exception.Message}";
        }
        catch (Win32Exception exception)
        {
            Status = $"Applied {card.Name}, but Steam could not be started: {exception.Message}";
        }
    }

    /// <summary>Writes the selected theme to the active folder; returns it, or null when that failed.</summary>
    private async Task<ThemeCardViewModel?> ApplySelectedAsync()
    {
        if (SelectedTheme is not { OverlayCss: string overlay } card)
        {
            return null;
        }

        try
        {
            await Task.Run(() => _activator.Activate(card.Entry.Id, overlay));
        }
        catch (IOException exception)
        {
            Status = $"Could not apply {card.Name}: {exception.Message}";
            return null;
        }
        catch (UnauthorizedAccessException exception)
        {
            Status = $"Could not apply {card.Name}: {exception.Message}";
            return null;
        }

        foreach (ThemeCardViewModel theme in Themes)
        {
            theme.IsActive = theme == card;
        }

        return card;
    }
}
