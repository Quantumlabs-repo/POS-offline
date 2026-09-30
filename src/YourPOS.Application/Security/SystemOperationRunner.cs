using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Security;

/// <summary>
/// Dispatches a command as the system principal (R5). <b>Only the composition root may use this</b>, for the two
/// headless entry points: <c>YourPOS.exe --backup scheduled</c> and the automatic backup after
/// <c>CloseCashSessionCommand</c>. It must never be reachable from UI input or a ViewModel.
/// AuthorizationBehavior admits the system principal only for commands declared <see cref="SystemOperationAttribute"/>
/// (V1: <c>CreateBackupCommand</c>), treating it as holding that command's permission; every other command or
/// query returns <c>Forbidden</c> (<see cref="ErrorCodes.SystemPrincipalNotAllowed"/>). License policy still applies.
/// </summary>
public sealed class SystemOperationRunner
{
    private readonly IDispatcher _dispatcher;

    internal SystemOperationRunner(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public async Task<Result<TResult>> RunAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var declaration = AuthorizationDeclaration.For(command.GetType());
        var principal = new SystemPrincipal(declaration.IsSystemOperation ? declaration.Permission : null);

        using (SystemPrincipalScope.Enter(principal))
        {
            return await _dispatcher.SendAsync(command, ct).ConfigureAwait(false);
        }
    }
}
