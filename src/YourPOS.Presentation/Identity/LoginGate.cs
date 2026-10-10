using YourPOS.Application.Messaging;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Startup gate <see cref="StartupGateOrder.Login"/>: shows the sign-in screen until a session exists, then the forced
/// password change when the account uses a temporary password (signing out instead returns to the sign-in screen).
/// </summary>
public sealed class LoginGate(
    IDispatcher dispatcher,
    IErrorPresenter errors,
    ILocalizationService localization,
    LanguageSwitcher languages,
    IDisplaySettings display,
    IIdleLockService? idleLock = null) : IStartupGate
{
    public int Order => StartupGateOrder.Login;

    public async Task RunAsync(IStartupGateHost host, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        while (!ct.IsCancellationRequested)
        {
            var login = new LoginViewModel(dispatcher, errors, localization, languages, display);
            var result = await host.ShowAsync(login, ct);
            if (result is null)
            {
                return;
            }

            idleLock?.Arm(result.IdleLockMinutes);
            if (!result.MustChangePassword)
            {
                return;
            }

            var changed = await host.ShowAsync(new ForcedPasswordChangeViewModel(dispatcher, errors, result.DisplayName), ct);
            if (changed)
            {
                return;
            }
        }
    }
}
