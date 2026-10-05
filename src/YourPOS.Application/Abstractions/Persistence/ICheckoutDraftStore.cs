namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The single <c>checkout_drafts</c> row of this terminal (U4, ARCHITECTURE §5 and §11.4). Not a domain repository:
/// the draft is transient state, not history, and the one business table where the app role holds DELETE.
/// </summary>
public interface ICheckoutDraftStore
{
    /// <summary>
    /// The draft of the <c>'main'</c> terminal, or null. A draft whose cart is already a committed sale is treated as
    /// absent: it is a leftover of a save that raced with CompleteSale and must never be offered for recovery.
    /// </summary>
    Task<CheckoutDraft?> GetAsync(CancellationToken ct);

    /// <summary>
    /// One atomic <c>INSERT … ON CONFLICT (terminal_id) DO UPDATE</c> statement, executed immediately on the command's
    /// connection and transaction (the ownership and freshness guards are evaluated against the latest row version, so
    /// they hold against a concurrent save). Nothing is written when a sale with <see cref="CheckoutDraft.CartId"/> exists
    /// (<see cref="DraftSaveOutcome.CartAlreadyCompleted"/>, U4), when the stored draft belongs to another user
    /// (<see cref="DraftSaveOutcome.OwnedByAnotherUser"/>, U13) or when the stored draft is a newer save of the same cart
    /// (<see cref="DraftSaveOutcome.Stale"/>). A stored draft of an already-sold cart never blocks a save and is never
    /// returned by <see cref="GetAsync"/>, which also neutralizes a save that slipped in while CompleteSale was
    /// committing (its statement snapshot could not see the sale yet). Throws
    /// <see cref="ArgumentException"/> when the payload is not a JSON object, the version is not positive or the
    /// terminal id is not <see cref="CheckoutDraft.MainTerminal"/>.
    /// </summary>
    Task<DraftSaveOutcome> UpsertAsync(CheckoutDraft draft, CancellationToken ct);

    /// <summary>
    /// Stages deletion of the terminal's draft; it is executed by the command's
    /// <see cref="IUnitOfWork.SaveChangesAsync"/>, inside the same transaction (CompleteSale deletes the draft together
    /// with the sale). Deleting when no draft exists is a no-op.
    /// </summary>
    void Delete();
}
