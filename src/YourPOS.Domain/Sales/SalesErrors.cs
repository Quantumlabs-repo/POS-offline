namespace YourPOS.Domain.Sales;

/// <summary>Sales error codes (<see cref="Sale.Complete"/>). Line-level codes carry a <c>lineNumber</c> argument.</summary>
public static class SalesErrors
{
    public const string NoLines = "Sales.NoLines";
    public const string InvalidLineNumbering = "Sales.InvalidLineNumbering";
    public const string QuantityNotPositive = "Sales.QuantityNotPositive";
    public const string QuantityNotIntegral = "Sales.QuantityNotIntegral";
    public const string NegativeAmount = "Sales.NegativeAmount";
    public const string DiscountExceedsSubtotal = "Sales.DiscountExceedsSubtotal";
    public const string LineTotalMismatch = "Sales.LineTotalMismatch";
    public const string PaymentAmountNotPositive = "Sales.PaymentAmountNotPositive";
    public const string PaymentTotalMismatch = "Sales.PaymentTotalMismatch";
    public const string PaymentsNotAllowedForZeroTotal = "Sales.PaymentsNotAllowedForZeroTotal";
    public const string MultipleCashPayments = "Sales.MultipleCashPayments";
    public const string TenderedNotAllowed = "Sales.TenderedNotAllowed";
    public const string TenderedLessThanAmount = "Sales.TenderedLessThanAmount";
    public const string ReferenceNotAllowed = "Sales.ReferenceNotAllowed";
    public const string ReferenceTooLong = "Sales.ReferenceTooLong";
}
