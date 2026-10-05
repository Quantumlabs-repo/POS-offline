using YourPOS.Domain.Cash;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>The cash drawer session aggregate and its append-only movements (ARCHITECTURE §5, DATABASE.md §8).</summary>
public interface ICashSessionRepository
{
    /// <summary>
    /// Step 1 of the D2 lock order: the single OPEN session, locked <c>FOR UPDATE</c> and tracked, or null when no
    /// session is open. Must run inside the command transaction; throws <see cref="InvalidOperationException"/> otherwise.
    /// </summary>
    Task<CashSession?> GetOpenForUpdateAsync(CancellationToken ct);

    /// <summary>
    /// The D1 expected drawer amount (DATABASE.md §8): opening amount + cash payments − cash refunds + CASH_IN and
    /// EXPENSE_VOID movements − CASH_OUT and EXPENSE_PAYOUT movements. Reads within the current transaction.
    /// Throws <see cref="InvalidOperationException"/> when the session does not exist.
    /// </summary>
    Task<Money> ComputeExpectedCashAsync(Guid sessionId, CancellationToken ct);

    void Add(CashSession session);

    void AddMovement(CashMovement movement);
}
