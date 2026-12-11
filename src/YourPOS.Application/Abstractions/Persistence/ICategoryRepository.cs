using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>The Category aggregate over the scoped unit of work (ARCHITECTURE §5). Concurrent edits are caught by <c>xmin</c>.</summary>
public interface ICategoryRepository
{
    Task<Category?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// True when another category (any state) already has <paramref name="name"/>, compared like
    /// <c>ux_categories_name_ci</c> (<c>lower(name)</c> on the trimmed name). <paramref name="excludingId"/> skips the category being edited.
    /// </summary>
    Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken ct);

    void Add(Category category);
}
