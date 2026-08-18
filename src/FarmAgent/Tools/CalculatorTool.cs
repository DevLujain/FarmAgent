using System.Text.Json;
using FarmAgent.Anthropic;

namespace FarmAgent.Tools;

/// <summary>
/// Evaluates basic arithmetic expressions (+ - * / and parentheses).
/// LLMs are surprisingly unreliable at exact multi-digit arithmetic, so a
/// calculator is one of the most classic "give the model a tool instead of
/// making it guess" examples. It's also a nice, self-contained bit of
/// classic CS: a recursive-descent parser, no dependencies required.
/// </summary>
public class CalculatorTool : ITool
{
    public string Name => "calculator";

    public string Description =>
        "Evaluate an arithmetic expression and return the numeric result. Supports " +
        "+, -, *, /, parentheses, and decimals. Use this for any calculation instead " +
        "of computing it yourself, to avoid arithmetic mistakes.";

    public JsonElement InputSchema { get; }

    public CalculatorTool()
    {
        InputSchema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new
            {
                expression = new
                {
                    type = "string",
                    description = "An arithmetic expression, e.g. '(24 + 6) * 3 / 2'.",
                },
            },
            required = new[] { "expression" },
        }, JsonOptions.Default);
    }

    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var expr = input.GetProperty("expression").GetString() ?? "";

        try
        {
            var result = new ExpressionParser(expr).ParseAndEvaluate();
            return Task.FromResult(result.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            return Task.FromResult($"Error: could not evaluate '{expr}' ({ex.Message}).");
        }
    }

    /// <summary>
    /// Textbook recursive-descent parser following standard operator
    /// precedence: expression -> term (('+' | '-') term)*
    ///             term       -> factor (('*' | '/') factor)*
    ///             factor     -> NUMBER | '(' expression ')' | '-' factor
    /// </summary>
    private class ExpressionParser(string text)
    {
        private int _pos;

        public double ParseAndEvaluate()
        {
            var value = ParseExpression();
            SkipWhitespace();
            if (_pos != text.Length)
                throw new FormatException($"unexpected character '{text[_pos]}' at position {_pos}");
            return value;
        }

        private double ParseExpression()
        {
            var value = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Peek() == '+') { _pos++; value += ParseTerm(); }
                else if (Peek() == '-') { _pos++; value -= ParseTerm(); }
                else break;
            }
            return value;
        }

        private double ParseTerm()
        {
            var value = ParseFactor();
            while (true)
            {
                SkipWhitespace();
                if (Peek() == '*') { _pos++; value *= ParseFactor(); }
                else if (Peek() == '/')
                {
                    _pos++;
                    var divisor = ParseFactor();
                    if (divisor == 0) throw new DivideByZeroException("division by zero");
                    value /= divisor;
                }
                else break;
            }
            return value;
        }

        private double ParseFactor()
        {
            SkipWhitespace();
            if (Peek() == '-') { _pos++; return -ParseFactor(); }
            if (Peek() == '(')
            {
                _pos++;
                var value = ParseExpression();
                SkipWhitespace();
                if (Peek() != ')') throw new FormatException("missing closing parenthesis");
                _pos++;
                return value;
            }
            return ParseNumber();
        }

        private double ParseNumber()
        {
            SkipWhitespace();
            var start = _pos;
            while (_pos < text.Length && (char.IsDigit(text[_pos]) || text[_pos] == '.'))
                _pos++;
            if (_pos == start) throw new FormatException($"expected a number at position {_pos}");
            return double.Parse(text[start.._pos], System.Globalization.CultureInfo.InvariantCulture);
        }

        private void SkipWhitespace()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
        }

        private char? Peek() => _pos < text.Length ? text[_pos] : null;
    }
}
