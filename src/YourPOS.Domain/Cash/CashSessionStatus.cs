namespace YourPOS.Domain.Cash;

/// <summary>Drawer session state (<c>cash_sessions.status</c>). A closed session is frozen.</summary>
public enum CashSessionStatus
{
    Open,
    Closed,
}
