using YourPOS.Domain.Common;

namespace YourPOS.Domain.Inventory;

/// <summary>The product's average cost before and after a posting or a correction (audit <c>product.cost_changed</c> / <c>product.cost_corrected</c>).</summary>
public readonly record struct AverageCostChange(Money OldAverageCost, Money NewAverageCost)
{
    public bool IsChanged => OldAverageCost != NewAverageCost;
}
