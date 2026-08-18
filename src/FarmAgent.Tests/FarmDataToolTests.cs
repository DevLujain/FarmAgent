using System.Text.Json;
using FarmAgent.Tools;

namespace FarmAgent.Tests;

public class FarmDataToolTests
{
    private static JsonElement Input(object o) => JsonSerializer.SerializeToElement(o);

    [Fact]
    public async Task ListFieldsReturnsAllSeededFields()
    {
        var tool = new FarmDataTool();
        var result = await tool.ExecuteAsync(Input(new { action = "list_fields" }));

        Assert.Contains("field-1", result);
        Assert.Contains("field-2", result);
        Assert.Contains("field-3", result);
    }

    [Fact]
    public async Task GetFieldReturnsRequestedField()
    {
        var tool = new FarmDataTool();
        var result = await tool.ExecuteAsync(Input(new { action = "get_field", field_id = "field-2" }));

        Assert.Contains("South Tomato Plot", result);
    }

    [Fact]
    public async Task GetFieldWithUnknownIdReturnsErrorNotException()
    {
        var tool = new FarmDataTool();
        var result = await tool.ExecuteAsync(Input(new { action = "get_field", field_id = "does-not-exist" }));

        Assert.Contains("Error", result);
    }

    [Fact]
    public async Task RecordIrrigationIncreasesSoilMoisture()
    {
        var tool = new FarmDataTool();

        var before = await tool.ExecuteAsync(Input(new { action = "get_field", field_id = "field-2" }));
        Assert.Contains("\"SoilMoisturePercent\":22", before);

        await tool.ExecuteAsync(Input(new { action = "record_irrigation", field_id = "field-2" }));

        var after = await tool.ExecuteAsync(Input(new { action = "get_field", field_id = "field-2" }));
        Assert.Contains("\"SoilMoisturePercent\":47", after);
    }

    [Fact]
    public async Task SoilMoistureIsCappedAt100()
    {
        var tool = new FarmDataTool();

        // field-3 starts at 55%; irrigate enough times to try to push past 100%.
        for (var i = 0; i < 5; i++)
        {
            await tool.ExecuteAsync(Input(new { action = "record_irrigation", field_id = "field-3" }));
        }

        var result = await tool.ExecuteAsync(Input(new { action = "get_field", field_id = "field-3" }));
        Assert.Contains("\"SoilMoisturePercent\":100", result);
    }

    [Fact]
    public async Task UnknownActionReturnsErrorNotException()
    {
        var tool = new FarmDataTool();
        var result = await tool.ExecuteAsync(Input(new { action = "delete_everything" }));

        Assert.Contains("Error", result);
    }
}
