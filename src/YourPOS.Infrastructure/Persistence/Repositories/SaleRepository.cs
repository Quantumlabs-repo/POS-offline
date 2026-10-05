using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Sales;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="ISaleRepository"/> (DATABASE.md §3.4, §3.6).</summary>
public sealed class SaleRepository(PosDbContext context) : ISaleRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public Task<Sale?> GetAsync(Guid id, CancellationToken ct)
        => _context.Sales
            .Include(sale => sale.Items)
            .Include(sale => sale.Payments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(sale => sale.Id == id, ct);

    public async Task LockForReturnAsync(Guid saleId, CancellationToken ct)
    {
        _context.Database.RequireTransaction(nameof(LockForReturnAsync));
        await _context.Database.ExecuteAsync(
            "SELECT pg_advisory_xact_lock(hashtextextended('sale:' || @sale_id::text, 0))",
            parameters => parameters.AddWithValue("sale_id", NpgsqlDbType.Uuid, saleId),
            async (command, token) => await command.ExecuteNonQueryAsync(token).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    public void Add(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        _context.Sales.Add(sale);
    }
}
