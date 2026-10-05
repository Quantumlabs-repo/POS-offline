using YourPOS.Domain.Common;

namespace YourPOS.Domain.Cash;

/// <summary>
/// A drawer session (DATABASE §3.9 <c>cash_sessions</c>, ARCHITECTURE §3.9): open → closed, once. While open it
/// accepts <see cref="Record"/>; <see cref="Close"/> stores the expected/counted snapshot and freezes it
/// (<c>trg_cash_sessions_guard</c> is the database backstop). At most one open session is a database/handler rule.
/// <see cref="DifferenceAmount"/> mirrors the generated column <c>counted_amount − expected_amount</c>.
/// </summary>
public sealed class CashSession
{
    public const int ClosingNoteMaxLength = 1000;

    private CashSession()
    {
    }

    public Guid Id { get; private set; }

    public CashSessionStatus Status { get; private set; }

    public Guid OpenedByUserId { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public Money OpeningAmount { get; private set; }

    public Guid? ClosedByUserId { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public Money? ExpectedAmount { get; private set; }

    public Money? CountedAmount { get; private set; }

    /// <summary>Counted − expected; database-generated (<c>GENERATED ALWAYS … STORED</c>), set here for in-memory use.</summary>
    public Money? DifferenceAmount { get; private set; }

    public string? ClosingNote { get; private set; }

    public bool IsOpen => Status == CashSessionStatus.Open;

    public static DomainResult<CashSession> Open(Guid openedByUserId, Money openingAmount, DateTimeOffset now)
    {
        if (openingAmount.IsNegative)
        {
            return DomainResult<CashSession>.Failure(CashErrors.NegativeOpeningAmount);
        }

        return DomainResult<CashSession>.Success(new CashSession
        {
            Id = Guid.CreateVersion7(),
            Status = CashSessionStatus.Open,
            OpenedByUserId = Ensure.NotEmpty(openedByUserId),
            OpenedAt = Ensure.Utc(now),
            OpeningAmount = openingAmount,
        });
    }

    /// <summary>
    /// Records a non-sale drawer movement in this open session: amount &gt; 0, reason 1–500 characters; an expense id
    /// exactly for <see cref="CashMovementType.ExpensePayout"/> and <see cref="CashMovementType.ExpenseVoid"/>
    /// (a mismatch is a programming error and throws).
    /// </summary>
    public DomainResult<CashMovement> Record(CashMovementType type, Money amount, string? reason, Guid? expenseId, Guid userId, DateTimeOffset now)
    {
        Ensure.Defined(type);
        Ensure.NotEmpty(userId);
        Ensure.NotEmpty(expenseId);
        Ensure.Utc(now);
        if (CashMovement.RequiresExpense(type) != (expenseId is not null))
        {
            throw new ArgumentException($"Movement type {type} {(CashMovement.RequiresExpense(type) ? "requires" : "must not have")} an expense id.", nameof(expenseId));
        }

        if (!IsOpen)
        {
            return DomainResult<CashMovement>.Failure(CashErrors.SessionClosed);
        }

        if (!amount.IsPositive)
        {
            return DomainResult<CashMovement>.Failure(CashErrors.AmountNotPositive);
        }

        var trimmedReason = TextRules.NullIfBlank(reason);
        if (trimmedReason is null)
        {
            return DomainResult<CashMovement>.Failure(CashErrors.ReasonRequired);
        }

        return trimmedReason.Length > CashMovement.ReasonMaxLength
            ? DomainResult<CashMovement>.Failure(CashErrors.ReasonTooLong)
            : DomainResult<CashMovement>.Success(new CashMovement(Id, type, amount, trimmedReason, expenseId, userId, now));
    }

    /// <summary>
    /// Closes the session once (ARCHITECTURE §8.4): stores the expected snapshot computed by the handler, the counted
    /// amount (≥ 0), the optional note (≤ 1000) and the closing user; the close instant must not precede the opening.
    /// </summary>
    public DomainResult Close(Money expectedAmount, Money countedAmount, string? closingNote, Guid closedByUserId, DateTimeOffset now)
    {
        Ensure.NotEmpty(closedByUserId);
        Ensure.Utc(now);
        if (!IsOpen)
        {
            return DomainResult.Failure(CashErrors.SessionClosed);
        }

        if (countedAmount.IsNegative)
        {
            return DomainResult.Failure(CashErrors.NegativeCountedAmount);
        }

        var note = TextRules.NullIfBlank(closingNote);
        if (note is { Length: > ClosingNoteMaxLength })
        {
            return DomainResult.Failure(CashErrors.ClosingNoteTooLong);
        }

        if (now < OpenedAt)
        {
            return DomainResult.Failure(CashErrors.ClosedBeforeOpened);
        }

        Status = CashSessionStatus.Closed;
        ClosedByUserId = closedByUserId;
        ClosedAt = now;
        ExpectedAmount = expectedAmount;
        CountedAmount = countedAmount;
        DifferenceAmount = countedAmount - expectedAmount;
        ClosingNote = note;
        return DomainResult.Success();
    }
}
