using System;
using System.IO;
using Microsoft.UI.Xaml;
using OhMySteam.App.ViewModels;
using OhMySteam.Core.Install;
using OhMySteam.Windows;

namespace OhMySteam.App;

/// <summary>The installer/manager window. Code-behind only wires the view model.</summary>
public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }

    public MainWindow()
    {
        InitializeComponent();
        SteamInstaller installer = new SteamInstaller(new WindowsFileSystem(), new RegistrySteamLocator());
        ViewModel = new MainViewModel(installer, LoaderSourcePath(), Elevation.IsElevated());
    }

    /// <summary>The loader DLL shipped beside the app.</summary>
    private static string LoaderSourcePath() =>
        Path.Combine(AppContext.BaseDirectory, "version.dll");
}
