using System.Text.Json;
using FarmAgent.Anthropic;

namespace FarmAgent.Tools;

public class FarmField
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string CropType { get; set; }
    public double AreaHectares { get; set; }
    public double SoilMoisturePercent { get; set; }
    public DateTime LastIrrigatedUtc { get; set; }
}

/// <summary>
/// A single tool that exposes a small in-memory "farm" so the agent has
/// something concrete to reason about. Data is mocked and resets every run
/// on purpose — swap this for calls into a real backend (e.g. the
/// Farm/Field Monitoring API idea from earlier) once you're comfortable with
/// the plumbing here. That's the natural "next step" for this repo.
///
/// One tool, many actions ("list_fields" / "get_field" / "record_irrigation")
/// is a common pattern that keeps the tool list short for the model while
/// still exposing several operations — the trade-off is you do your own
/// routing inside ExecuteAsync instead of leaning on separate tool names.
/// </summary>
public class FarmDataTool : ITool
{
    public string Name => "farm_data";

    public string Description =>
        "Query and update data about the farm's fields: list all fields, get details " +
        "for one field (crop type, area, soil moisture, last irrigation time), or record " +
        "that a field was just irrigated. Use this whenever the user asks about field " +
        "status, soil moisture, or irrigation history.";

    public JsonElement InputSchema { get; }

    private readonly Dictionary<string, FarmField> _fields;

    public FarmDataTool()
    {
        InputSchema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new
            {
                action = new
                {
                    type = "string",
                    @enum = new[] { "list_fields", "get_field", "record_irrigation" },
                    description = "Which operation to perform.",
                },
                field_id = new
                {
                    type = "string",
                    description = "Required for 'get_field' and 'record_irrigation'. E.g. 'field-1'.",
                },
            },
            required = new[] { "action" },
        }, JsonOptions.Default);

        // Seed data. Feel free to replace with fields that match a real
        // scenario you want to demo (e.g. your FYP's pollination target crop).
        _fields = new List<FarmField>
        {
            new() { Id = "field-1", Name = "North Olive Grove", CropType = "Olives", AreaHectares = 2.4, SoilMoisturePercent = 38, LastIrrigatedUtc = DateTime.UtcNow.AddDays(-3) },
            new() { Id = "field-2", Name = "South Tomato Plot", CropType = "Tomatoes", AreaHectares = 0.8, SoilMoisturePercent = 22, LastIrrigatedUtc = DateTime.UtcNow.AddHours(-30) },
            new() { Id = "field-3", Name = "East Almond Row", CropType = "Almonds", AreaHectares = 1.6, SoilMoisturePercent = 55, LastIrrigatedUtc = DateTime.UtcNow.AddDays(-1) },
        }.ToDictionary(f => f.Id);
    }

    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var action = input.GetProperty("action").GetString();

        return action switch
        {
            "list_fields" => Task.FromResult(ListFields()),
            "get_field" => Task.FromResult(GetField(input)),
            "record_irrigation" => Task.FromResult(RecordIrrigation(input)),
            _ => Task.FromResult($"Error: unknown action '{action}'. Expected one of: list_fields, get_field, record_irrigation."),
        };
    }

    private string ListFields()
    {
        var rows = _fields.Values.Select(f =>
            $"{f.Id}: {f.Name} ({f.CropType}, {f.AreaHectares} ha, {f.SoilMoisturePercent}% soil moisture)");
        return string.Join("\n", rows);
    }

    private string GetField(JsonElement input)
    {
        if (!input.TryGetProperty("field_id", out var idProp))
            return "Error: 'field_id' is required for get_field.";

        var id = idProp.GetString();
        if (id is null || !_fields.TryGetValue(id, out var field))
            return $"Error: no field with id '{id}'. Call list_fields to see valid ids.";

        return JsonSerializer.Serialize(field, JsonOptions.Default);
    }

    private string RecordIrrigation(JsonElement input)
    {
        if (!input.TryGetProperty("field_id", out var idProp))
            return "Error: 'field_id' is required for record_irrigation.";

        var id = idProp.GetString();
        if (id is null || !_fields.TryGetValue(id, out var field))
            return $"Error: no field with id '{id}'. Call list_fields to see valid ids.";

        field.LastIrrigatedUtc = DateTime.UtcNow;
        field.SoilMoisturePercent = Math.Min(100, field.SoilMoisturePercent + 25);

        return $"Recorded irrigation for {field.Name}. Soil moisture is now {field.SoilMoisturePercent}%.";
    }
}
