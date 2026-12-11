using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

/// <summary>
/// Renames a category. The identical trimmed name (ordinal) is a no-op; a case-only rename of the same category is
/// allowed because the uniqueness check excludes the category itself.
/// </summary>
internal sealed class UpdateCategoryHandler(ICategoryRepository categories, IAuditTrail audit, IClock clock)
    : ICommandHandler<UpdateCategoryCommand, Unit>
{
    private readonly ICategoryRepository _categories = categories;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(UpdateCategoryCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var category = await _categories.GetAsync(command.CategoryId, ct).ConfigureAwait(false);
        if (category is null)
        {
            return CatalogFailures.CategoryNotFound;
        }

        var name = command.Name.Trim();
        if (string.Equals(name, category.Name, StringComparison.Ordinal))
        {
            return Result.Success(Unit.Value);
        }

        if (await _categories.NameExistsAsync(name, category.Id, ct).ConfigureAwait(false))
        {
            return CatalogFailures.DuplicateCategoryName;
        }

        var oldName = category.Name;
        category.Rename(name, _clock.UtcNow);
        _audit.Stage(new AuditEntry(
            StockAuditEvents.CategoryUpdated,
            AuditEntityTypes.Category,
            category.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["categoryId"] = category.Id,
                ["oldName"] = oldName,
                ["newName"] = category.Name,
            }));

        return Result.Success(Unit.Value);
    }
}
