namespace YourPOS.Presentation.Navigation;

/// <summary>
/// Optional lifecycle of a page ViewModel (ARCHITECTURE §11.2). Order for a navigation: the old page's
/// <see cref="OnNavigatingFromAsync"/> (a <see langword="false"/> result vetoes the navigation: unsaved changes,
/// a sale in progress), then the old page's <see cref="OnNavigatedFrom"/>, then the new page's <see cref="OnNavigatedToAsync"/>
/// (load data here and show a loading state; do not block the constructor).
/// </summary>
public interface INavigationAware
{
    /// <summary>Return <see langword="false"/> to stay on this page (after asking the user, if needed).</summary>
    Task<bool> OnNavigatingFromAsync(CancellationToken ct) => Task.FromResult(true);

    /// <summary>Called after the navigation was accepted and before the page is disposed.</summary>
    void OnNavigatedFrom()
    {
    }

    /// <summary>Called once for the freshly resolved page, after it became the shell content.</summary>
    Task OnNavigatedToAsync(object? parameter, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Optional: a page that wants a dynamic tail in the top-bar breadcrumb (for example the product name in "Products / Coca-Cola").</summary>
public interface IHasBreadcrumb
{
    /// <summary>The text after the destination label, or <see langword="null"/> for none (user data, not localized).</summary>
    string? BreadcrumbDetail { get; }
}
