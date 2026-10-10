namespace YourPOS.Presentation.Navigation;

/// <summary>
/// The only way pages change (ARCHITECTURE §11.2). A page ViewModel is resolved from DI per navigation (transient) and
/// disposed when left. A language switch NEVER navigates or recreates pages (DESIGN-SYSTEM §13.11). Permission checks
/// here are a convenience for the UI; the Application pipeline enforces.
/// </summary>
public interface INavigationService
{
    /// <summary>The current page ViewModel, or <see langword="null"/> before the first navigation / after <see cref="ResetAsync"/>.</summary>
    object? Current { get; }

    /// <summary>The destination of <see cref="Current"/>.</summary>
    NavigationDestination? CurrentDestination { get; }

    /// <summary>Every registered destination (not permission filtered), in registration order.</summary>
    IReadOnlyList<NavigationDestination> Destinations { get; }

    /// <summary>Raised after <see cref="Current"/> changed (before the new page's <c>OnNavigatedToAsync</c> completes, so it can show its loading state).</summary>
    event EventHandler? Navigated;

    /// <summary>Navigates to the destination registered for <typeparamref name="TViewModel"/>. False when refused (veto, unknown, not permitted).</summary>
    Task<bool> NavigateToAsync<TViewModel>(object? parameter = null, CancellationToken ct = default)
        where TViewModel : class;

    /// <summary>Navigates to <paramref name="destination"/>. False when refused (veto, not permitted).</summary>
    Task<bool> NavigateToAsync(NavigationDestination destination, object? parameter = null, CancellationToken ct = default);

    /// <summary>Whether the signed-in state may open <paramref name="destination"/> (UI convenience).</summary>
    bool IsPermitted(NavigationDestination destination);

    /// <summary>Leaves the current page without opening another (sign-out, return to startup). Honors <c>OnNavigatingFromAsync</c> unless <paramref name="force"/>.</summary>
    Task<bool> ResetAsync(bool force = false, CancellationToken ct = default);
}
