namespace YourPOS.Domain.Purchasing;

/// <summary>Purchasing error codes (<see cref="Purchase.Receive"/>). Line-level codes carry a <c>lineNumber</c> argument.</summary>
public static class PurchasingErrors
{
    public const string NoLines = "Purchasing.NoLines";
    public const string InvalidLineNumbering = "Purchasing.InvalidLineNumbering";
    public const string QuantityNotPositive = "Purchasing.QuantityNotPositive";
    public const string NegativeAmount = "Purchasing.NegativeAmount";
    public const string InvoiceReferenceTooLong = "Purchasing.InvoiceReferenceTooLong";
    public const string NotesTooLong = "Purchasing.NotesTooLong";
}
