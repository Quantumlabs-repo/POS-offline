using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Audit;

/// <summary><c>audit_logs</c>, append-only (DATABASE.md §3.10, SECURITY.md §13.2).</summary>
internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLogRecord>
{
    /// <summary><c>&lt;entity&gt;.&lt;past_tense_action&gt;</c>: lower-snake, exactly one dot.</summary>
    public const string EventTypePattern = @"^[a-z]+(_[a-z]+)*\.[a-z]+(_[a-z]+)*$";

    public void Configure(EntityTypeBuilder<AuditLogRecord> builder)
    {
        builder.ToTable("audit_logs", table =>
        {
            table.HasCheckConstraint("ck_audit_logs_event_type_format", $"event_type ~ '{EventTypePattern}'");
            table.HasCheckConstraint("ck_audit_logs_outcome", CheckSql.InCodes<AuditOutcome>("outcome"));
        });
        builder.HasKey(record => record.Id).HasName("pk_audit_logs");
        builder.Property(record => record.Id).ValueGeneratedNever();
        builder.Property(record => record.Metadata).HasColumnType(ColumnTypes.Jsonb);

        builder.HasOne<User>().WithMany().HasForeignKey(record => record.UserId)
            .HasConstraintName("fk_audit_logs_users_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(record => record.ApproverUserId)
            .HasConstraintName("fk_audit_logs_users_approver_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(record => record.OccurredAt).IsDescending(true).HasDatabaseName("ix_audit_logs_occurred_at");
        builder.HasIndex(record => new { record.EntityType, record.EntityId }).HasDatabaseName("ix_audit_logs_entity");
        builder.HasIndex(record => new { record.UserId, record.OccurredAt }).HasDatabaseName("ix_audit_logs_user_id_occurred_at");
        builder.HasIndex(record => new { record.EventType, record.OccurredAt }).HasDatabaseName("ix_audit_logs_event_type_occurred_at");
        builder.HasIndex(record => record.ApproverUserId).HasDatabaseName("ix_audit_logs_approver_user_id");
    }
}
