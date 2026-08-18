using System.Text.Json;
using FarmAgent.Anthropic;
using FarmAgent.Models;
using Microsoft.Extensions.Logging;

namespace FarmAgent.Persistence;

/// <summary>
/// Contract for saving/loading conversation history. Two implementations
/// exist for this project:
///
///   - JsonFileConversationRepository (this file): zero dependencies, part
///     of the main app, registered by default.
///   - EfCoreConversationRepository (src/FarmAgent.Persistence.EfCore/):
///     real EF Core + SQLite, a separate optional project - see that
///     project's comments and the README's "Enabling EF Core persistence"
///     section for how to swap it in.
///
/// Coding to this interface rather than a concrete class is what makes that
/// swap possible without touching Agent.cs or Program.cs's calling code -
/// standard dependency-inversion, worth recognizing as a pattern rather than
/// boilerplate.
/// </summary>
public interface IConversationRepository
{
    Task<int> StartConversationAsync(CancellationToken ct = default);
    Task AppendMessageAsync(int conversationId, MessageParam message, CancellationToken ct = default);
    Task<List<MessageParam>> LoadConversationAsync(int conversationId, CancellationToken ct = default);
    Task<List<(int Id, DateTime StartedAtUtc, int MessageCount)>> ListConversationsAsync(CancellationToken ct = default);
}

/// <summary>
/// Default persistence: one JSON file per conversation on disk, under
/// {dataDirectory}/conversations/{id}.json. No database, no NuGet package -
/// this is deliberately the "always works, zero setup" option so the app is
/// useful out of the box. Fine for a single-user CLI tool; a real multi-user
/// service would want the EF Core/SQLite version instead (concurrent writes
/// to the same JSON file are not safe, and there's no querying beyond "load
/// this whole conversation").
/// </summary>
public class JsonFileConversationRepository : IConversationRepository
{
    private readonly string _directory;
    private readonly ILogger<JsonFileConversationRepository> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public JsonFileConversationRepository(string dataDirectory, ILogger<JsonFileConversationRepository>? logger = null)
    {
        _directory = Path.Combine(dataDirectory, "conversations");
        Directory.CreateDirectory(_directory);
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<JsonFileConversationRepository>.Instance;
    }

    public async Task<int> StartConversationAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var id = NextId();
            var record = new ConversationFile { Id = id, StartedAtUtc = DateTime.UtcNow, Messages = [] };
            await WriteAsync(id, record, ct);
            _logger.LogInformation("Started conversation {ConversationId}", id);
            return id;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AppendMessageAsync(int conversationId, MessageParam message, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var record = await ReadAsync(conversationId, ct)
                ?? throw new InvalidOperationException($"No conversation with id {conversationId}. Call StartConversationAsync first.");

            record.Messages.Add(message);
            await WriteAsync(conversationId, record, ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<MessageParam>> LoadConversationAsync(int conversationId, CancellationToken ct = default)
    {
        var record = await ReadAsync(conversationId, ct);
        return record?.Messages ?? [];
    }

    public async Task<List<(int Id, DateTime StartedAtUtc, int MessageCount)>> ListConversationsAsync(CancellationToken ct = default)
    {
        var results = new List<(int, DateTime, int)>();
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            var json = await File.ReadAllTextAsync(file, ct);
            var record = JsonSerializer.Deserialize<ConversationFile>(json, JsonOptions.Default);
            if (record is not null)
                results.Add((record.Id, record.StartedAtUtc, record.Messages.Count));
        }
        return results.OrderByDescending(r => r.Item2).ToList();
    }

    private int NextId()
    {
        var existing = Directory.EnumerateFiles(_directory, "*.json")
            .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out var n) ? n : 0);
        return (existing.Any() ? existing.Max() : 0) + 1;
    }

    private string PathFor(int id) => Path.Combine(_directory, $"{id}.json");

    private async Task<ConversationFile?> ReadAsync(int id, CancellationToken ct)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return null;
        var json = await File.ReadAllTextAsync(path, ct);
        return JsonSerializer.Deserialize<ConversationFile>(json, JsonOptions.Default);
    }

    private async Task WriteAsync(int id, ConversationFile record, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(record, JsonOptions.Default);
        await File.WriteAllTextAsync(PathFor(id), json, ct);
    }

    private class ConversationFile
    {
        public int Id { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public List<MessageParam> Messages { get; set; } = [];
    }
}
