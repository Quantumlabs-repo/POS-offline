using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// <see cref="IDocumentNumberAllocator"/> (U2, DATABASE.md §6): the one sanctioned raw <c>UPDATE … RETURNING</c> in the
/// write path. Runs on the command's connection and transaction; the counter row lock is held until COMMIT/ROLLBACK.
/// </summary>
public sealed class DocumentNumberAllocator(PosDbContext context) : IDocumentNumberAllocator
{
    internal const string AllocateSql =
        "UPDATE pos.document_counters SET next_number = next_number + 1 WHERE document_type = @document_type RETURNING next_number - 1";

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<long> NextAsync(DocumentKind kind, CancellationToken ct)
    {
        var code = EnumCode.ToCode(kind);
        _context.Database.RequireTransaction(nameof(NextAsync));
        var number = await _context.Database.ScalarAsync<long?>(
            AllocateSql,
            parameters => parameters.AddWithValue("document_type", NpgsqlDbType.Text, code),
            ct).ConfigureAwait(false);
        return number ?? throw new InvalidOperationException($"The document counter '{code}' is missing (the initial migration seeds it).");
    }
}
