using System.Text.Json;
using FarmAgent.Anthropic;

namespace FarmAgent.Tools;

/// <summary>
/// Returns MOCK weather data. It's deterministic (seeded from the location
/// name + date) rather than random, so re-asking about the same place on the
/// same day gives a consistent answer, which makes the agent feel coherent
/// during a demo.
///
/// This is deliberately not wired to a real weather API: this sandbox's
/// network allowlist doesn't include one, and pinning the sample to a
/// specific provider would date the code. On your own machine, swapping the
/// body of ExecuteAsync for a call to something like Open-Meteo
/// (open-meteo.com, no API key required) is a natural next step and a good
/// way to practice calling a second HTTP API from inside a tool.
/// </summary>
public class WeatherTool : ITool
{
    public string Name => "get_weather";

    public string Description =>
        "Get the current weather conditions for a location. Returns temperature (Celsius), " +
        "conditions, and humidity. Data is simulated for demo purposes.";

    public JsonElement InputSchema { get; }

    public WeatherTool()
    {
        InputSchema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new
            {
                location = new
                {
                    type = "string",
                    description = "City name, e.g. 'Massa, Italy' or 'Kuala Lumpur'.",
                },
            },
            required = new[] { "location" },
        }, JsonOptions.Default);
    }

    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var location = input.GetProperty("location").GetString() ?? "unknown location";

        // Seed from location + today's date so results are stable within a day.
        var seed = HashCode.Combine(location.ToLowerInvariant(), DateTime.UtcNow.Date);
        var rng = new Random(seed);

        var conditions = new[] { "clear skies", "scattered clouds", "light rain", "overcast", "sunny" };
        var tempC = rng.Next(12, 34);
        var humidity = rng.Next(30, 85);
        var condition = conditions[rng.Next(conditions.Length)];

        var result = new
        {
            location,
            temperature_celsius = tempC,
            conditions = condition,
            humidity_percent = humidity,
            note = "SIMULATED DATA - not a real forecast",
        };

        return Task.FromResult(JsonSerializer.Serialize(result, JsonOptions.Default));
    }
}
