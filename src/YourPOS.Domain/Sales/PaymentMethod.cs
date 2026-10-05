namespace YourPOS.Domain.Sales;

/// <summary>V1 tender types (<c>payments.method</c>, <c>CHECK IN ('CASH','CARD')</c>). Card is recorded only.</summary>
public enum PaymentMethod
{
    Cash,
    Card,
}
