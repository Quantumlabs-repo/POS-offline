namespace YourPOS.Domain.Returns;

/// <summary>How a return is refunded (<c>returns.refund_method</c>). Only <see cref="Cash"/> affects expected drawer cash.</summary>
public enum RefundMethod
{
    Cash,
    Card,
}
