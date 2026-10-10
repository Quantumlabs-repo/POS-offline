using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace YourPOS.Presentation.Navigation;

public static class NavigationServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TViewModel"/> as a transient page ViewModel and its <see cref="NavigationDestination"/>.
    /// Phases 4 to 7 call this from their own registration extension; a Debug-only destination is registered inside <c>#if DEBUG</c>.
    /// </summary>
    public static IServiceCollection AddNavigationDestination<TViewModel>(
        this IServiceCollection services,
        string id,
        string labelKey,
        string iconKind,
        string? requiredPermission,
        NavigationGroup group,
        int order,
        ShellMode mode = ShellMode.BackOffice,
        bool isDebugOnly = false)
        where TViewModel : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(labelKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconKind);

        services.TryAddTransient<TViewModel>();
        services.AddSingleton(new NavigationDestination(id, labelKey, iconKind, requiredPermission, group, order, typeof(TViewModel), mode, isDebugOnly));
        return services;
    }
}
