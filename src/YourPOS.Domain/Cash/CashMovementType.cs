namespace YourPOS.Domain.Cash;

/// <summary>
/// Non-sale drawer effects (<c>cash_movements.movement_type</c>, D1): <see cref="CashIn"/> (+), <see cref="CashOut"/> (−),
/// <see cref="ExpensePayout"/> (−) and <see cref="ExpenseVoid"/> (+). The two expense types reference an expense.
/// </summary>
public enum CashMovementType
{
    CashIn,
    CashOut,
    ExpensePayout,
    ExpenseVoid,
}
