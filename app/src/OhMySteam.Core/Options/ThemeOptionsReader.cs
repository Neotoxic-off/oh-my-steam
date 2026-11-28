using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OhMySteam.Core.Options;

/// <summary>Parses and validates a theme's settings manifest at the trust boundary.</summary>
public static partial class ThemeOptionsReader
{
    [GeneratedRegex("^[a-z0-9-]{1,64}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColor();

    /// <summary>Reads a manifest; on failure returns false with every problem listed.</summary>
    public static bool TryParse(string json, out ThemeOptionsManifest? manifest, out IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(json);
        manifest = null;

        ThemeOptionsDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, CoreJsonContext.Default.ThemeOptionsDocument);
        }
        catch (JsonException exception)
        {
            errors = [$"manifest is not valid JSON: {exception.Message}"];
            return false;
        }

        List<string> problems = [];
        HashSet<string> optionIds = new(StringComparer.Ordinal);
        List<OptionSection> sections = [];

        foreach (SectionDocument section in document?.Sections ?? [])
        {
            if (string.IsNullOrWhiteSpace(section.Title))
            {
                problems.Add("a section is missing its title.");
            }

            List<ThemeOption> options = [];
            foreach (OptionDocument option in section.Options ?? [])
            {
                ThemeOption? parsed = ReadOption(option, optionIds, problems);
                if (parsed is not null)
                {
                    options.Add(parsed);
                }
            }

            sections.Add(new OptionSection(section.Title ?? string.Empty, options));
        }

        if (problems.Count > 0)
        {
            errors = problems;
            return false;
        }

        manifest = new ThemeOptionsManifest(sections);
        errors = [];
        return true;
    }

    private static ThemeOption? ReadOption(OptionDocument option, HashSet<string> seenIds, List<string> problems)
    {
        string id = option.Id ?? string.Empty;
        if (!IdPattern().IsMatch(id))
        {
            problems.Add($"option id '{id}' must match ^[a-z0-9-]{{1,64}}$.");
            return null;
        }

        if (!seenIds.Add(id))
        {
            problems.Add($"duplicate option id '{id}'.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(option.Label))
        {
            problems.Add($"option '{id}' is missing its label.");
        }

        if (!TryReadType(option.Type, out ThemeOptionType type))
        {
            problems.Add($"option '{id}' has an unknown type '{option.Type}'.");
            return null;
        }

        IReadOnlyList<OptionValue> values = ReadValues(option, type, id, problems);
        ValidateDefault(option, type, id, values, problems);

        return new ThemeOption(id, option.Label ?? string.Empty, type, option.Default ?? string.Empty,
            option.Variable, option.Css, values);
    }

    private static bool TryReadType(string? raw, out ThemeOptionType type)
    {
        switch (raw)
        {
            case "toggle":
                type = ThemeOptionType.Toggle;
                return true;
            case "color":
                type = ThemeOptionType.Color;
                return true;
            case "select":
                type = ThemeOptionType.Select;
                return true;
            default:
                type = default;
                return false;
        }
    }

    private static List<OptionValue> ReadValues(
        OptionDocument option, ThemeOptionType type, string id, List<string> problems)
    {
        List<OptionValue> values = [];
        if (type != ThemeOptionType.Select)
        {
            return values;
        }

        HashSet<string> valueIds = new(StringComparer.Ordinal);
        foreach (ValueDocument value in option.Values ?? [])
        {
            string valueId = value.Id ?? string.Empty;
            if (!IdPattern().IsMatch(valueId) || !valueIds.Add(valueId))
            {
                problems.Add($"option '{id}' has an invalid or duplicate choice id '{valueId}'.");
                continue;
            }

            values.Add(new OptionValue(valueId, value.Label ?? string.Empty, value.Css));
        }

        if (values.Count < 2)
        {
            problems.Add($"select option '{id}' needs at least two choices.");
        }

        return values;
    }

    private static void ValidateDefault(
        OptionDocument option, ThemeOptionType type, string id, IReadOnlyList<OptionValue> values, List<string> problems)
    {
        string fallback = option.Default ?? string.Empty;
        switch (type)
        {
            case ThemeOptionType.Toggle:
                if (fallback is not ("on" or "off"))
                {
                    problems.Add($"toggle '{id}' default must be 'on' or 'off'.");
                }

                if (string.IsNullOrEmpty(option.Css))
                {
                    problems.Add($"toggle '{id}' needs css to apply when on.");
                }

                break;
            case ThemeOptionType.Color:
                if (string.IsNullOrEmpty(option.Variable) || !option.Variable.StartsWith("--", StringComparison.Ordinal))
                {
                    problems.Add($"color '{id}' needs a CSS variable starting with '--'.");
                }

                if (!HexColor().IsMatch(fallback))
                {
                    problems.Add($"color '{id}' default must be a hex colour.");
                }

                break;
            case ThemeOptionType.Select:
                bool known = false;
                foreach (OptionValue value in values)
                {
                    if (value.Id == fallback)
                    {
                        known = true;
                        break;
                    }
                }

                if (!known)
                {
                    problems.Add($"select '{id}' default '{fallback}' is not one of its choices.");
                }

                break;
            default:
                break;
        }
    }
}
