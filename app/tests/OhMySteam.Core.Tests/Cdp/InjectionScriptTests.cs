using System.Text.Json;
using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class InjectionScriptTests
{
    [Fact]
    public void BuildEvaluateParams_PassesCssAsJsonLiteral_NotRawText()
    {
        // CSS that would break a naive string concatenation out of its JS string.
        const string Css = "body{content:\"</script>\\\";alert(1)//\"}";

        string json = InjectionScript.BuildEvaluateParams("(css)=>css", Css);

        using JsonDocument document = JsonDocument.Parse(json);
        string expression = document.RootElement.GetProperty("expression").GetString()!;

        // The CSS appears only as its JSON-encoded literal, never as raw text.
        expression.Should().Contain(JsonSerializer.Serialize(Css));
        expression.Should().StartWith("((css)=>css)(");
        document.RootElement.GetProperty("awaitPromise").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void BuildEvaluateParams_ProducesParseableParams()
    {
        string json = InjectionScript.BuildEvaluateParams("(css)=>css", ":root{--x:1}");

        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("returnByValue").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void BuildWebStyleParams_PassesCssAsJsonLiteral()
    {
        const string Css = "body{content:\"</style>\"}";

        string json = InjectionScript.BuildWebStyleParams(Css);

        using JsonDocument document = JsonDocument.Parse(json);
        string expression = document.RootElement.GetProperty("expression").GetString()!;
        expression.Should().Contain("oms-web");
        expression.Should().Contain(JsonSerializer.Serialize(Css));
    }
}
