namespace FarmAgent.Persistence.EfCore;

/// <summary>One chat session. A conversation has many messages.</summary>
public class ConversationEntity
{
    public int Id { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

    public List<MessageEntity> Messages { get; set; } = [];
}

/// <summary>
/// One turn (user or assistant) within a conversation. Content is stored as
/// a JSON string (the same shape the Anthropic API uses for a message's
/// content blocks) rather than modeled as separate relational tables -
/// content blocks are a variable-shape, API-defined structure, not our own
/// domain model, so storing them as JSON and reconstructing MessageParam
/// objects on load is both simpler and closer to how you'd actually
/// integrate with a third-party API's data in a real project.
/// </summary>
public class MessageEntity
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public ConversationEntity? Conversation { get; set; }

    public required string Role { get; set; } // "user" | "assistant"
    public required string ContentJson { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
