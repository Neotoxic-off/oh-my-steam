using System.Linq;
using AwesomeAssertions;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Theming;

public sealed class CssSanitizerTests
{
    [Theory]
    [InlineData(":root { --bg: #0a0a0a; } body { background: var(--bg); }")]
    [InlineData(".x { background-image: url(data:image/png;base64,AAAA); }")]
    [InlineData("@font-face { font-family: X; src: url(\"data:font/woff2;base64,AA\"); }")]
    [InlineData(".x { background: url(); }")]
    [InlineData("a:hover { color: red; } /* url(https://evil) in a comment is ignored */")]
    [InlineData(".x { content: \"@import not a rule in a string\"; }")]
    [InlineData("input[type=\"text\"] { color: red; }")]
    [InlineData(".x { background: image-set(url(data:image/webp;base64,AA) 1x); }")]
    public void Inspect_WithSafeCss_ReportsNoViolations(string css)
    {
        CssSanitizeResult result = CssSanitizer.Inspect(css);

        result.IsSafe.Should().BeTrue(because: string.Join(", ", result.Violations.Select(v => v.Rule)));
        result.Violations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("@import url(https://evil.example/x.css);", "import")]
    [InlineData("@IMPORT 'x.css';", "import")]
    [InlineData(".x { background: url(https://evil.example/pixel.png); }", "remote-url")]
    [InlineData(".x { background: url('//evil.example/a'); }", "remote-url")]
    [InlineData("@font-face { src: url(https://evil.example/f.woff2); }", "remote-url")]
    [InlineData(".x { background: image-set(\"https://evil.example/a.png\" 1x); }", "remote-url")]
    [InlineData("input[value^=a] { background: url(data:image/png;base64,A); }", "attribute-exfil")]
    [InlineData("input[VALUE] { color: red; }", "attribute-exfil")]
    [InlineData("a[href*=\"login\"] { color: red; }", "attribute-exfil")]
    [InlineData(".x { behavior: url(data:x); }", "script-property")]
    [InlineData(".x { -moz-binding: url(data:x); }", "script-property")]
    [InlineData(".x { width: expression(alert(1)); }", "expression")]
    public void Inspect_WithUnsafeCss_ReportsTheExpectedRule(string css, string expectedRule)
    {
        CssSanitizeResult result = CssSanitizer.Inspect(css);

        result.IsSafe.Should().BeFalse();
        result.Violations.Select(v => v.Rule).Should().Contain(expectedRule);
    }

    [Fact]
    public void Inspect_WithEscapeObfuscatedImport_StillCatchesIt()
    {
        // "\69 mport" decodes to "import".
        CssSanitizeResult result = CssSanitizer.Inspect("@\\69 mport 'x.css';");

        result.Violations.Select(v => v.Rule).Should().Contain("import");
    }

    [Fact]
    public void Inspect_WithEscapeObfuscatedValueSelector_StillCatchesIt()
    {
        // "\76 alue" decodes to "value".
        CssSanitizeResult result = CssSanitizer.Inspect("input[\\76 alue^=a] { color: red; }");

        result.Violations.Select(v => v.Rule).Should().Contain("attribute-exfil");
    }

    [Fact]
    public void Inspect_WithCssOverSizeLimit_RejectsBeforeScanning()
    {
        string huge = new('a', CssSanitizer.MaxBytes + 1);

        CssSanitizeResult result = CssSanitizer.Inspect(huge);

        result.IsSafe.Should().BeFalse();
        result.Violations.Should().ContainSingle().Which.Rule.Should().Be("too-large");
    }

    [Fact]
    public void Inspect_ReportsEveryViolation_NotJustTheFirst()
    {
        CssSanitizeResult result = CssSanitizer.Inspect(
            "@import 'a'; .x { background: url(https://evil/a); } input[value^=b] { color: red; }");

        result.Violations.Select(v => v.Rule).Should()
            .Contain(["import", "remote-url", "attribute-exfil"]);
    }
}
