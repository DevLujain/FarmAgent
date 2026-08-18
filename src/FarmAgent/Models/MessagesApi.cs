using System.Text.Json;
using System.Text.Json.Serialization;

namespace FarmAgent.Models;

/// <summary>One turn in the conversation — either the user or the assistant.</summary>
public class MessageParam
{
    [JsonPropertyName("role")]
    public required string Role { get; set; } // "user" | "assistant"

    [JsonPropertyName("content")]
    public required List<ContentBlock> Content { get; set; }

    public static MessageParam User(string text) => new()
    {
        Role = "user",
        Content = [ContentBlock.TextBlock(text)],
    };

    public static MessageParam User(List<ContentBlock> blocks) => new() { Role = "user", Content = blocks };

    public static MessageParam Assistant(List<ContentBlock> blocks) => new() { Role = "assistant", Content = blocks };
}

/// <summary>
/// Describes a tool to Claude: its name, a plain-English description (the
/// model relies on this to decide *when* to call the tool — write it like
/// documentation, not a code comment), and a JSON Schema for its arguments.
/// </summary>
public class ToolDefinition
{
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    [JsonPropertyName("description")]
    public required string Description { get; set; }

    [JsonPropertyName("input_schema")]
    public required JsonElement InputSchema { get; set; }
}

public class MessageRequest
{
    [JsonPropertyName("model")]
    public required string Model { get; set; }

    [JsonPropertyName("max_tokens")]
    public int MaxTokens { get; set; } = 1024;

    [JsonPropertyName("system")]
    public string? System { get; set; }

    [JsonPropertyName("messages")]
    public required List<MessageParam> Messages { get; set; }

    [JsonPropertyName("tools")]
    public List<ToolDefinition>? Tools { get; set; }
}

public class Usage
{
    [JsonPropertyName("input_tokens")]
    public int InputTokens { get; set; }

    [JsonPropertyName("output_tokens")]
    public int OutputTokens { get; set; }
}

public class MessageResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("role")]
    public string Role { get; set; } = "";

    [JsonPropertyName("content")]
    public List<ContentBlock> Content { get; set; } = [];

    [JsonPropertyName("model")]
    public string Model { get; set; } = "";

    [JsonPropertyName("stop_reason")]
    public string? StopReason { get; set; } // "end_turn" | "tool_use" | "max_tokens" | ...

    [JsonPropertyName("usage")]
    public Usage? Usage { get; set; }
}

/// <summary>Shape of Anthropic's error responses, e.g. { "type": "error", "error": { "type": "...", "message": "..." } }</summary>
public class ApiErrorResponse
{
    [JsonPropertyName("error")]
    public ApiError? Error { get; set; }
}

public class ApiError
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";
}
