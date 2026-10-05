using YourPOS.Domain.Common;

namespace YourPOS.Domain.Sales;

/// <summary>An immutable tender of a sale (DATABASE §3.4 <c>payments</c>). Change is derived, never stored.</summary>
public sealed class Payment
{
    public const int ReferenceMaxLength = 20;

    private Payment()
    {
    }

    internal Payment(Guid saleId, PaymentMethod method, Money amount, Money? tenderedAmount, string? reference)
    {
        Id = Guid.CreateVersion7();
        SaleId = saleId;
        Method = method;
        Amount = amount;
        TenderedAmount = tenderedAmount;
        Reference = reference;
    }

    public Guid Id { get; private set; }

    public Guid SaleId { get; private set; }

    public PaymentMethod Method { get; private set; }

    /// <summary>Amount applied to the sale, net of change; always positive.</summary>
    public Money Amount { get; private set; }

    public Money? TenderedAmount { get; private set; }

    public string? Reference { get; private set; }

    /// <summary>Change handed back: tendered − applied amount (zero when nothing extra was tendered).</summary>
    public Money ChangeGiven() => TenderedAmount is { } tendered ? tendered - Amount : Money.Zero;
}
