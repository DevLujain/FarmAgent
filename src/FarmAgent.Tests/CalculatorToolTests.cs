using System.Text.Json;
using FarmAgent.Tools;

namespace FarmAgent.Tests;

public class CalculatorToolTests
{
    private readonly CalculatorTool _calc = new();

    private Task<string> Eval(string expression) =>
        _calc.ExecuteAsync(JsonSerializer.SerializeToElement(new { expression }));

    [Fact]
    public async Task Addition()
    {
        Assert.Equal("7", await Eval("3 + 4"));
    }

    [Fact]
    public async Task RespectsOperatorPrecedence()
    {
        // Without precedence this would be 20, not 14.
        Assert.Equal("14", await Eval("2 + 3 * 4"));
    }

    [Fact]
    public async Task HandlesParentheses()
    {
        Assert.Equal("20", await Eval("(2 + 3) * 4"));
    }

    [Fact]
    public async Task HandlesUnaryMinus()
    {
        Assert.Equal("-1", await Eval("-5 + 4"));
    }

    [Fact]
    public async Task HandlesNestedParentheses()
    {
        Assert.Equal("45", await Eval("(24 + 6) * 3 / 2"));
    }

    [Fact]
    public async Task DivisionByZeroReturnsErrorStringInsteadOfThrowing()
    {
        // Tools must never let an exception escape ExecuteAsync uncaught -
        // the agent loop expects a string result (even for failures) so the
        // model can see what went wrong and react.
        var result = await Eval("1 / 0");
        Assert.Contains("Error", result);
    }

    [Fact]
    public async Task MalformedExpressionReturnsErrorStringInsteadOfThrowing()
    {
        var result = await Eval("2 + ");
        Assert.Contains("Error", result);
    }
}
