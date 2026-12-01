using MafService.Domain.ValueObjects;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public sealed class GenocsContext(DbContextOptions<GenocsContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts { get; set; }
    public DbSet<Customer> Customers { get; set; }
    public DbSet<Credit> Credits { get; set; }
    public DbSet<Debit> Debits { get; set; }
    public DbSet<Conversation> Conversations { get; set; }
    public DbSet<ConversationItem> ConversationItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Account>()
            .ToTable("Account");

        modelBuilder.Entity<Account>()
            .Ignore(p => p.Credits)
            .Ignore(p => p.Debits);

        modelBuilder.Entity<Customer>()
            .ToTable("Customer")
            .Property(b => b.SSN)
            .HasConversion(
                v => v!.ToString(),
                v => new SSN(v));

        modelBuilder.Entity<Customer>()
            .ToTable("Customer")
            .Property(b => b.Name)
            .HasConversion(
                v => v!.ToString(),
                v => new Name(v));

        modelBuilder.Entity<Customer>()
            .Ignore(p => p.Accounts);

        modelBuilder.Entity<Debit>()
            .ToTable("Debit")
            .Property(b => b.Amount)
            .HasConversion(
                v => v!.ToMoney().ToDecimal(),
                v => new PositiveMoney(v));

        modelBuilder.Entity<Credit>()
            .ToTable("Credit")
            .Property(b => b.Amount)
            .HasConversion(
                v => v!.ToMoney().ToDecimal(),
                v => new PositiveMoney(v));

        // 1. Conversation Aggregate Root ("Conversations")
        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.ToTable("Conversations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.Property(e => e.AgentId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ModelId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.LastSequence).IsRequired();
            entity.Property(e => e.MetadataJson).HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.Status).HasConversion<int>().IsRequired();
            entity.Property(e => e.IsPinned).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.UpdatedAt).IsRequired();

            entity.HasIndex(e => e.AgentId).HasDatabaseName("IX_Conversations_AgentId");
            entity.HasIndex(e => e.UserId).HasDatabaseName("IX_Conversations_UserId");
            entity.HasIndex(e => e.TenantId).HasDatabaseName("IX_Conversations_TenantId");

            // 列表固定按「置顶优先、再按最后活动时间」；索引建升序即可，PG 反向扫描同样走它
            entity.HasIndex(e => new { e.IsPinned, e.UpdatedAt })
                .HasDatabaseName("IX_Conversations_Pinned_UpdatedAt");
        });

        // 2. ConversationItem Aggregate Root ("ConversationItems": Relational columns + JSONB)
        modelBuilder.Entity<ConversationItem>(entity =>
        {
            entity.ToTable("ConversationItems");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ConversationId).IsRequired();
            entity.Property(e => e.Sequence).IsRequired();
            entity.Property(e => e.Role).HasMaxLength(50).IsRequired();
            entity.Property(e => e.ContentJson).HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();

            // 用量列：只有 assistant 条目有，老数据保持 null
            entity.Property(e => e.InputTokens);
            entity.Property(e => e.OutputTokens);
            entity.Property(e => e.CachedInputTokens);
            entity.Property(e => e.ReasoningTokens);

            // Relational B-Tree indexes
            entity.HasIndex(e => e.ConversationId).HasDatabaseName("IX_ConversationItems_ConversationId");
            entity.HasIndex(e => e.Role).HasDatabaseName("IX_ConversationItems_Role");

            // Fast sliding-window composite index: ("ConversationId", "Sequence" DESC)
            entity.HasIndex(e => new { e.ConversationId, e.Sequence })
                .IsDescending(false, true)
                .IsUnique()
                .HasDatabaseName("IX_ConversationItems_Seq");

            // Fast full-text / structured JSONB search GIN index: USING GIN ("ContentJson")
            entity.HasIndex(e => e.ContentJson)
                .HasMethod("gin")
                .HasDatabaseName("IX_ConversationItems_Content");
        });

        // MassTransit EF Core Outbox & Inbox entities for transactional messaging and Saga support
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
