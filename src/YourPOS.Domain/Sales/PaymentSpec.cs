using YourPOS.Domain.Common;

namespace YourPOS.Domain.Sales;

/// <summary>
/// One tender: <see cref="Amount"/> is the amount applied to the sale (net of change); <see cref="TenderedAmount"/> is
/// the cash handed over (cash only); <see cref="Reference"/> is an optional card approval code (card only, never a
/// card number).
/// </summary>
public sealed record PaymentSpec(PaymentMethod Method, Money Amount, Money? TenderedAmount = null, string? Reference = null);
