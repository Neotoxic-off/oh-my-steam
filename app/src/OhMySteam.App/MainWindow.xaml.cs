using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using OhMySteam.App.ViewModels;
using OhMySteam.Core.Install;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;
using OhMySteam.Windows;

namespace OhMySteam.App;

/// <summary>The installer/manager window. Code-behind wires the view models and drives the preview WebView2.</summary>
public sealed partial class MainWindow : Window
{
    private const string PreviewHost = "oms-preview.example";
    private const string PreviewUrl = "https://" + PreviewHost + "/preview.html";
    private const string SigningKeyResource = "OhMySteam.App.signing-key.pub";

    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(30);

    // One client and key for the app's lifetime.
    private static readonly HttpClient Http = new() { Timeout = HttpTimeout };
    private static readonly ECDsa StoreKey = LoadStoreKey();

    private bool _previewReady;

    public MainWindow()
    {
        InitializeComponent();
        WindowsFileSystem fileSystem = new WindowsFileSystem();
        SteamInstaller installer = new SteamInstaller(fileSystem, new RegistrySteamLocator());
        ViewModel = new MainViewModel(installer, AppFile("version.dll"), Elevation.IsElevated());

        ThemeActivator activator = new ThemeActivator(fileSystem, ActiveDirectory(), LoadRuntime());
        Gallery = new ThemeGalleryViewModel(new ThemeCatalogClient(Http, StoreKey), activator);
        Gallery.PropertyChanged += OnGalleryPropertyChanged;

        Preview.Loaded += OnPreviewLoaded;
        Gallery.LoadCommand.Execute(null);
    }

    public MainViewModel ViewModel { get; }

    public ThemeGalleryViewModel Gallery { get; }

    /// <summary>Brush for a <c>#rrggbb</c> swatch (the only form <see cref="ThemePalette.ExtractSwatches"/> returns).</summary>
    public static SolidColorBrush SwatchBrush(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        byte red = byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte green = byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte blue = byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new SolidColorBrush(ColorHelper.FromArgb(255, red, green, blue));
    }

    public static Visibility VisibleIfText(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private static string AppFile(string name) => Path.Combine(AppContext.BaseDirectory, name);

    private static string AssetsDirectory() => AppFile("Assets");

    /// <summary>The folder the in-Steam loader reads at Steam start.</summary>
    private static string ActiveDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "oh-my-steam", "active");

    private static ThemeRuntime LoadRuntime() => new(
        File.ReadAllText(Path.Combine(AssetsDirectory(), "_base.css")),
        File.ReadAllText(Path.Combine(AssetsDirectory(), "loader.js")),
        File.ReadAllText(Path.Combine(AssetsDirectory(), "web.css")));

    private static ECDsa LoadStoreKey()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SigningKeyResource)
            ?? throw new InvalidOperationException($"Embedded resource {SigningKeyResource} is missing.");
        using StreamReader reader = new StreamReader(stream);
        ECDsa key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(reader.ReadToEnd().Trim()), out _);
        return key;
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Gallery.SelectedTheme = ThemeList.SelectedItem as ThemeCardViewModel;

    private async void OnGalleryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThemeGalleryViewModel.SelectedTheme))
        {
            await ShowPreviewAsync();
        }
    }

    /// <summary>WebView2 reports a missing or broken runtime as a COMException, and a closed or
    /// uninitialized control as an InvalidOperationException; either leaves the preview off.</summary>
    private async void OnPreviewLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await InitializePreviewAsync();
        }
        catch (COMException exception)
        {
            ShowPreviewError(exception);
        }
        catch (InvalidOperationException exception)
        {
            ShowPreviewError(exception);
        }
    }

    private async Task InitializePreviewAsync()
    {
        await Preview.EnsureCoreWebView2Async();
        CoreWebView2 core = Preview.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsWebMessageEnabled = false;
        core.SetVirtualHostNameToFolderMapping(PreviewHost, AssetsDirectory(), CoreWebView2HostResourceAccessKind.DenyCors);
        core.NavigationStarting += (_, args) => args.Cancel = args.Uri != PreviewUrl;
        core.FrameNavigationStarting += (_, args) => args.Cancel = true;
        core.NewWindowRequested += (_, args) => args.Handled = true;
        core.NavigationCompleted += OnPreviewNavigationCompleted;
        core.Navigate(PreviewUrl);
    }

    private async void OnPreviewNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        _previewReady = args.IsSuccess;
        await ShowPreviewAsync();
    }

    /// <summary>Puts the selected overlay into the preview's style element. The CSS travels as a JSON
    /// string literal, so it can never be read as script or markup.</summary>
    private async Task ShowPreviewAsync()
    {
        if (!_previewReady)
        {
            return;
        }

        string css = Gallery.SelectedTheme?.OverlayCss ?? string.Empty;
        try
        {
            await Preview.CoreWebView2.ExecuteScriptAsync($"window.omsSetTheme({JsonSerializer.Serialize(css)});");
        }
        catch (COMException exception)
        {
            ShowPreviewError(exception);
        }
        catch (InvalidOperationException exception)
        {
            ShowPreviewError(exception);
        }
    }

    private void ShowPreviewError(Exception exception) =>
        Gallery.Status = $"Preview unavailable: {exception.Message}";
}
