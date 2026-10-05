using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;

namespace YourPOS.Infrastructure.Persistence.Configurations.Cash;

/// <summary>
/// <c>cash_sessions</c> (DATABASE.md §3.9, §8): mutable while OPEN, frozen once CLOSED (trg_cash_sessions_guard).
/// <c>ux_cash_sessions_single_open</c> on <c>((true)) WHERE status = 'OPEN'</c> is added by the migration.
/// </summary>
internal sealed class CashSessionConfiguration : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> builder)
    {
        builder.ToTable("cash_sessions", table =>
        {
            table.HasCheckConstraint("ck_cash_sessions_status", CheckSql.InCodes<CashSessionStatus>("status"));
            table.HasCheckConstraint("ck_cash_sessions_opening_amount_nonneg", CheckSql.NonNegative("opening_amount"));
            table.HasCheckConstraint("ck_cash_sessions_counted_amount_nonneg", CheckSql.NonNegative("counted_amount"));
            table.HasCheckConstraint("ck_cash_sessions_state",
                "(status = 'OPEN' AND closed_by_user_id IS NULL AND closed_at IS NULL AND expected_amount IS NULL AND counted_amount IS NULL)"
                + " OR (status = 'CLOSED' AND closed_by_user_id IS NOT NULL AND closed_at IS NOT NULL AND expected_amount IS NOT NULL"
                + " AND counted_amount IS NOT NULL AND closed_at >= opened_at)");
        });
        builder.HasKey(session => session.Id).HasName("pk_cash_sessions");
        builder.Property(session => session.Id).ValueGeneratedNever();

        // Stored generated column: the Domain also sets it in memory, but EF never writes it and reads it back after save.
        builder.Property(session => session.DifferenceAmount).HasComputedColumnSql("counted_amount - expected_amount", stored: true);
        builder.HasRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(session => session.OpenedByUserId)
            .HasConstraintName("fk_cash_sessions_users_opened_by_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(session => session.ClosedByUserId)
            .HasConstraintName("fk_cash_sessions_users_closed_by_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(session => session.OpenedAt).HasDatabaseName("ix_cash_sessions_opened_at");
        builder.HasIndex(session => session.OpenedByUserId).HasDatabaseName("ix_cash_sessions_opened_by_user_id");
        builder.HasIndex(session => session.ClosedByUserId).HasDatabaseName("ix_cash_sessions_closed_by_user_id");
    }
}

/// <summary>
/// <c>cash_movements</c>, append-only (DATABASE.md §3.9). Sales and refunds never create one (D1): their cash effect
/// comes from <c>payments</c> and <c>returns</c>.
/// </summary>
internal sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> builder)
    {
        builder.ToTable("cash_movements", table =>
        {
            table.HasCheckConstraint("ck_cash_movements_movement_type", CheckSql.InCodes<CashMovementType>("movement_type"));
            table.HasCheckConstraint("ck_cash_movements_amount_positive", CheckSql.Positive("amount"));
            table.HasCheckConstraint("ck_cash_movements_expense_link",
                "(movement_type IN ('EXPENSE_PAYOUT', 'EXPENSE_VOID')) = (expense_id IS NOT NULL)");
        });
        builder.HasKey(movement => movement.Id).HasName("pk_cash_movements");
        builder.Property(movement => movement.Id).ValueGeneratedNever();

        builder.HasOne<CashSession>().WithMany().HasForeignKey(movement => movement.CashSessionId)
            .HasConstraintName("fk_cash_movements_cash_sessions_cash_session_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expense>().WithMany().HasForeignKey(movement => movement.ExpenseId)
            .HasConstraintName("fk_cash_movements_expenses_expense_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(movement => movement.UserId)
            .HasConstraintName("fk_cash_movements_users_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(movement => new { movement.ExpenseId, movement.MovementType }).IsUnique()
            .HasFilter("expense_id IS NOT NULL").HasDatabaseName("ux_cash_movements_expense_id_type");
        builder.HasIndex(movement => movement.CashSessionId).HasDatabaseName("ix_cash_movements_cash_session_id");
        builder.HasIndex(movement => movement.UserId).HasDatabaseName("ix_cash_movements_user_id");
    }
}
