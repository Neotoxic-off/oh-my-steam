using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OhMySteam.Core.Theming;

/// <summary>
/// Inspects theme CSS for the ways plain CSS can still attack a logged-in Steam client: remote
/// resource loads that leak the user's IP and timing, attribute-value selectors that exfiltrate
/// typed secrets, and the legacy script vectors. It fails closed — any violation rejects the theme.
/// </summary>
/// <remarks>
/// This is a scanner, not a set of regexes: it skips comments and strings, and decodes CSS escape
/// sequences in identifiers, so an attacker cannot hide <c>@import</c> or <c>[value</c> behind a
/// comment, a string boundary or <c>\76 alue</c>.
/// </remarks>
public static class CssSanitizer
{
    /// <summary>Largest theme CSS accepted, in UTF-8 bytes.</summary>
    public const int MaxBytes = 256 * 1024;

    private static readonly HashSet<string> ForbiddenProperties =
        new(StringComparer.OrdinalIgnoreCase) { "behavior", "binding", "-moz-binding" };

    /// <summary>Inspects <paramref name="css"/> and reports every violation found.</summary>
    public static CssSanitizeResult Inspect(string css)
    {
        ArgumentNullException.ThrowIfNull(css);

        List<CssViolation> violations = [];
        if (Encoding.UTF8.GetByteCount(css) > MaxBytes)
        {
            violations.Add(new CssViolation("too-large", 0, $"CSS exceeds {MaxBytes} bytes."));
            return CssSanitizeResult.Rejected(violations);
        }

        Scanner scanner = new Scanner(css, violations);
        scanner.Run();
        return violations.Count == 0 ? CssSanitizeResult.Safe : CssSanitizeResult.Rejected(violations);
    }

    private sealed class Scanner(string css, List<CssViolation> violations)
    {
        private int _index;

        public void Run()
        {
            while (_index < css.Length)
            {
                char c = css[_index];
                switch (c)
                {
                    case '/' when Peek(1) == '*':
                        SkipComment();
                        break;
                    case '"' or '\'':
                        SkipString(c);
                        break;
                    case '@':
                        ReadAtRule();
                        break;
                    case '[':
                        ReadAttributeSelector();
                        break;
                    case '\\':
                        _index += 2; // a top-level escape: step over the escaped char
                        break;
                    default:
                        if (IsIdentStart(c))
                        {
                            ReadIdentifierOrFunction();
                        }
                        else
                        {
                            _index++;
                        }

                        break;
                }
            }
        }

        private char Peek(int ahead)
        {
            int at = _index + ahead;
            return at < css.Length ? css[at] : '\0';
        }

        private void SkipComment()
        {
            _index += 2;
            while (_index < css.Length && !(css[_index] == '*' && Peek(1) == '/'))
            {
                _index++;
            }

            _index = Math.Min(css.Length, _index + 2);
        }

        private void SkipString(char quote)
        {
            _index++;
            while (_index < css.Length)
            {
                char c = css[_index];
                if (c == '\\')
                {
                    _index += 2;
                    continue;
                }

                _index++;
                if (c == quote)
                {
                    break;
                }
            }
        }

        private void ReadAtRule()
        {
            int start = _index;
            _index++; // '@'
            string name = ReadIdentifier();
            if (name.Equals("import", StringComparison.OrdinalIgnoreCase))
            {
                violations.Add(new CssViolation("import", start, "@import is not allowed."));
            }
        }

        private void ReadAttributeSelector()
        {
            int start = _index;
            _index++; // '['
            SkipWhitespace();
            string name = ReadIdentifier();
            SkipWhitespace();
            string op = ReadAttributeOperator();

            if (name.Equals("value", StringComparison.OrdinalIgnoreCase))
            {
                violations.Add(new CssViolation("attribute-exfil", start,
                    "Attribute selectors on 'value' can leak typed input."));
            }
            else if (op is "*=" or "^=" or "$=")
            {
                violations.Add(new CssViolation("attribute-exfil", start,
                    $"Substring attribute selector '{op}' can leak typed input."));
            }

            // Consume to the closing bracket, honouring quoted values.
            while (_index < css.Length && css[_index] != ']')
            {
                char c = css[_index];
                if (c is '"' or '\'')
                {
                    SkipString(c);
                }
                else
                {
                    _index++;
                }
            }

            if (_index < css.Length)
            {
                _index++; // ']'
            }
        }

        private string ReadAttributeOperator()
        {
            if (_index >= css.Length)
            {
                return string.Empty;
            }

            char c = css[_index];
            if (c is '*' or '^' or '$' or '~' or '|' && Peek(1) == '=')
            {
                string op = css.Substring(_index, 2);
                _index += 2;
                return op;
            }

            if (c == '=')
            {
                _index++;
                return "=";
            }

            return string.Empty;
        }

