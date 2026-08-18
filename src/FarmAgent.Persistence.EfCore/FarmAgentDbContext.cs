using Microsoft.EntityFrameworkCore;

namespace FarmAgent.Persistence.EfCore;

/// <summary>
/// EF Core context backed by SQLite. NOTE: unlike everything else in this
/// project, this file needs a real NuGet package -
/// Microsoft.EntityFrameworkCore.Sqlite - which this sandbox's network
/// allowlist doesn't reach, so this specific file could not be build-tested
/// here (everything else in the repo was). It's standard, well-documented
/// EF Core usage, but run `dotnet build` after adding the package (see
/// README) to confirm before you rely on it.
/// </summary>
public class FarmAgentDbContext(DbContextOptions<FarmAgentDbContext> options) : DbContext(options)
{
    public DbSet<ConversationEntity> Conversations => Set<ConversationEntity>();
    public DbSet<MessageEntity> Messages => Set<MessageEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ConversationEntity>()
            .HasMany(c => c.Messages)
            .WithOne(m => m.Conversation)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MessageEntity>()
            .Property(m => m.ContentJson)
            .IsRequired();
    }
}
