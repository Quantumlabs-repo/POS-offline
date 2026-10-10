using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

public static class IdentityPresentationExtensions
{
    /// <summary>
    /// Registers Phase 4: the first-run and login startup gates, the session coordinator, the step-up/override prompt, the
    /// real language-preference store, and the Users and Roles destinations (Administration group). Call after
    /// <c>AddPresentation</c>.
    /// </summary>
    public static IServiceCollection AddIdentityPresentation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IStartupGate, FirstRunGate>();
        services.AddSingleton<IStartupGate, LoginGate>();
        services.TryAddSingleton<ISessionCoordinator, SessionCoordinator>();
        services.TryAddSingleton<IAuthorizationPrompt, AuthorizationPrompt>();
        services.TryAddSingleton<IUserActivityMonitor, NoUserActivityMonitor>();
        services.TryAddSingleton<IdleLockService>();
        services.TryAddSingleton<IIdleLockService>(sp => sp.GetRequiredService<IdleLockService>());
        services.Replace(ServiceDescriptor.Singleton<ILanguagePreferenceStore, UserLanguagePreferenceStore>());

        services.AddNavigationDestination<UsersViewModel>(
            WellKnownDestinations.Users, "Users.Title", "People", PermissionCodes.UsersManage, NavigationGroup.Administration, 10);
        services.AddNavigationDestination<RolesViewModel>(
            WellKnownDestinations.Roles, "Roles.Title", "Shield", PermissionCodes.RolesManage, NavigationGroup.Administration, 20);
        return services;
    }
}
