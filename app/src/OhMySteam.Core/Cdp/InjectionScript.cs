using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace OhMySteam.Core.Cdp;

/// <summary>Builds the <c>Runtime.evaluate</c> params that run the loader with a theme's CSS.</summary>
/// <remarks>
/// The loader is our own fixed function; the theme CSS is attacker-influenced. The CSS is passed
/// as a JSON-encoded string literal, so it can never break out of the string and become code — no
/// theme data is ever concatenated into the script as raw text.
/// </remarks>
public static class InjectionScript
{
    /// <summary>Builds the params JSON for <c>Runtime.evaluate</c> that calls <paramref name="loaderJs"/>
    /// (a function expression) with <paramref name="themeCss"/> as its argument.</summary>
    public static string BuildEvaluateParams(string loaderJs, string themeCss)
    {
        ArgumentException.ThrowIfNullOrEmpty(loaderJs);
        ArgumentNullException.ThrowIfNull(themeCss);

        // JsonSerializer.Serialize(css) yields a valid JS string literal (quotes and escapes handled),
        // so the CSS becomes data inside the call, never executable text.
        string cssLiteral = JsonSerializer.Serialize(themeCss);
        string expression = $"({loaderJs})({cssLiteral})";

        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("expression", expression);
            writer.WriteBoolean("returnByValue", true);
            writer.WriteBoolean("awaitPromise", true);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
