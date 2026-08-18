using System.Text.Json;
using FarmAgent.Anthropic;
using FarmAgent.Models;
using FarmAgent.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FarmAgent.Persistence.EfCore;

/// <summary>
/// Persists conversation history to SQLite via EF Core so the agent can
/// resume a previous session instead of starting fresh every run, and so
/// history can be queried relationally (e.g. "all conversations from last
/// week") rather than just loaded whole from a file.
///
/// Implements the same IConversationRepository interface as the default
/// JsonFileConversationRepository in the main project - swap one for the
/// other in Program.cs's DI registration and nothing else needs to change.
/// This is the one piece of the repo that could not be build-verified in
/// this sandbox (no NuGet access to Microsoft.EntityFrameworkCore.Sqlite) -
/// see the README's "Enabling EF Core persistence" section for the exact
/// commands to add the package and confirm it builds on your machine.
/// </summary>
public class EfCoreConversationRepository(FarmAgentDbContext db, ILogger<EfCoreConversationRepository> logger) : IConversationRepository
{
    public async Task<int> StartConversationAsync(CancellationToken ct = default)
    {
        var conversation = new ConversationEntity();
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Started conversation {ConversationId}", conversation.Id);
        return conversation.Id;
    }

    public async Task AppendMessageAsync(int conversationId, MessageParam message, CancellationToken ct = default)
    {
        db.Messages.Add(new MessageEntity
        {
            ConversationId = conversationId,
            Role = message.Role,
            ContentJson = JsonSerializer.Serialize(message.Content, JsonOptions.Default),
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<MessageParam>> LoadConversationAsync(int conversationId, CancellationToken ct = default)
    {
        var rows = await db.Messages
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.Id)
            .ToListAsync(ct);

        return rows.Select(row => new MessageParam
        {
            Role = row.Role,
            Content = JsonSerializer.Deserialize<List<Models.ContentBlock>>(row.ContentJson, JsonOptions.Default) ?? [],
        }).ToList();
    }

    public async Task<List<(int Id, DateTime StartedAtUtc, int MessageCount)>> ListConversationsAsync(CancellationToken ct = default)
    {
        var rows = await db.Conversations
            .OrderByDescending(c => c.StartedAtUtc)
            .Select(c => new { c.Id, c.StartedAtUtc, MessageCount = c.Messages.Count })
            .ToListAsync(ct);

        return rows.Select(r => (r.Id, r.StartedAtUtc, r.MessageCount)).ToList();
    }
}
