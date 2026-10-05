using YourPOS.Domain.Common;

namespace YourPOS.Domain.Expenses;

/// <summary>
/// A business expense (DATABASE §3.7 <c>expenses</c>, ARCHITECTURE §3.7). Immutable once created except for a one-time
/// <see cref="Void"/> (D9). A drawer-paid expense references the open cash session; the handler records the matching
/// <c>EXPENSE_PAYOUT</c> / <c>EXPENSE_VOID</c> cash movement.
/// </summary>
public sealed class Expense
{
    public const int NotesMaxLength = 2000;
    public const int VoidReasonMaxLength = 500;

    private Expense()
    {
    }

    public Guid Id { get; private set; }

    public Guid ExpenseCategoryId { get; private set; }

    public Money Amount { get; private set; }

    /// <summary>Business date the expense applies to (may be back-dated).</summary>
    public DateOnly ExpenseDate { get; private set; }

    public PaymentSource PaymentSource { get; private set; }

    public Guid? CashSessionId { get; private set; }

    public string? Notes { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? VoidedAt { get; private set; }

    public Guid? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public bool IsVoided => VoidedAt is not null;

    /// <summary>
    /// Creates an expense: amount &gt; 0; <see cref="PaymentSource.CashDrawer"/> exactly when a cash session is given;
    /// notes ≤ 2000 characters (blank becomes null). Category activity is a handler rule.
    /// </summary>
    /// <param name="expenseCategoryId">The (active) category.</param>
    /// <param name="amount">The positive amount.</param>
    /// <param name="expenseDate">The business date the expense applies to.</param>
    /// <param name="paymentSource">Drawer or other.</param>
    /// <param name="cashSessionId">The open session for a drawer-paid expense; otherwise null.</param>
    /// <param name="notes">Optional notes.</param>
    /// <param name="createdByUserId">The creating user.</param>
    /// <param name="now">Creation instant (UTC).</param>
    public static DomainResult<Expense> Create(
        Guid expenseCategoryId,
        Money amount,
        DateOnly expenseDate,
        PaymentSource paymentSource,
        Guid? cashSessionId,
        string? notes,
        Guid createdByUserId,
        DateTimeOffset now)
    {
        Ensure.Defined(paymentSource);
        if (!amount.IsPositive)
        {
            return DomainResult<Expense>.Failure(ExpensesErrors.AmountNotPositive);
        }

        if ((paymentSource == PaymentSource.CashDrawer) != (cashSessionId is not null))
        {
            return DomainResult<Expense>.Failure(ExpensesErrors.DrawerSessionMismatch);
        }

        var trimmedNotes = TextRules.NullIfBlank(notes);
        if (trimmedNotes is { Length: > NotesMaxLength })
        {
            return DomainResult<Expense>.Failure(ExpensesErrors.NotesTooLong);
        }

        return DomainResult<Expense>.Success(new Expense
        {
            Id = Guid.CreateVersion7(),
            ExpenseCategoryId = Ensure.NotEmpty(expenseCategoryId),
            Amount = amount,
            ExpenseDate = expenseDate,
            PaymentSource = paymentSource,
            CashSessionId = Ensure.NotEmpty(cashSessionId),
            Notes = trimmedNotes,
            CreatedByUserId = Ensure.NotEmpty(createdByUserId),
            CreatedAt = Ensure.Utc(now),
        });
    }

    /// <summary>Voids the expense once (D9; <c>trg_expenses_void_once</c> is the database backstop). Reason 1–500 characters.</summary>
    public DomainResult Void(string? reason, Guid voidedByUserId, DateTimeOffset now)
    {
        Ensure.NotEmpty(voidedByUserId);
        Ensure.Utc(now);
        if (IsVoided)
        {
            return DomainResult.Failure(ExpensesErrors.AlreadyVoided);
        }

        var trimmedReason = TextRules.NullIfBlank(reason);
        if (trimmedReason is null)
        {
            return DomainResult.Failure(ExpensesErrors.VoidReasonRequired);
        }

        if (trimmedReason.Length > VoidReasonMaxLength)
        {
            return DomainResult.Failure(ExpensesErrors.VoidReasonTooLong);
        }

        VoidedAt = now;
        VoidedByUserId = voidedByUserId;
        VoidReason = trimmedReason;
        return DomainResult.Success();
    }
}
