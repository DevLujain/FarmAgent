using FarmAgent.Anthropic;
using FarmAgent.Configuration;
using FarmAgent.Persistence;
using FarmAgent.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// Microsoft.Extensions.Hosting's generic host wires together configuration,
// DI, and logging in the way most real .NET services do - appsettings.json
// is the base layer, environment variables override it, and everything
// gets built into an IServiceProvider you resolve from instead of `new`-ing
// things up by hand in Main. This is worth understanding even in a console
// app: it's the same pattern ASP.NET Core's WebApplicationBuilder uses.
var builder = Host.CreateApplicationBuilder(args);

// --- Configuration: appsettings.json, then environment variables override it ---
builder.Configuration.AddEnvironmentVariables();

builder.Services.Configure<FarmAgentSettings>(builder.Configuration.GetSection(FarmAgentSettings.SectionName));
builder.Services.PostConfigure<FarmAgentSettings>(settings =>
{
    // The API key is a secret and deliberately isn't in appsettings.json -
    // it's read directly from the environment here rather than the
    // config-binding pipeline above, so it never accidentally ends up in a
    // committed settings file.
    settings.AnthropicApiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
});

// --- Logging: console output, level driven by config (Logging:LogLevel:Default in appsettings.json or env vars) ---
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// --- DI registrations ---
builder.Services.AddSingleton<ToolRegistry>(_ => new ToolRegistry()
    .Register(new WeatherTool())
    .Register(new CalculatorTool())
    .Register(new FarmDataTool()));

builder.Services.AddSingleton<AnthropicClient>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<FarmAgentSettings>>().Value;
    var logger = sp.GetRequiredService<ILogger<AnthropicClient>>();

    if (string.IsNullOrWhiteSpace(settings.AnthropicApiKey))
    {
        throw new InvalidOperationException(
            "Missing ANTHROPIC_API_KEY environment variable. Set it before running, e.g.:\n" +
            "  export ANTHROPIC_API_KEY=sk-ant-...");
    }

    return new AnthropicClient(settings.AnthropicApiKey, logger);
});

// Default persistence: zero-dependency JSON file storage. To swap in the
// EF Core/SQLite version instead, see the README's "Enabling EF Core
// persistence" section - it's a one-line change here plus a package/project
// reference.
builder.Services.AddSingleton<IConversationRepository>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<FarmAgentSettings>>().Value;
    var logger = sp.GetRequiredService<ILogger<JsonFileConversationRepository>>();
    var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
    return new JsonFileConversationRepository(dataDir, logger);
});

using var host = builder.Build();

var loggerFactory = host.Services.GetRequiredService<ILoggerFactory>();
var settings = host.Services.GetRequiredService<IOptions<FarmAgentSettings>>().Value;
var repository = host.Services.GetRequiredService<IConversationRepository>();
var toolRegistry = host.Services.GetRequiredService<ToolRegistry>();

AnthropicClient client;
try
{
    client = host.Services.GetRequiredService<AnthropicClient>();
}
catch (InvalidOperationException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

const string systemPrompt =
    "You are FarmAgent, a helpful assistant for a small farm. You have tools to check " +
    "the weather, do calculations, and look up or update field data. Use tools whenever " +
    "they'd give a more accurate or specific answer than you could give from general " +
    "knowledge. Be concise.";

var conversationId = await repository.StartConversationAsync();

var agent = new Agent(
    client,
    toolRegistry,
    settings.Model,
    systemPrompt,
    settings.MaxToolTurns,
    repository,
    conversationId,
    loggerFactory.CreateLogger<Agent>());

Console.WriteLine("FarmAgent - a small tool-calling agent (Ctrl+C or 'exit' to quit)");
Console.WriteLine($"Model: {settings.Model}  |  Conversation #{conversationId} (saved to data/conversations/)");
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
