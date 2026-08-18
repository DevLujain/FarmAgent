using System.Text.Json;
using FarmAgent.Anthropic;
using FarmAgent.Models;

namespace FarmAgent.Tests;

public class ContentBlockTests
{
    [Fact]
    public void ParsesTextBlock()
    {
        var json = """{"type":"text","text":"hello"}""";
        var block = JsonSerializer.Deserialize<ContentBlock>(json, JsonOptions.Default)!;

        Assert.Equal("text", block.Type);
        Assert.Equal("hello", block.Text);
    }

    [Fact]
    public void ParsesToolUseBlock()
    {
        var json = """{"type":"tool_use","id":"toolu_1","name":"calculator","input":{"expression":"1+1"}}""";
        var block = JsonSerializer.Deserialize<ContentBlock>(json, JsonOptions.Default)!;

        Assert.Equal("tool_use", block.Type);
        Assert.Equal("toolu_1", block.Id);
        Assert.Equal("calculator", block.Name);
        Assert.Equal("1+1", block.Input.GetProperty("expression").GetString());
    }

    [Fact]
    public void RoundTripsToolUseBlockThroughSerializeAndDeserialize()
    {
        var json = """{"type":"tool_use","id":"toolu_1","name":"calculator","input":{"expression":"1+1"}}""";
        var block = JsonSerializer.Deserialize<ContentBlock>(json, JsonOptions.Default)!;

        var reserialized = JsonSerializer.Serialize(block, JsonOptions.Default);
        var reparsed = JsonSerializer.Deserialize<ContentBlock>(reserialized, JsonOptions.Default)!;

        Assert.Equal(block.Id, reparsed.Id);
        Assert.Equal(block.Name, reparsed.Name);
        Assert.Equal(block.Input.GetProperty("expression").GetString(), reparsed.Input.GetProperty("expression").GetString());
    }

    [Fact]
    public void ToolResultBlockSerializesWithCorrectShape()
    {
        var block = ContentBlock.ToolResult("toolu_1", "42");
        var json = JsonSerializer.Serialize(block, JsonOptions.Default);

        Assert.Contains("\"type\":\"tool_result\"", json);
        Assert.Contains("\"tool_use_id\":\"toolu_1\"", json);
        Assert.Contains("\"content\":\"42\"", json);
    }

    [Fact]
    public void FullMessageResponseWithMixedBlocksParsesCorrectly()
    {
        // The shape Anthropic actually returns when the model both explains
        // itself and calls a tool in the same turn.
        var json = """
        {
          "id": "msg_1", "role": "assistant", "model": "claude-sonnet-5", "stop_reason": "tool_use",
          "content": [
            {"type": "text", "text": "Let me check."},
            {"type": "tool_use", "id": "toolu_2", "name": "get_weather", "input": {"location": "KL"}}
          ]
        }
        """;

        var response = JsonSerializer.Deserialize<MessageResponse>(json, JsonOptions.Default)!;

        Assert.Equal(2, response.Content.Count);
        Assert.Equal("text", response.Content[0].Type);
        Assert.Equal("tool_use", response.Content[1].Type);
        Assert.Equal("get_weather", response.Content[1].Name);
    }
}
