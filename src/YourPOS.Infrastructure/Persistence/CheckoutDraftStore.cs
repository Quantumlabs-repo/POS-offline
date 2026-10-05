using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// <see cref="ICheckoutDraftStore"/> over <c>checkout_drafts</c> (U4, U13; DATABASE.md §3.4, ARCHITECTURE §11.4).
/// The upsert runs immediately on the command's connection/transaction; deletion is staged for the command's SaveChanges.
/// </summary>
public sealed class CheckoutDraftStore(PosDbContext context, StagedCheckoutDraftDeletion deletion) : ICheckoutDraftStore
{
    /// <summary>
    /// One statement, so the guards are atomic with the write (review B4/B5):
    /// <list type="bullet">
    /// <item>No row is proposed at all when a sale with this cart id exists (stale-save guard, U4).</item>
    /// <item>The conflict update applies only when the stored draft has the same owner (U13) and, for the same cart, is
    /// not newer than this save (<c>updated_at &lt;=</c>, so a delayed autosave cannot overwrite a later one; equal
    /// timestamps are accepted). A new cart of the same owner always replaces the stored one: timestamps are only
    /// comparable within one cart's autosave sequence, and clock skew must not refuse a fresh cart;
    /// or when the stored draft's own cart is already sold (a leftover that must never block the next cart). ON CONFLICT
    /// evaluates this against the latest row version, so it holds against a concurrent save.</item>
    /// <item>The final SELECT classifies a refusal. It reads the statement snapshot: in the (single-terminal, practically
    /// impossible) case of a row committed concurrently by another user it reports <c>STALE</c> instead of
    /// <c>OTHER_USER</c>; either way nothing was written.</item>
    /// </list>
    /// </summary>
    internal const string UpsertSql = """
        WITH saved AS (
            INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, cash_session_id, payload, payload_version, updated_at)
            SELECT @terminal_id, @cart_id, @user_id, @cash_session_id, @payload, @payload_version, @updated_at
             WHERE NOT EXISTS (SELECT 1 FROM pos.sales s WHERE s.id = @cart_id)
            ON CONFLICT (terminal_id) DO UPDATE
               SET cart_id = EXCLUDED.cart_id,
                   user_id = EXCLUDED.user_id,
                   cash_session_id = EXCLUDED.cash_session_id,
                   payload = EXCLUDED.payload,
                   payload_version = EXCLUDED.payload_version,
                   updated_at = EXCLUDED.updated_at
             WHERE (pos.checkout_drafts.user_id = EXCLUDED.user_id
                    AND (pos.checkout_drafts.cart_id <> EXCLUDED.cart_id OR pos.checkout_drafts.updated_at <= EXCLUDED.updated_at))
                OR EXISTS (SELECT 1 FROM pos.sales s WHERE s.id = pos.checkout_drafts.cart_id)
            RETURNING 1)
        SELECT CASE
                 WHEN EXISTS (SELECT 1 FROM saved) THEN 'SAVED'
                 WHEN EXISTS (SELECT 1 FROM pos.sales s WHERE s.id = @cart_id) THEN 'CART_COMPLETED'
                 WHEN EXISTS (SELECT 1 FROM pos.checkout_drafts d WHERE d.terminal_id = @terminal_id AND d.user_id <> @user_id) THEN 'OTHER_USER'
                 ELSE 'STALE'
               END
        """;

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly StagedCheckoutDraftDeletion _deletion = deletion ?? throw new ArgumentNullException(nameof(deletion));

    public async Task<CheckoutDraft?> GetAsync(CancellationToken ct)
    {
        // A draft whose cart is already sold is ignored, not deleted: a read has no side effect (it may run outside a
        // command transaction), and the next save overwrites the leftover (UpsertSql).
        var record = await _context.CheckoutDrafts.AsNoTracking()
            .Where(draft => draft.TerminalId == CheckoutDraft.MainTerminal)
            .Where(draft => !_context.Sales.Any(sale => sale.Id == draft.CartId))
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (record is null)
        {
            return null;
        }

        using var payload = JsonDocument.Parse(record.Payload);
        return new CheckoutDraft(
            record.TerminalId,
            record.CartId,
            record.UserId,
            record.CashSessionId,
            payload.RootElement.Clone(),
            record.PayloadVersion,
            record.UpdatedAt);
    }

    public async Task<DraftSaveOutcome> UpsertAsync(CheckoutDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!string.Equals(draft.TerminalId, CheckoutDraft.MainTerminal, StringComparison.Ordinal))
        {
            throw new ArgumentException("V1 has exactly one terminal ('main').", nameof(draft));
        }

        if (draft.Payload.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("The draft payload must be a JSON object.", nameof(draft));
        }

        if (draft.PayloadVersion <= 0)
        {
            throw new ArgumentException("The payload version must be positive.", nameof(draft));
        }

        var outcome = await _context.Database.ScalarAsync<string>(
            UpsertSql,
            parameters =>
            {
                parameters.AddWithValue("terminal_id", NpgsqlDbType.Text, draft.TerminalId);
                parameters.AddWithValue("cart_id", NpgsqlDbType.Uuid, draft.CartId);
                parameters.AddWithValue("user_id", NpgsqlDbType.Uuid, draft.OwnerUserId);
                parameters.AddWithValue("cash_session_id", NpgsqlDbType.Uuid, (object?)draft.CashSessionId ?? DBNull.Value);
                parameters.AddWithValue("payload", NpgsqlDbType.Jsonb, draft.Payload.GetRawText());
                parameters.AddWithValue("payload_version", NpgsqlDbType.Integer, draft.PayloadVersion);
                parameters.AddWithValue("updated_at", NpgsqlDbType.TimestampTz, draft.UpdatedAt.ToUniversalTime());
            },
            ct).ConfigureAwait(false);
        return outcome switch
        {
            "SAVED" => DraftSaveOutcome.Saved,
            "CART_COMPLETED" => DraftSaveOutcome.CartAlreadyCompleted,
            "OTHER_USER" => DraftSaveOutcome.OwnedByAnotherUser,
            "STALE" => DraftSaveOutcome.Stale,
            _ => throw new InvalidOperationException($"Unexpected checkout draft upsert outcome '{outcome}'."),
        };
    }

    public void Delete() => _deletion.Stage(CheckoutDraft.MainTerminal);
}
