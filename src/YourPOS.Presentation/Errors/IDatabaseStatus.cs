namespace YourPOS.Presentation.Errors;

/// <summary>
/// Whether the local database currently answers (DESIGN-SYSTEM §8.6). The status bar shows the Danger indicator while it
/// does not; recovery is automatic (re-check loop) and posts "Database connection restored.".
/// <see cref="Changed"/> may be raised on a timer thread; subscribers marshal to the UI thread.
/// </summary>
public interface IDatabaseStatus
{
    bool IsAvailable { get; }

    event EventHandler? Changed;

    /// <summary>A use case failed with <c>DatabaseUnavailable</c>: mark the database unavailable and start re-checking.</summary>
    void ReportUnavailable();
}
