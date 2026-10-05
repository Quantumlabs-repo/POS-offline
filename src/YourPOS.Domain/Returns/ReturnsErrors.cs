namespace YourPOS.Domain.Returns;

/// <summary>Returns error codes (<see cref="Return.Create"/>). Line-level codes carry a <c>lineNumber</c> argument.</summary>
public static class ReturnsErrors
{
    public const string NoLines = "Returns.NoLines";
    public const string InvalidLineNumbering = "Returns.InvalidLineNumbering";
    public const string QuantityNotPositive = "Returns.QuantityNotPositive";
    public const string NegativeAmount = "Returns.NegativeAmount";
    public const string ReasonRequired = "Returns.ReasonRequired";
    public const string ReasonTooLong = "Returns.ReasonTooLong";
}
