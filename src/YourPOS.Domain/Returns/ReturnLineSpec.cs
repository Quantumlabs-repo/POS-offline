using YourPOS.Domain.Common;

namespace YourPOS.Domain.Returns;

/// <summary>
/// One returned line, as computed by the return policy (refund and tax are the proportional, rounded shares of the
/// original sale line). <see cref="Restocked"/> = true creates a <c>RETURN</c> stock movement in the handler.
/// </summary>
public sealed record ReturnLineSpec(
    int LineNumber,
    Guid SaleItemId,
    Guid ProductId,
    Quantity Quantity,
    Money RefundAmount,
    Money TaxAmount,
    bool Restocked);
