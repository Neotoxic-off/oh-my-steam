using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OhMySteam.Core.Theming;

/// <summary>A theme's <c>theme.json</c>: identity and display metadata, validated at the trust boundary.</summary>
public sealed partial record ThemeManifest(
    string Id, string Name, string Version, string Author, string? Description, IReadOnlyList<string> Tags)
{
    /// <summary>Theme ids are lowercase, used as folder names and in the settings channel.</summary>
    [GeneratedRegex(@"^[a-z0-9-]{1,64}\z")]
    public static partial Regex IdPattern();

    /// <summary>Parses and validates a manifest. On failure, <paramref name="manifest"/> is null and
    /// <paramref name="errors"/> lists every problem.</summary>
    public static bool TryParse(string json, out ThemeManifest? manifest, out IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(json);
        manifest = null;
        List<string> problems = [];

        ThemeDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, CoreJsonContext.Default.ThemeDocument);
        }
        catch (JsonException exception)
        {
            errors = [$"theme.json is not valid JSON: {exception.Message}"];
            return false;
        }

        if (document is null)
        {
            errors = ["theme.json is empty."];
            return false;
        }

        string id = document.Id ?? string.Empty;
        if (!IdPattern().IsMatch(id))
        {
            problems.Add("id must match ^[a-z0-9-]{1,64}$.");
        }

        if (string.IsNullOrWhiteSpace(document.Name) || document.Name.Length > 80)
        {
            problems.Add("name must be 1 to 80 characters.");
        }

        if (string.IsNullOrWhiteSpace(document.Version))
        {
            problems.Add("version is required.");
        }

        if (string.IsNullOrWhiteSpace(document.Author))
        {
            problems.Add("author is required.");
        }

        IReadOnlyList<string> tags = document.Tags ?? [];
        if (!tags.All(ThemeTags.Known.Contains) || tags.Distinct(StringComparer.Ordinal).Count() != tags.Count)
        {
            problems.Add($"tags must be distinct values among: {string.Join(", ", ThemeTags.Known)}.");
        }

        if (problems.Count > 0)
        {
            errors = problems;
            return false;
        }

        manifest = new ThemeManifest(id, document.Name!, document.Version!, document.Author!, document.Description, tags);
        errors = [];
        return true;
    }
}
