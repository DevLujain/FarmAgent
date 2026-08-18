using System.Text.Json;
using FarmAgent.Models;

namespace FarmAgent.Tools;

/// <summary>
/// Contract every tool the agent can call must implement. "Tool calling"
/// really just means: we describe this to Claude as JSON (Name +
/// Description + InputSchema), Claude decides when to invoke it and with
/// what arguments, and we run ExecuteAsync locally and hand the result back.
/// Claude never executes code directly — WE do, which is why input
/// validation inside ExecuteAsync matters (see FarmDataTool for an example).
/// </summary>
public interface ITool
{
    string Name { get; }
    string Description { get; }

    /// <summary>A JSON Schema object describing the tool's expected arguments.</summary>
    JsonElement InputSchema { get; }

    Task<string> ExecuteAsync(JsonElement input, CancellationToken ct = default);
}

/// <summary>Holds every tool the agent knows about and dispatches calls by name.</summary>
public class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new();

    public ToolRegistry Register(ITool tool)
    {
        _tools[tool.Name] = tool;
        return this;
    }

    public List<ToolDefinition> ToToolDefinitions() =>
        _tools.Values
            .Select(t => new ToolDefinition { Name = t.Name, Description = t.Description, InputSchema = t.InputSchema })
            .ToList();

    public async Task<string> ExecuteAsync(string name, JsonElement input, CancellationToken ct = default)
    {
        if (!_tools.TryGetValue(name, out var tool))
        {
            // Returned as a normal string, not thrown: the model can see this
            // and often self-corrects (e.g. tries a different tool name).
            return $"Error: no tool named '{name}' is registered.";
        }

        try
        {
            return await tool.ExecuteAsync(input, ct);
        }
        catch (Exception ex)
        {
            // Tool failures shouldn't crash the agent loop — feed the error
            // back to the model as a tool_result so it can react sensibly.
            return $"Error executing tool '{name}': {ex.Message}";
        }
    }
}
