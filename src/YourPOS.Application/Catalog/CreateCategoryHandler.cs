using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Catalog;

/// <summary>Creates an active category; the name is unique case-insensitively (checked here, <c>ux_categories_name_ci</c> backstop).</summary>
internal sealed class CreateCategoryHandler(ICategoryRepository categories, IAuditTrail audit, IClock clock)
    : ICommandHandler<CreateCategoryCommand, Guid>
{
    private readonly ICategoryRepository _categories = categories;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Guid>> HandleAsync(CreateCategoryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = command.Name.Trim();
        if (await _categories.NameExistsAsync(name, null, ct).ConfigureAwait(false))
        {
            return CatalogFailures.DuplicateCategoryName;
        }

        var category = Category.Create(name, _clock.UtcNow);
        _categories.Add(category);
        _audit.Stage(new AuditEntry(
            StockAuditEvents.CategoryCreated,
            AuditEntityTypes.Category,
            category.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["categoryId"] = category.Id,
                ["name"] = category.Name,
            }));

        return Result.Success(category.Id);
    }
}
