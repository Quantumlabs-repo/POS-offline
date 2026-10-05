using YourPOS.Domain.Common;

namespace YourPOS.Domain.Cash;

/// <summary>
/// An append-only drawer movement (DATABASE §3.9 <c>cash_movements</c>), created only by <see cref="CashSession.Record"/>.
/// <see cref="Amount"/> is always positive; the direction comes from <see cref="MovementType"/>.
/// </summary>
public sealed class CashMovement
{
    public const int ReasonMaxLength = 500;

    private CashMovement()
    {
    }

    internal CashMovement(Guid cashSessionId, CashMovementType movementType, Money amount, string reason, Guid? expenseId, Guid userId, DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        CashSessionId = cashSessionId;
        MovementType = movementType;
        Amount = amount;
        Reason = reason;
        ExpenseId = expenseId;
        UserId = userId;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    public Guid CashSessionId { get; private set; }

    public CashMovementType MovementType { get; private set; }

    public Money Amount { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public Guid? ExpenseId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Signed effect on expected drawer cash: + for cash in and expense voids, − for cash out and expense payouts.</summary>
    public Money DrawerEffect() => MovementType is CashMovementType.CashIn or CashMovementType.ExpenseVoid ? Amount : -Amount;

    internal static bool RequiresExpense(CashMovementType type) => type is CashMovementType.ExpensePayout or CashMovementType.ExpenseVoid;
}
