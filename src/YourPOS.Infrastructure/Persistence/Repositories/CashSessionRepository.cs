using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="ICashSessionRepository"/> (DATABASE.md §8, D1, D2 step 1).</summary>
public sealed class CashSessionRepository(PosDbContext context) : ICashSessionRepository
{
    /// <summary>
    /// The D1 formula (DATABASE.md §8). <c>payments</c>/<c>returns</c> are the source of truth for till cash;
    /// <c>cash_movements</c> hold only non-sale drawer effects; <c>expenses.amount</c> is never summed (no double count).
    /// </summary>
    internal const string ExpectedCashSql = """
        SELECT cs.opening_amount
             + COALESCE((SELECT SUM(p.amount) FROM pos.payments p JOIN pos.sales s ON s.id = p.sale_id
                         WHERE s.cash_session_id = cs.id AND p.method = 'CASH'), 0)
             - COALESCE((SELECT SUM(r.refund_total) FROM pos.returns r
                         WHERE r.cash_session_id = cs.id AND r.refund_method = 'CASH'), 0)
             + COALESCE((SELECT SUM(m.amount) FROM pos.cash_movements m
                         WHERE m.cash_session_id = cs.id AND m.movement_type IN ('CASH_IN', 'EXPENSE_VOID')), 0)
             - COALESCE((SELECT SUM(m.amount) FROM pos.cash_movements m
                         WHERE m.cash_session_id = cs.id AND m.movement_type IN ('CASH_OUT', 'EXPENSE_PAYOUT')), 0)
        FROM pos.cash_sessions cs
        WHERE cs.id = @session_id
        """;

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<CashSession?> GetOpenForUpdateAsync(CancellationToken ct)
    {
        _context.Database.RequireTransaction(nameof(GetOpenForUpdateAsync));
        var sessions = await _context.CashSessions
            .FromSql($"SELECT cs.*, cs.xmin FROM pos.cash_sessions cs WHERE cs.status = 'OPEN' FOR UPDATE")
            .ToListAsync(ct).ConfigureAwait(false);

        // ux_cash_sessions_single_open guarantees at most one.
        return sessions.Count switch
        {
            0 => null,
            1 => sessions[0],
            _ => throw new InvalidOperationException("More than one OPEN cash session exists; ux_cash_sessions_single_open is missing."),
        };
    }

    public async Task<Money> ComputeExpectedCashAsync(Guid sessionId, CancellationToken ct)
    {
        var expected = await _context.Database.ScalarAsync<decimal?>(
            ExpectedCashSql,
            parameters => parameters.AddWithValue("session_id", NpgsqlDbType.Uuid, sessionId),
            ct).ConfigureAwait(false);
        return expected is { } amount
            ? new Money(amount)
            : throw new InvalidOperationException($"Cash session {sessionId} does not exist.");
    }

    public void Add(CashSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _context.CashSessions.Add(session);
    }

    public void AddMovement(CashMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        _context.CashMovements.Add(movement);
    }
}
