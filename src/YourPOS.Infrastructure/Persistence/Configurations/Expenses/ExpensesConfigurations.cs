using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;

namespace YourPOS.Infrastructure.Persistence.Configurations.Expenses;

/// <summary><c>expense_categories</c> (DATABASE.md §3.7). <c>ux_expense_categories_name_ci</c> is added by the migration.</summary>
internal sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<ExpenseCategory>
{
    public void Configure(EntityTypeBuilder<ExpenseCategory> builder)
    {
        builder.ToTable("expense_categories");
        builder.HasKey(category => category.Id).HasName("pk_expense_categories");
        builder.Property(category => category.Id).ValueGeneratedNever();
        builder.Property(category => category.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();
    }
}

/// <summary>
/// <c>expenses</c> (DATABASE.md §3.7): immutable except a one-time void (D9), enforced by column-level grants,
/// <c>trg_expenses_void_once</c> (routines.sql) and the immutability interceptor.
/// </summary>
internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("expenses", table =>
        {
            table.HasCheckConstraint("ck_expenses_amount_positive", CheckSql.Positive("amount"));
            table.HasCheckConstraint("ck_expenses_payment_source", CheckSql.InCodes<PaymentSource>("payment_source"));
            table.HasCheckConstraint("ck_expenses_drawer_session", "(payment_source = 'CASH_DRAWER') = (cash_session_id IS NOT NULL)");
            table.HasCheckConstraint("ck_expenses_void_all_or_none",
                "(voided_at IS NULL AND voided_by_user_id IS NULL AND void_reason IS NULL)"
                + " OR (voided_at IS NOT NULL AND voided_by_user_id IS NOT NULL AND void_reason IS NOT NULL AND btrim(void_reason) <> '')");
        });
        builder.HasKey(expense => expense.Id).HasName("pk_expenses");
        builder.Property(expense => expense.Id).ValueGeneratedNever();

        builder.HasOne<ExpenseCategory>().WithMany().HasForeignKey(expense => expense.ExpenseCategoryId)
            .HasConstraintName("fk_expenses_expense_categories_expense_category_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashSession>().WithMany().HasForeignKey(expense => expense.CashSessionId)
            .HasConstraintName("fk_expenses_cash_sessions_cash_session_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(expense => expense.CreatedByUserId)
            .HasConstraintName("fk_expenses_users_created_by_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(expense => expense.VoidedByUserId)
            .HasConstraintName("fk_expenses_users_voided_by_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(expense => expense.ExpenseDate).HasDatabaseName("ix_expenses_expense_date");
        builder.HasIndex(expense => expense.ExpenseCategoryId).HasDatabaseName("ix_expenses_expense_category_id");
        builder.HasIndex(expense => expense.CashSessionId).HasFilter("cash_session_id IS NOT NULL").HasDatabaseName("ix_expenses_cash_session_id");
        builder.HasIndex(expense => expense.CreatedByUserId).HasDatabaseName("ix_expenses_created_by_user_id");
        builder.HasIndex(expense => expense.VoidedByUserId).HasDatabaseName("ix_expenses_voided_by_user_id");
    }
}
