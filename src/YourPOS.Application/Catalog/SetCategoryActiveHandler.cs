using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

/// <summary>Activates or deactivates a category (its products stay in it); already in that state → no-op.</summary>
internal sealed class SetCategoryActiveHandler(ICategoryRepository categories, IAuditTrail audit, IClock clock)
    : ICommandHandler<SetCategoryActiveCommand, Unit>
{
    private readonly ICategoryRepository _categories = categories;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(SetCategoryActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var category = await _categories.GetAsync(command.CategoryId, ct).ConfigureAwait(false);
        if (category is null)
        {
            return CatalogFailures.CategoryNotFound;
        }

        if (category.IsActive == command.IsActive)
        {
            return Result.Success(Unit.Value);
        }

        var now = _clock.UtcNow;
        if (command.IsActive)
        {
            category.Activate(now);
        }
        else
        {
            category.Deactivate(now);
        }

        _audit.Stage(new AuditEntry(
            command.IsActive ? StockAuditEvents.CategoryActivated : StockAuditEvents.CategoryDeactivated,
            AuditEntityTypes.Category,
            category.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["categoryId"] = category.Id }));

        return Result.Success(Unit.Value);
    }
}
