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
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using OhMySteam.App.ViewModels;
using OhMySteam.Core.Install;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;
using OhMySteam.Windows;
using Windows.Foundation;
using Windows.Graphics;

namespace OhMySteam.App;

/// <summary>The installer/manager window. Code-behind wires the view models and drives the preview WebView2.</summary>
public sealed partial class MainWindow : Window
{
    private const string PreviewHost = "oms-preview.example";
    private const string PreviewUrl = "https://" + PreviewHost + "/preview.html";
    private const string SigningKeyResource = "OhMySteam.App.signing-key.pub";


    // Thumbnail stand-ins for colours a theme does not set (also used in MainWindow.xaml).
    private const string NeutralAccent = "#5b6cff";
    private const string NeutralView = "#1a1b1e";

    /// <summary>The window's size in view pixels, as in the design mockup.</summary>
    private static readonly (int Width, int Height) DesignSize = (1280, 800);

    /// <summary>The restart waits up to 60 checks of 0.5 s (30 s) for Steam to exit.</summary>
    private static readonly TimeSpan SteamExitPoll = TimeSpan.FromMilliseconds(500);
    private const int SteamExitPolls = 60;

    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(30);

    // One client and key for the app's lifetime.
    private static readonly HttpClient Http = new() { Timeout = HttpTimeout };
    private static readonly ECDsa StoreKey = LoadStoreKey();

    private bool _previewReady;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(AppFile(Path.Combine("Assets", "app.ico")));
        WindowsFileSystem fileSystem = new WindowsFileSystem();
        RegistrySteamLocator locator = new RegistrySteamLocator();
        WindowsSteamProcess steam = new WindowsSteamProcess();
        ViewModel = new MainViewModel(new SteamInstaller(fileSystem, locator), steam, AppFile("version.dll"), Elevation.IsElevated());

        ThemeActivator activator = new ThemeActivator(fileSystem, ActiveDirectory(), LoadRuntime());
        SteamRestarter restarter = new SteamRestarter(steam, locator, SteamExitPoll, SteamExitPolls);
        Gallery = new ThemeGalleryViewModel(new ThemeCatalogClient(Http, StoreKey), activator, restarter);
        Gallery.PropertyChanged += OnGalleryPropertyChanged;

        Root.Loaded += OnRootLoaded;
        HeaderActions.SizeChanged += (_, _) => UpdateTitleBarPassthrough();
        AppTitleBar.SizeChanged += (_, _) => UpdateTitleBarPassthrough();
        Activated += OnActivated;

