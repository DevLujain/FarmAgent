using FarmAgent.Anthropic;
using FarmAgent.Tools;

var apiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("Missing ANTHROPIC_API_KEY environment variable.");
    Console.Error.WriteLine("Set it first, e.g.:");
    Console.Error.WriteLine("  export ANTHROPIC_API_KEY=sk-ant-...   (macOS/Linux)");
    Console.Error.WriteLine("  $env:ANTHROPIC_API_KEY=\"sk-ant-...\"   (Windows PowerShell)");
    return 1;
}

var model = Environment.GetEnvironmentVariable("ANTHROPIC_MODEL") ?? "claude-sonnet-5";

var registry = new ToolRegistry()
    .Register(new WeatherTool())
    .Register(new CalculatorTool())
    .Register(new FarmDataTool());

using var client = new AnthropicClient(apiKey);

const string systemPrompt =
    "You are FarmAgent, a helpful assistant for a small farm. You have tools to check " +
    "the weather, do calculations, and look up or update field data. Use tools whenever " +
    "they'd give a more accurate or specific answer than you could give from general " +
    "knowledge. Be concise.";

var agent = new Agent(client, registry, model, systemPrompt);

Console.WriteLine("FarmAgent - a small tool-calling agent (Ctrl+C or 'exit' to quit)");
Console.WriteLine($"Model: {model}");
Console.WriteLine("Try: \"What fields do I have?\", \"What's the weather in Massa?\", \"What's 18% of 240 hectares?\"");
Console.WriteLine();

while (true)
{
    Console.Write("> ");
    var input = Console.ReadLine();

    if (input is null || input.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
        break;

    if (string.IsNullOrWhiteSpace(input))
        continue;

    try
    {
        var reply = await agent.SendAsync(input, onToolCall: call =>
        {
            var prevColor = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"  [calling tool: {call}]");
            Console.ForegroundColor = prevColor;
        });

        Console.WriteLine(reply);
        Console.WriteLine();
    }
    catch (AnthropicApiException ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"API error: {ex.Message}");
        Console.ResetColor();
    }
}

return 0;
