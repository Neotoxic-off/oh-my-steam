using System;
using System.Collections.Generic;
using System.IO;
using OhMySteam.Core.Options;
using OhMySteam.Core.Theming;

// Validates every theme in a themes/ directory: theme.json must be a valid manifest and theme.css
// must pass the sanitizer. Exits non-zero if any theme fails, so CI blocks an unsafe submission.
//
//   theme-lint <themes-dir>

if (args is not [string themesDir] || !Directory.Exists(themesDir))
{
    Console.Error.WriteLine("usage: theme-lint <themes-dir>");
    return 2;
}

int failures = 0;
foreach (string dir in Directory.EnumerateDirectories(themesDir))
{
    string id = Path.GetFileName(dir);
    string manifestPath = Path.Combine(dir, "theme.json");
    string cssPath = Path.Combine(dir, "theme.css");

    if (!File.Exists(manifestPath) || !File.Exists(cssPath))
    {
        Console.Error.WriteLine($"{id}: missing theme.json or theme.css");
        failures++;
        continue;
    }

    bool themeOk = true;
    if (!ThemeManifest.TryParse(File.ReadAllText(manifestPath), out _, out IReadOnlyList<string> manifestErrors))
    {
        foreach (string error in manifestErrors)
        {
            Console.Error.WriteLine($"{id}: theme.json: {error}");
        }

        themeOk = false;
    }

    CssSanitizeResult result = CssSanitizer.Inspect(File.ReadAllText(cssPath));
    if (!result.IsSafe)
    {
        foreach (CssViolation violation in result.Violations)
        {
            Console.Error.WriteLine($"{id}: theme.css[{violation.Index}] {violation.Rule}: {violation.Detail}");
        }

        themeOk = false;
    }

    // options.json is optional; when present it must be a valid settings manifest whose CSS is safe.
    string optionsPath = Path.Combine(dir, "options.json");
    if (File.Exists(optionsPath))
    {
        if (ThemeOptionsReader.TryParse(File.ReadAllText(optionsPath), out ThemeOptionsManifest? options, out IReadOnlyList<string> optionErrors))
        {
            foreach (string css in OptionCss(options!))
            {
                CssSanitizeResult optionResult = CssSanitizer.Inspect(css);
                if (!optionResult.IsSafe)
                {
                    Console.Error.WriteLine($"{id}: options.json css[{optionResult.Violations[0].Index}] {optionResult.Violations[0].Rule}");
                    themeOk = false;
                }
            }
        }
        else
        {
            foreach (string error in optionErrors)
            {
                Console.Error.WriteLine($"{id}: options.json: {error}");
            }

            themeOk = false;
        }
    }

    if (themeOk)
    {
        Console.WriteLine($"{id}: ok");
    }
    else
    {
        failures++;
    }
}

if (failures > 0)
{
    Console.Error.WriteLine($"{failures} theme(s) failed validation.");
    return 1;
}

Console.WriteLine("All themes passed validation.");
return 0;

static IEnumerable<string> OptionCss(ThemeOptionsManifest manifest)
{
    foreach (OptionSection section in manifest.Sections)
    {
        foreach (ThemeOption option in section.Options)
        {
            if (option.Css is { } css)
            {
                yield return css;
            }

            foreach (OptionValue value in option.Values)
            {
                if (value.Css is { } valueCss)
                {
                    yield return valueCss;
                }
            }
        }
    }
}
