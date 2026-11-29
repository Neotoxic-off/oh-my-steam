using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.App.ViewModels;

/// <summary>Drives the theme gallery: load the signed catalogue, pick a theme, apply it for the next Steam launch.</summary>
/// <remarks>Thin view glue over <see cref="ThemeCatalogClient"/> and <see cref="ThemeActivator"/>, which carry the tested behaviour.</remarks>
public partial class ThemeGalleryViewModel : ObservableObject
{
    private readonly ThemeCatalogClient _catalog;
    private readonly ThemeActivator _activator;

    public ThemeGalleryViewModel(ThemeCatalogClient catalog, ThemeActivator activator)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(activator);
        _catalog = catalog;
        _activator = activator;
        Status = "Loading themes...";
    }

    public ObservableCollection<ThemeCardViewModel> Themes { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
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

    /// <summary>True once a catalogue loaded with no theme in it.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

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

        await Task.WhenAll(Themes.Select(card => DownloadAsync(card, cancellationToken)));
        SelectedTheme = Themes.FirstOrDefault(card => card.IsActive) ?? Themes.FirstOrDefault();
        IsEmpty = Themes.Count == 0;
        Status = $"{Themes.Count} themes available.";
    }

    private async Task DownloadAsync(ThemeCardViewModel card, CancellationToken cancellationToken)
    {
        StoreResult<string> result = await _catalog.DownloadThemeAsync(card.Entry, cancellationToken);
        card.OverlayCss = result.Value;
        card.Error = result.Error;
    }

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

    private bool CanApply() => SelectedTheme?.OverlayCss is not null;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (SelectedTheme is not { OverlayCss: string overlay } card)
        {
            return;
        }

        try
        {
            await Task.Run(() => _activator.Activate(card.Entry.Id, overlay));
        }
        catch (IOException exception)
        {
            Status = $"Could not apply {card.Name}: {exception.Message}";
            return;
        }
        catch (UnauthorizedAccessException exception)
        {
            Status = $"Could not apply {card.Name}: {exception.Message}";
            return;
        }

        foreach (ThemeCardViewModel theme in Themes)
        {
            theme.IsActive = theme == card;
        }

        Status = $"Applied {card.Name}. Restart Steam to see it.";
    }
}
