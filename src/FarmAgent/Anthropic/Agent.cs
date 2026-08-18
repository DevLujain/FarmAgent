using FarmAgent.Models;
using FarmAgent.Tools;

namespace FarmAgent.Anthropic;

/// <summary>
/// The actual "agent" part of this project. An agentic tool-calling loop is
/// simpler than it sounds:
///
///   1. Send the conversation so far, plus the list of available tools.
///   2. If Claude's reply only contains text, we're done - show it and stop.
///   3. If Claude's reply contains one or more tool_use blocks, run those
///      tools locally, package the results as tool_result blocks, append
///      both to the conversation, and go back to step 1.
///
/// The loop terminates when stop_reason != "tool_use", or after MaxTurns
/// iterations as a safety net against a tool that keeps getting called.
/// </summary>
public class Agent(AnthropicClient client, ToolRegistry tools, string model, string? systemPrompt = null)
{
    private const int MaxTurns = 8;

    private readonly List<MessageParam> _history = [];

    /// <summary>Send a user message, run the tool loop to completion, and return the final assistant text.</summary>
    public async Task<string> SendAsync(string userInput, Action<string>? onToolCall = null, CancellationToken ct = default)
    {
        _history.Add(MessageParam.User(userInput));

        for (var turn = 0; turn < MaxTurns; turn++)
        {
            var response = await client.SendMessageAsync(new MessageRequest
            {
                Model = model,
                MaxTokens = 1024,
                System = systemPrompt,
                Messages = _history,
                Tools = tools.ToToolDefinitions(),
            }, ct);

            _history.Add(MessageParam.Assistant(response.Content));

            if (response.StopReason != "tool_use")
            {
                return ExtractText(response.Content);
            }

            // The model wants to call one or more tools before it can finish
            // answering. Run each one and collect the results.
            var toolResultBlocks = new List<Models.ContentBlock>();

            foreach (var block in response.Content.Where(b => b.Type == "tool_use"))
            {
                onToolCall?.Invoke($"{block.Name}({block.Input})");

                var result = await tools.ExecuteAsync(block.Name!, block.Input, ct);
                toolResultBlocks.Add(Models.ContentBlock.ToolResult(block.Id!, result));
            }

            // Tool results go back to the model as a new "user" turn - that's
            // just how the Messages API represents "here's what happened
            // when you called that tool."
            _history.Add(MessageParam.User(toolResultBlocks));
        }

        return "(Stopped: reached the maximum number of tool-call turns without a final answer.)";
    }

    private static string ExtractText(List<Models.ContentBlock> blocks) =>
        string.Join("\n", blocks.Where(b => b.Type == "text").Select(b => b.Text));
}
