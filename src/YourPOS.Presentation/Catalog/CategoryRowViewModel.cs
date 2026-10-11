using YourPOS.Application.Catalog;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Catalog;

/// <summary>One row of the Categories grid.</summary>
public sealed class CategoryRowViewModel(CategoryDto dto)
{
    public Guid Id { get; } = dto.CategoryId;

    public string Name { get; } = dto.Name;

    public int ProductCount { get; } = dto.ProductCount;

    public string ProductCountText { get; } = dto.ProductCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsActive { get; } = dto.IsActive;

    public LocalizedText Status { get; } = LocalizedText.Of(dto.IsActive ? "Catalog.Status.Active" : "Catalog.Status.Inactive");

    public BadgeTone StatusTone { get; } = dto.IsActive ? BadgeTone.Success : BadgeTone.Neutral;

    public LocalizedText ToggleLabel => LocalizedText.Of(IsActive ? "Catalog.Deactivate.Button" : "Catalog.Activate.Button");
}