        Preview.Loaded += OnPreviewLoaded;
        Gallery.LoadCommand.Execute(null);
    }

    public MainViewModel ViewModel { get; }

    public ThemeGalleryViewModel Gallery { get; }

    /// <summary>Brush for a <c>#rrggbb</c> colour (the only form <see cref="ThemePalette.ExtractSwatches"/> returns).</summary>
    public static SolidColorBrush SwatchBrush(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        byte red = byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte green = byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte blue = byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new SolidColorBrush(ColorHelper.FromArgb(255, red, green, blue));
    }

    /// <summary>A theme's colour for one role, or <paramref name="fallback"/> when the theme does not set it.</summary>
    public static SolidColorBrush SwatchOr(string? hex, string fallback) => SwatchBrush(hex ?? fallback);

    /// <summary>The thumbnail's hero art: the theme's accent fading into its content surface.</summary>
    public static LinearGradientBrush HeroBrush(ThemeSwatches swatches)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        LinearGradientBrush brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = SwatchOr(swatches.Accent, NeutralAccent).Color, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = SwatchOr(swatches.View, NeutralView).Color, Offset = 1 });
        return brush;
    }

    public static SolidColorBrush CardBorder(bool isSelected) =>
        (SolidColorBrush)Application.Current.Resources[isSelected ? "ShellAccentBrush" : "ShellStrokeBrush"];

    public static SolidColorBrush PillBackground(HookHealth health) => SwatchBrush(health switch
    {
        HookHealth.Good => "#14261c",
        HookHealth.Warning => "#2b2410",
        _ => "#2d1416",
    });

    public static SolidColorBrush PillForeground(HookHealth health) => SwatchBrush(health switch
    {
        HookHealth.Good => "#9fe0b5",
        HookHealth.Warning => "#f5d38a",
        _ => "#f4a6a6",
    });

    public static SolidColorBrush PillDot(HookHealth health) => SwatchBrush(health switch
    {
        HookHealth.Good => "#4ade80",
        HookHealth.Warning => "#f59e0b",
        _ => "#ef4444",
    });

    public static Visibility VisibleIfText(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private static string AppFile(string name) => Path.Combine(AppContext.BaseDirectory, name);

    private static string AssetsDirectory() => AppFile("Assets");

    /// <summary>The folder the in-Steam loader reads at Steam start.</summary>
    private static string ActiveDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "oh-my-steam", "active");

    private static ThemeRuntime LoadRuntime() => new(
        File.ReadAllText(Path.Combine(AssetsDirectory(), "_base.css")),
        File.ReadAllText(Path.Combine(AssetsDirectory(), "_layout.css")),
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

    /// <summary>Opens at the design size, scaled to the monitor's DPI (AppWindow sizes are physical pixels).</summary>
    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        double scale = Root.XamlRoot.RasterizationScale;
        AppWindow.Resize(new SizeInt32((int)(DesignSize.Width * scale), (int)(DesignSize.Height * scale)));
        AppTitleBar.Padding = new Thickness(16, 0, AppWindow.TitleBar.RightInset / scale, 0);
    }

    /// <summary>The header is the drag region; its action buttons must stay clickable.</summary>
    private void UpdateTitleBarPassthrough()
    {
        if (HeaderActions.XamlRoot is not XamlRoot root)
        {
            return;
        }

        double scale = root.RasterizationScale;
        Rect bounds = HeaderActions.TransformToVisual(null).TransformBounds(
            new Rect(0, 0, HeaderActions.ActualWidth, HeaderActions.ActualHeight));
        RectInt32 actions = new RectInt32(
            (int)(bounds.X * scale), (int)(bounds.Y * scale), (int)(bounds.Width * scale), (int)(bounds.Height * scale));
        InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Passthrough, [actions]);
    }

    /// <summary>Steam may have started or stopped while the window was in the background.</summary>
    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            ViewModel.RefreshCommand.Execute(null);
        }
    }

    // Filtering empties the list for a moment; keep the selected theme rather than clearing it.
    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeList.SelectedItem is ThemeCardViewModel card)
        {
            Gallery.SelectedTheme = card;
        }
    }

    private async void OnPreviewViewChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        await ShowPreviewViewAsync();

    private async void OnGalleryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThemeGalleryViewModel.SelectedTheme))
        {
            await ShowPreviewAsync(Gallery.SelectedTheme);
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
        // Only the preview page itself may load (see NavigationStarting); a failed or cancelled
        // navigation, e.g. a file dropped on the view, leaves the loaded page in place.
        if (!args.IsSuccess)
        {
            return;
        }

        _previewReady = true;
        await ShowPreviewViewAsync();
        await ShowPreviewAsync(Gallery.SelectedTheme);
    }

    /// <summary>Puts a theme's overlay (none for null) into the preview's style element. The CSS travels as a JSON
    /// string literal, so it can never be read as script or markup.</summary>
    private async Task ShowPreviewAsync(ThemeCardViewModel? theme)
    {
        if (!_previewReady)
        {
            return;
        }

        string css = theme?.OverlayCss ?? string.Empty;
        await RunPreviewScriptAsync($"window.omsSetTheme({JsonSerializer.Serialize(css)});");
    }

    private async Task RunPreviewScriptAsync(string script)
    {
        try
        {
            await Preview.CoreWebView2.ExecuteScriptAsync(script);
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

    /// <summary>Switches the mock to the page picked under the preview; the tag is one of our own constants.</summary>
    private async Task ShowPreviewViewAsync()
    {
        if (!_previewReady || PreviewViews.SelectedItem is not { Tag: string view })
        {
            return;
        }

        await RunPreviewScriptAsync($"window.omsSetView({JsonSerializer.Serialize(view)});");
    }

    private void ShowPreviewError(Exception exception) =>
        Gallery.Status = $"Preview unavailable: {exception.Message}";
}
