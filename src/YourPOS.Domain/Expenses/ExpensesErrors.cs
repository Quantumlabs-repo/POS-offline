namespace YourPOS.Domain.Expenses;

/// <summary>Expenses error codes.</summary>
public static class ExpensesErrors
{
    public const string AmountNotPositive = "Expenses.AmountNotPositive";
    /// <summary>A drawer-paid expense needs the open cash session; any other source must not reference one.</summary>
    public const string DrawerSessionMismatch = "Expenses.DrawerSessionMismatch";
    public const string NotesTooLong = "Expenses.NotesTooLong";
    public const string AlreadyVoided = "Expenses.AlreadyVoided";
    public const string VoidReasonRequired = "Expenses.VoidReasonRequired";
    public const string VoidReasonTooLong = "Expenses.VoidReasonTooLong";
}
