namespace YourPOS.Domain.Cash;

/// <summary>Cash error codes.</summary>
public static class CashErrors
{
    public const string SessionClosed = "Cash.SessionClosed";
    public const string NegativeOpeningAmount = "Cash.NegativeOpeningAmount";
    public const string NegativeCountedAmount = "Cash.NegativeCountedAmount";
    public const string AmountNotPositive = "Cash.AmountNotPositive";
    public const string ReasonRequired = "Cash.ReasonRequired";
    public const string ReasonTooLong = "Cash.ReasonTooLong";
    public const string ClosingNoteTooLong = "Cash.ClosingNoteTooLong";
    /// <summary>The close instant precedes the open instant (clock moved backwards).</summary>
    public const string ClosedBeforeOpened = "Cash.ClosedBeforeOpened";
}
