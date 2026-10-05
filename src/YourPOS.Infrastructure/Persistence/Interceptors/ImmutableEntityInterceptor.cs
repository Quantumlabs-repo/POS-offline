using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Purchasing;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Interceptors;

/// <summary>How the immutability rules of DATABASE.md §5 treat an entity type at SaveChanges.</summary>
public enum MutationPolicy
{
    /// <summary>Insert-only history (or migration/restore-owned data): Modified and Deleted are rejected.</summary>
    AppendOnly,

    /// <summary>Mutable master/configuration data that is never deleted (no DELETE privilege).</summary>
    NeverDeleted,

    /// <summary>Configuration rows that no history references (barcodes, role permissions, the checkout draft).</summary>
    Deletable,

    /// <summary><c>expenses</c>: insert plus a one-time void of the three void columns (D9).</summary>
    ExpenseVoidOnce,

    /// <summary><c>cash_sessions</c>: mutable while OPEN (opening fields never), frozen once CLOSED.</summary>
    CashSessionUntilClosed,
}

/// <summary>
/// The application layer of the layered immutability enforcement (DATABASE.md §5): throws before anything reaches the
/// database when a tracked change would modify or delete history. Grants and the three triggers remain the backstop.
/// Every mapped entity type must be classified (fail closed; a test asserts the table covers the model).
/// </summary>
public sealed class ImmutableEntityInterceptor : SaveChangesInterceptor
{
    public static readonly ImmutableEntityInterceptor Instance = new();

    private static readonly Dictionary<Type, MutationPolicy> Policies = new()
    {
        [typeof(Sale)] = MutationPolicy.AppendOnly,
        [typeof(SaleItem)] = MutationPolicy.AppendOnly,
        [typeof(Payment)] = MutationPolicy.AppendOnly,
        [typeof(Return)] = MutationPolicy.AppendOnly,
        [typeof(ReturnItem)] = MutationPolicy.AppendOnly,
        [typeof(Purchase)] = MutationPolicy.AppendOnly,
        [typeof(PurchaseItem)] = MutationPolicy.AppendOnly,
        [typeof(StockMovement)] = MutationPolicy.AppendOnly,
        [typeof(CashMovement)] = MutationPolicy.AppendOnly,
        [typeof(AuditLogRecord)] = MutationPolicy.AppendOnly,
        [typeof(Permission)] = MutationPolicy.AppendOnly,
        [typeof(DocumentNumberRetirementRecord)] = MutationPolicy.AppendOnly,

        // Only next_number moves, through IDocumentNumberAllocator's UPDATE … RETURNING, never through tracking.
        [typeof(DocumentCounterRecord)] = MutationPolicy.AppendOnly,

        [typeof(Category)] = MutationPolicy.NeverDeleted,
        [typeof(Product)] = MutationPolicy.NeverDeleted,
        [typeof(InventoryItem)] = MutationPolicy.NeverDeleted,
        [typeof(Customer)] = MutationPolicy.NeverDeleted,
        [typeof(Supplier)] = MutationPolicy.NeverDeleted,
        [typeof(ExpenseCategory)] = MutationPolicy.NeverDeleted,
        [typeof(User)] = MutationPolicy.NeverDeleted,
        [typeof(Role)] = MutationPolicy.NeverDeleted,
        [typeof(OwnerRecoveryRecord)] = MutationPolicy.NeverDeleted,
        [typeof(ApplicationSettingRecord)] = MutationPolicy.NeverDeleted,
        [typeof(LicenseInformationRecord)] = MutationPolicy.NeverDeleted,

        [typeof(Barcode)] = MutationPolicy.Deletable,
        [typeof(RolePermission)] = MutationPolicy.Deletable,
        [typeof(CheckoutDraftRecord)] = MutationPolicy.Deletable,

        [typeof(Expense)] = MutationPolicy.ExpenseVoidOnce,
        [typeof(CashSession)] = MutationPolicy.CashSessionUntilClosed,
    };

    private static readonly HashSet<string> ExpenseVoidProperties =
        new(StringComparer.Ordinal) { nameof(Expense.VoidedAt), nameof(Expense.VoidedByUserId), nameof(Expense.VoidReason) };

    private static readonly HashSet<string> CashSessionOpeningProperties =
        new(StringComparer.Ordinal) { nameof(CashSession.Id), nameof(CashSession.OpenedByUserId), nameof(CashSession.OpenedAt), nameof(CashSession.OpeningAmount) };

    private ImmutableEntityInterceptor()
    {
    }

    /// <summary>The classified entity types (for the coverage test).</summary>
    public static IReadOnlyDictionary<Type, MutationPolicy> Classification => Policies;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Validate(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Validate(eventData.Context);
        return ValueTask.FromResult(result);
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> for the first change that breaks a rule.</summary>
    public static void Validate(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        if (context.ChangeTracker.AutoDetectChangesEnabled)
        {
            context.ChangeTracker.DetectChanges();
        }

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                Check(entry);
            }
        }
    }

    private static void Check(EntityEntry entry)
    {
        var type = entry.Metadata.ClrType;
        if (!Policies.TryGetValue(type, out var policy))
        {
            throw Violation(type, entry.State, "the entity type is not classified");
        }

        var deleted = entry.State == EntityState.Deleted;
        switch (policy)
        {
            case MutationPolicy.Deletable:
                return;

            case MutationPolicy.NeverDeleted when !deleted:
                return;

            case MutationPolicy.ExpenseVoidOnce when !deleted:
                if (entry.OriginalValues[nameof(Expense.VoidedAt)] is not null)
                {
                    throw Violation(type, entry.State, "the expense is already voided");
                }

                if (ModifiedProperties(entry).FirstOrDefault(name => !ExpenseVoidProperties.Contains(name)) is { } expenseProperty)
                {
                    throw Violation(type, entry.State, $"only the void columns may change ({expenseProperty} changed)");
                }

                return;

            case MutationPolicy.CashSessionUntilClosed when !deleted:
                if (entry.OriginalValues[nameof(CashSession.Status)] is CashSessionStatus.Closed)
                {
                    throw Violation(type, entry.State, "the cash session is closed");
                }

                if (ModifiedProperties(entry).FirstOrDefault(CashSessionOpeningProperties.Contains) is { } openingProperty)
                {
                    throw Violation(type, entry.State, $"opening fields are immutable ({openingProperty} changed)");
                }

                return;

            default:
                throw Violation(type, entry.State, policy == MutationPolicy.AppendOnly ? "it is append-only history" : "it is never deleted");
        }
    }

    private static IEnumerable<string> ModifiedProperties(EntityEntry entry)
        => entry.Properties
            .Where(property => property.IsModified && !property.Metadata.IsShadowProperty() && property.Metadata.GetAfterSaveBehavior() != Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore)
            .Select(property => property.Metadata.Name);

    private static InvalidOperationException Violation(Type type, EntityState state, string reason)
        => new($"Refusing to save {type.Name} in state {state}: {reason} (DATABASE.md §5).");
}