        private void ReadIdentifierOrFunction()
        {
            int start = _index;
            string name = ReadIdentifier();
            SkipWhitespace();

            if (_index < css.Length && css[_index] == '(')
            {
                _index++; // '('
                if (Is(name, "url"))
                {
                    ReadUrlArgument(start);
                }
                else if (Is(name, "image-set") || Is(name, "-webkit-image-set"))
                {
                    ReadImageSet();
                }
                else if (Is(name, "expression"))
                {
                    violations.Add(new CssViolation("expression", start,
                        "CSS expression() is not allowed."));
                }

                return;
            }

            // Property position: a forbidden property name followed by a colon.
            if (_index < css.Length && css[_index] == ':'
                && ForbiddenProperties.Contains(name))
            {
                violations.Add(new CssViolation("script-property", start,
                    $"The '{name}' property can run script."));
            }
        }

        private void ReadUrlArgument(int ruleStart)
        {
            SkipWhitespace();
            string target;
            if (_index < css.Length && css[_index] is '"' or '\'')
            {
                target = ReadStringValue(css[_index]);
            }
            else
            {
                int begin = _index;
                while (_index < css.Length && css[_index] != ')')
                {
                    _index++;
                }

                target = css[begin.._index].Trim();
            }

            if (_index < css.Length && css[_index] == ')')
            {
                _index++;
            }

            ValidateResourceUrl(target, ruleStart);
        }

        private void ReadImageSet()
        {
            int depth = 1;
            while (_index < css.Length && depth > 0)
            {
                char c = css[_index];
                switch (c)
                {
                    case '(':
                        depth++;
                        _index++;
                        break;
                    case ')':
                        depth--;
                        _index++;
                        break;
                    case '"' or '\'':
                        int at = _index;
                        string value = ReadStringValue(c);
                        ValidateResourceUrl(value, at); // a bare string in image-set is a URL
                        break;
                    case 'u' or 'U' when MatchesUrlCall():
                        int urlStart = _index;
                        _index += 4; // "url("
                        ReadUrlArgument(urlStart);
                        break;
                    default:
                        _index++;
                        break;
                }
            }
        }

        private static bool Is(string name, string keyword) =>
            name.Equals(keyword, StringComparison.OrdinalIgnoreCase);

        private bool MatchesUrlCall() =>
            _index + 3 < css.Length
            && css[_index + 1] is 'r' or 'R'
            && css[_index + 2] is 'l' or 'L'
            && css[_index + 3] == '(';

        private void ValidateResourceUrl(string target, int ruleStart)
        {
            string trimmed = target.Trim();
            if (trimmed.Length == 0)
            {
                return; // url() with no target loads nothing
            }

            if (!trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                violations.Add(new CssViolation("remote-url", ruleStart,
                    "Only data: URLs are allowed; embed assets at install time."));
            }
        }

        private string ReadStringValue(char quote)
        {
            StringBuilder builder = new StringBuilder();
            _index++; // opening quote
            while (_index < css.Length)
            {
                char c = css[_index];
                if (c == '\\')
                {
                    builder.Append(DecodeEscape());
                    continue;
                }

                _index++;
                if (c == quote)
                {
                    break;
                }

                builder.Append(c);
            }

            return builder.ToString();
        }

        private string ReadIdentifier()
        {
            StringBuilder builder = new StringBuilder();
            while (_index < css.Length)
            {
                char c = css[_index];
                if (c == '\\')
                {
                    builder.Append(DecodeEscape());
                    continue;
                }

                if (!IsIdentChar(c))
                {
                    break;
                }

                builder.Append(c);
                _index++;
            }

            return builder.ToString();
        }

        private string DecodeEscape()
        {
            _index++; // backslash
            if (_index >= css.Length)
            {
                return string.Empty;
            }

            if (!Uri.IsHexDigit(css[_index]))
            {
                char literal = css[_index];
                _index++;
                return literal.ToString();
            }

            int begin = _index;
            int count = 0;
            while (_index < css.Length && count < 6 && Uri.IsHexDigit(css[_index]))
            {
                _index++;
                count++;
            }

            int code = int.Parse(css[begin.._index], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (_index < css.Length && char.IsWhiteSpace(css[_index]))
            {
                _index++; // one trailing whitespace is part of the escape
            }

            return code is > 0 and <= 0x10FFFF ? char.ConvertFromUtf32(code) : "�";
        }

        private void SkipWhitespace()
        {
            while (_index < css.Length && char.IsWhiteSpace(css[_index]))
            {
                _index++;
            }
        }

        private static bool IsIdentStart(char c) =>
            char.IsAsciiLetter(c) || c is '_' or '-' || c > 0x7F;

        private static bool IsIdentChar(char c) =>
            char.IsAsciiLetterOrDigit(c) || c is '_' or '-' || c > 0x7F;
    }
}
