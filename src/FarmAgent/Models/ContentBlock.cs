using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace FarmAgent.Models;

/// <summary>
/// A single block of content inside an Anthropic message. The Messages API is
/// polymorphic here: a block can be plain text, a request from the model to
/// call a tool ("tool_use"), or the result we send back for that call
/// ("tool_result"). C#'s System.Text.Json doesn't do this kind of
/// discriminated-union deserialization out of the box, so we model it as one
/// class with nullable fields per variant, and let ContentBlockJsonConverter
/// (below) decide which fields to read/write based on the "type" property.
///
/// This is a common pattern for talking to any JSON API that uses a
/// discriminator field ("type", "kind", "$type", etc.) instead of C#-style
/// class hierarchies.
/// </summary>
public class ContentBlock
{
    public required string Type { get; set; }

    // --- "text" blocks ---
    public string? Text { get; set; }

    // --- "tool_use" blocks (the model asking us to call a tool) ---
    public string? Id { get; set; }
    public string? Name { get; set; }
    public JsonElement Input { get; set; }

    // --- "tool_result" blocks (us answering a tool_use) ---
    public string? ToolUseId { get; set; }
    public string? Content { get; set; }
    public bool? IsError { get; set; }

    public static ContentBlock TextBlock(string text) => new() { Type = "text", Text = text };

    public static ContentBlock ToolResult(string toolUseId, string content, bool isError = false) => new()
    {
        Type = "tool_result",
        ToolUseId = toolUseId,
        Content = content,
        IsError = isError,
    };
}

/// <summary>
/// Custom converter that maps ContentBlock to/from the wire format Anthropic
/// actually sends: { "type": "text", "text": "..." } or
/// { "type": "tool_use", "id": "...", "name": "...", "input": {...} } etc.
/// Writing a converter like this is a good first exposure to how
/// System.Text.Json's converter pipeline works.
/// </summary>
public class ContentBlockJsonConverter : JsonConverter<ContentBlock>
{
    public override ContentBlock Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        var type = root.GetProperty("type").GetString()!;

        var block = new ContentBlock { Type = type };

        switch (type)
        {
            case "text":
                block.Text = root.TryGetProperty("text", out var t) ? t.GetString() : null;
                break;

            case "tool_use":
                block.Id = root.GetProperty("id").GetString();
                block.Name = root.GetProperty("name").GetString();
                block.Input = root.GetProperty("input").Clone();
                break;

            case "tool_result":
                block.ToolUseId = root.TryGetProperty("tool_use_id", out var tid) ? tid.GetString() : null;
                block.Content = root.TryGetProperty("content", out var c) ? c.GetString() : null;
                block.IsError = root.TryGetProperty("is_error", out var ie) ? ie.GetBoolean() : null;
                break;

            default:
                // Forward-compatible: unknown block types (e.g. "thinking",
                // "image") are kept as raw text so nothing crashes; extend
                // this switch as you add support for them.
                block.Text = root.ToString();
                break;
        }

        return block;
    }

    public override void Write(Utf8JsonWriter writer, ContentBlock value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("type", value.Type);

        switch (value.Type)
        {
            case "text":
                writer.WriteString("text", value.Text ?? string.Empty);
                break;

            case "tool_use":
                writer.WriteString("id", value.Id);
                writer.WriteString("name", value.Name);
                writer.WritePropertyName("input");
                value.Input.WriteTo(writer);
                break;

            case "tool_result":
                writer.WriteString("tool_use_id", value.ToolUseId);
                writer.WriteString("content", value.Content ?? string.Empty);
                if (value.IsError == true)
                {
                    writer.WriteBoolean("is_error", true);
                }
                break;
        }

        writer.WriteEndObject();
    }
}
