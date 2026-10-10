using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Identity;

/// <summary>Session actions reachable from the shell: lock, sign out, change password.</summary>
public interface ISessionCoordinator
{
    /// <summary>Locks the session (cancelling open dialogs) and shows the lock screen until the user unlocks (or switches user).</summary>
    Task LockAsync(SessionLockReason reason = SessionLockReason.Manual, CancellationToken ct = default);

    /// <summary>Ends the session (refused when the current page vetoes leaving) and returns to the sign-in screen.</summary>
    Task SignOutAsync(CancellationToken ct = default);

    /// <summary>Opens the voluntary change-password dialog.</summary>
    Task ChangePasswordAsync(CancellationToken ct = default);
}

/// <summary>
/// <see cref="ISessionCoordinator"/>: orchestrates the Application session commands with the window (the lock and
/// sign-in screens replace the shell as the window content; the shell and its current page stay alive while locked).
/// The <see cref="MainWindowViewModel"/> is resolved on use because it depends on the shell, which depends on this service.
/// </summary>
public sealed partial class SessionCoordinator(
    IServiceProvider services,
    IDispatcher dispatcher,
    UserSessionContext session,
    INavigationService navigation,
    IDialogService dialogs,
    IErrorPresenter errors,
    IStatusMessageService status,
    IOverrideGrantStore grants,
    ILogger<SessionCoordinator> logger) : ISessionCoordinator
{
    private bool _locking;
    private bool _signingOut;

    public async Task LockAsync(SessionLockReason reason = SessionLockReason.Manual, CancellationToken ct = default)
    {
        // A pending sign-out (for example its "discard changes" prompt) must never keep the terminal from locking.
        if (_locking || !session.IsAuthenticated || session.IsLocked)
        {
            return;
        }

        _locking = true;
        try
        {
            dialogs.CancelAll();
            await LockOrFailClosedAsync(reason, ct);

            var main = services.GetRequiredService<MainWindowViewModel>();
            var outcome = await main.ShowGateAsync(
                new UnlockViewModel(dispatcher, errors, session, session.Session?.DisplayName ?? string.Empty), ct);
            if (outcome == UnlockOutcome.Unlocked)
            {
                main.ResumeShell();
                return;
            }

            if (outcome == UnlockOutcome.SwitchUser)
            {
                await EndAndReauthenticateAsync(main, force: true, ct);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception, "lock");
        }
        finally
        {
            _locking = false;
        }
    }

    public async Task SignOutAsync(CancellationToken ct = default)
    {
        if (_signingOut || _locking || !session.IsAuthenticated)
        {
            return;
        }

        _signingOut = true;
        try
        {
            await EndAndReauthenticateAsync(services.GetRequiredService<MainWindowViewModel>(), force: false, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception, "sign-out");
        }
        finally
        {
            _signingOut = false;
        }
    }

    public async Task ChangePasswordAsync(CancellationToken ct = default)
    {
        if (!session.IsAuthenticated)
        {
            return;
        }

        if (await dialogs.ShowAsync(new ChangePasswordDialogViewModel(dispatcher, errors), ct))
        {
            status.Post(new StatusMessage(LocalizedText.Of("ChangePassword.Done"), StatusSeverity.Success));
        }
    }

    private async Task EndAndReauthenticateAsync(MainWindowViewModel main, bool force, CancellationToken ct)
    {
        if (!await navigation.ResetAsync(force, ct))
        {
            return;
        }

        dialogs.CancelAll();
        var result = await dispatcher.SendAsync(new LogoutCommand(), ct);
        if (result.IsFailure)
        {
            // The audit/commit failed (database down) but the person asked to leave: end the in-memory session anyway so the
            // old identity never stays live behind the sign-in screen (fail closed).
            errors.Present(result.Error);
            session.EndSession();
            grants.Clear();
        }

        await main.ReauthenticateAsync(ct);
    }

    /// <summary>
    /// Locks through <see cref="LockSessionCommand"/>; if that fails (database restarting, timeout) the in-memory session is
    /// locked anyway: failing to write the audit row must never leave an idle terminal open (fail closed).
    /// </summary>
    private async Task LockOrFailClosedAsync(SessionLockReason reason, CancellationToken ct)
    {
        try
        {
            var locked = await dispatcher.SendAsync(new LockSessionCommand(reason), ct);
            if (locked.IsSuccess)
            {
                return;
            }

            errors.Present(locked.Error);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception, "lock command");
        }

        session.Lock();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The session {Action} failed.")]
    private partial void LogFailed(Exception exception, string action);
}
