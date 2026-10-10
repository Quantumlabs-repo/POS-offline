using Microsoft.Extensions.Logging;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Startup gate <see cref="StartupGateOrder.FirstRun"/>: asks <see cref="GetSignInContextQuery"/> and runs the first-run
/// wizard only while the database has no users (SECURITY.md §5.6). When the query fails the gate does nothing, so the
/// login gate (which fails closed on its own) follows.
/// </summary>
public sealed partial class FirstRunGate(
    IDispatcher dispatcher,
    IErrorPresenter errors,
    ILocalizationService localization,
    LanguageSwitcher languages,
    ILogger<FirstRunGate> logger) : IStartupGate
{
    public int Order => StartupGateOrder.FirstRun;

    public async Task RunAsync(IStartupGateHost host, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        var context = await dispatcher.QueryAsync(new GetSignInContextQuery(), ct);
        if (context.IsFailure)
        {
            LogContextFailed(context.Error.Code);
            return;
        }

        if (!context.Value.IsFirstRunSetupRequired)
        {
            return;
        }

        var wizard = new FirstRunWizardViewModel(dispatcher, errors, localization, languages, TimeZoneOption.LoadSystem(), TimeZoneOption.LocalIanaId());
        await host.ShowAsync(wizard, ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sign-in context could not be read ({Code}); skipping the first-run check.")]
    private partial void LogContextFailed(string code);
}
