using FarmAgent.Models;
using FarmAgent.Persistence;
using FarmAgent.Tools;
using Microsoft.Extensions.Logging;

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
///
/// Persistence (via IConversationRepository) is optional: pass null and the
/// agent behaves exactly as before, keeping history only in memory for the
/// life of the process. Pass a repository + conversation id and every
/// message is written to SQLite as it happens, so a session can be resumed
/// later with LoadHistoryAsync.
/// </summary>
public class Agent(
    AnthropicClient client,
    ToolRegistry tools,
    string model,
    string? systemPrompt = null,
    int maxTurns = 8,
    IConversationRepository? repository = null,
    int? conversationId = null,
    ILogger<Agent>? logger = null)
{
    private readonly List<MessageParam> _history = [];
    private readonly ILogger<Agent> _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<Agent>.Instance;

    /// <summary>If persistence is configured, load prior turns for this conversation before the next SendAsync call.</summary>
    public async Task LoadHistoryAsync(CancellationToken ct = default)
    {
        if (repository is null || conversationId is null) return;

        var loaded = await repository.LoadConversationAsync(conversationId.Value, ct);
        _history.Clear();
        _history.AddRange(loaded);
        _logger.LogInformation("Loaded {MessageCount} prior messages for conversation {ConversationId}", loaded.Count, conversationId);
    }

    /// <summary>Send a user message, run the tool loop to completion, and return the final assistant text.</summary>
    public async Task<string> SendAsync(string userInput, Action<string>? onToolCall = null, CancellationToken ct = default)
    {
        var userMessage = MessageParam.User(userInput);
        _history.Add(userMessage);
        await PersistAsync(userMessage, ct);

        for (var turn = 0; turn < maxTurns; turn++)
        {
            var response = await client.SendMessageAsync(new MessageRequest
            {
                Model = model,
                MaxTokens = 1024,
                System = systemPrompt,
                Messages = _history,
                Tools = tools.ToToolDefinitions(),
            }, ct);

            var assistantMessage = MessageParam.Assistant(response.Content);
            _history.Add(assistantMessage);
            await PersistAsync(assistantMessage, ct);

            if (response.StopReason != "tool_use")
            {
                return ExtractText(response.Content);
            }

            // The model wants to call one or more tools before it can finish
            // answering. Run each one and collect the results.
            var toolResultBlocks = new List<Models.ContentBlock>();

            foreach (var block in response.Content.Where(b => b.Type == "tool_use"))
            {
                _logger.LogInformation("Tool call: {ToolName} {Input}", block.Name, block.Input);
                onToolCall?.Invoke($"{block.Name}({block.Input})");

                var result = await tools.ExecuteAsync(block.Name!, block.Input, ct);
                toolResultBlocks.Add(Models.ContentBlock.ToolResult(block.Id!, result));
            }

            // Tool results go back to the model as a new "user" turn - that's
            // just how the Messages API represents "here's what happened
            // when you called that tool."
            var toolResultMessage = MessageParam.User(toolResultBlocks);
            _history.Add(toolResultMessage);
            await PersistAsync(toolResultMessage, ct);
        }

        _logger.LogWarning("Reached max tool-call turns ({MaxTurns}) without a final answer", maxTurns);
        return "(Stopped: reached the maximum number of tool-call turns without a final answer.)";
    }

    private Task PersistAsync(MessageParam message, CancellationToken ct) =>
        repository is not null && conversationId is not null
            ? repository.AppendMessageAsync(conversationId.Value, message, ct)
            : Task.CompletedTask;

    private static string ExtractText(List<Models.ContentBlock> blocks) =>
        string.Join("\n", blocks.Where(b => b.Type == "text").Select(b => b.Text));
}
