namespace FarmAgent.Configuration;

/// <summary>
/// Strongly-typed settings, bound from appsettings.json + environment
/// variables via the options pattern (Microsoft.Extensions.Options).
/// Binding to a POCO like this instead of reading IConfiguration["Key"]
/// strings scattered through the code is the standard .NET approach -
/// it gives you compile-time checking and IntelliSense on setting names,
/// and it's the shape most real ASP.NET Core apps use for config.
/// </summary>
public class FarmAgentSettings
{
    public const string SectionName = "FarmAgent";

    public string Model { get; set; } = "claude-sonnet-5";
    public int MaxTokens { get; set; } = 1024;
    public int MaxToolTurns { get; set; } = 8;
    public string DatabasePath { get; set; } = "farmagent.db";

    /// <summary>
    /// Deliberately NOT in appsettings.json - secrets belong in environment
    /// variables (or a secrets manager in production), never committed to
    /// source control. Bound separately in Program.cs.
    /// </summary>
    public string? AnthropicApiKey { get; set; }
}
