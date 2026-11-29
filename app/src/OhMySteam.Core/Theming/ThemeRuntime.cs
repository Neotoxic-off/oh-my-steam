namespace OhMySteam.Core.Theming;

/// <summary>The trusted files shipped with the app that every active theme needs: the shared base
/// CSS and the layout presets the overlay sits on, the client loader script and the Store/Community web CSS.</summary>
public sealed record ThemeRuntime(string BaseCss, string LayoutCss, string LoaderJs, string WebCss);
