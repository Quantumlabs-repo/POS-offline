using System.Text.Json;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The crash-recovery copy of the active cart (U4, U13; ARCHITECTURE §11.4, DATABASE.md §3.4). Not a sale: it has no
/// number and no stock, cash or financial effect.
/// </summary>
/// <param name="TerminalId">Always <see cref="MainTerminal"/> in V1 (the key keeps the table multi-terminal-ready).</param>
/// <param name="CartId">The client-generated UUIDv7 that becomes <c>Sale.Id</c> on completion (stale-save guard).</param>
/// <param name="OwnerUserId">The cashier who created and owns the draft; never changes (U13).</param>
/// <param name="CashSessionId">The session open when the cart was last saved (informational).</param>
/// <param name="Payload">
/// A JSON object (lines, sale-level discount, customer id). Never prices or totals as truth, payments, tendered amounts
/// or secrets. Its shape is versioned by <paramref name="PayloadVersion"/>.
/// </param>
/// <param name="PayloadVersion">Version of the payload shape (&gt; 0), for in-code upgrades.</param>
/// <param name="UpdatedAt">From <c>IClock</c> (UTC).</param>
public sealed record CheckoutDraft(
    string TerminalId,
    Guid CartId,
    Guid OwnerUserId,
    Guid? CashSessionId,
    JsonElement Payload,
    int PayloadVersion,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The only terminal id in V1 (<c>CHECK (terminal_id = 'main')</c>).</summary>
    public const string MainTerminal = "main";
}

/// <summary>
/// Result of <see cref="ICheckoutDraftStore.UpsertAsync"/>. An enum rather than a bool so that a handler cannot ignore
/// why nothing was written: each refusal maps to a different user-facing outcome (review B4).
/// </summary>
public enum DraftSaveOutcome
{
    /// <summary>The draft was inserted or updated.</summary>
    Saved,

    /// <summary>The terminal's draft belongs to another user (U13: no ownership transfer); nothing was written.</summary>
    OwnedByAnotherUser,

    /// <summary>
    /// A sale with this cart id is already committed (stale-save guard, U4): a late autosave of a completed cart must not
    /// resurrect it. Nothing was written; the cart should be reset.
    /// </summary>
    CartAlreadyCompleted,

    /// <summary>
    /// The stored draft of the same cart is newer than this save (<c>updated_at</c>), e.g. an autosave that was delayed
    /// behind a later one; nothing was written and the newer draft is kept. A different cart of the same owner is never
    /// refused as stale.
    /// </summary>
    Stale,
}
