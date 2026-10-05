using YourPOS.Domain.Common;

namespace YourPOS.Domain.Purchasing;

/// <summary>One received line: <see cref="LineTotal"/> is round(quantity × unit cost), computed by the caller.</summary>
public sealed record PurchaseLineSpec(int LineNumber, Guid ProductId, Quantity Quantity, Money UnitCost, Money LineTotal);
