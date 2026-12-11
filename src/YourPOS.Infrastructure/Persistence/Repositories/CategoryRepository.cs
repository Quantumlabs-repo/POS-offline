using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Catalog;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="ICategoryRepository"/> over the scoped context (ARCHITECTURE §5).</summary>
public sealed class CategoryRepository(PosDbContext context) : ICategoryRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public Task<Category?> GetAsync(Guid id, CancellationToken ct)
        => _context.Categories.SingleOrDefaultAsync(category => category.Id == id, ct);

    public async Task<bool> NameExistsAsync(string name, Guid? excludingId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(name);

        // lower(name) = lower(@name) on the trimmed name is exactly the ux_categories_name_ci rule (DATABASE.md §3.1) and is
        // served by that index.
        var exists = await _context.Database.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pos.categories WHERE lower(name) = lower(@name) AND (@excluding::uuid IS NULL OR id <> @excluding::uuid))",
            parameters =>
            {
                parameters.AddWithValue("name", NpgsqlDbType.Text, name.Trim());
                parameters.AddWithValue("excluding", NpgsqlDbType.Uuid, (object?)excludingId ?? DBNull.Value);
            },
            ct).ConfigureAwait(false);
        return exists;
    }

    public void Add(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        _context.Categories.Add(category);
    }
}
