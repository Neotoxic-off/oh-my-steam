using System;
using System.IO;
using OhMySteam.Core.Install;

namespace OhMySteam.Core.Theming;

/// <summary>Writes the active theme files that the in-Steam loader reads at the next Steam launch.</summary>
public sealed class ThemeActivator
{
    public const string ThemeFile = "theme.css";
    public const string LoaderFile = "loader.js";
    public const string WebFile = "web.css";
    public const string IdFile = "theme.id";

    private const string TempSuffix = ".tmp";

    private readonly IFileSystem _fileSystem;
    private readonly string _activeDirectory;
    private readonly ThemeRuntime _runtime;

    public ThemeActivator(IFileSystem fileSystem, string activeDirectory, ThemeRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrEmpty(activeDirectory);
        ArgumentNullException.ThrowIfNull(runtime);
        _fileSystem = fileSystem;
        _activeDirectory = activeDirectory;
        _runtime = runtime;
    }

    /// <summary>Makes <paramref name="overlayCss"/> (on top of the shared base and layout presets) the active theme.</summary>
    public void Activate(string themeId, string overlayCss)
    {
        ArgumentNullException.ThrowIfNull(themeId);
        ArgumentNullException.ThrowIfNull(overlayCss);
        if (!ThemeManifest.IdPattern().IsMatch(themeId))
        {
            throw new ArgumentException("Theme id is not valid.", nameof(themeId));
        }

        if (!CssSanitizer.Inspect(overlayCss).IsSafe)
        {
            throw new ArgumentException("Theme CSS did not pass the CSS filter.", nameof(overlayCss));
        }

        _fileSystem.CreateDirectory(_activeDirectory);
        Replace(ThemeFile, _runtime.BaseCss + "\n" + _runtime.LayoutCss + "\n" + overlayCss);
        Replace(LoaderFile, _runtime.LoaderJs);
        Replace(WebFile, _runtime.WebCss);
        Replace(IdFile, themeId);
    }

    /// <summary>The id of the active theme, or null when none was applied yet.</summary>
    public string? ReadActiveThemeId() =>
        _fileSystem.TryReadAllText(Path.Combine(_activeDirectory, IdFile), out string? id) ? id.Trim() : null;

    /// <summary>Writes beside the target, then moves over it, so Steam never reads a half-written file.</summary>
    private void Replace(string fileName, string contents)
    {
        string target = Path.Combine(_activeDirectory, fileName);
        string temp = target + TempSuffix;
        _fileSystem.WriteAllText(temp, contents);
        _fileSystem.MoveFile(temp, target, overwrite: true);
    }
}
