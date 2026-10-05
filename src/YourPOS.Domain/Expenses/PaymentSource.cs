namespace YourPOS.Domain.Expenses;

/// <summary>Where an expense was paid from (<c>expenses.payment_source</c>, <c>CHECK IN ('CASH_DRAWER','OTHER')</c>).</summary>
public enum PaymentSource
{
    CashDrawer,
    Other,
}
