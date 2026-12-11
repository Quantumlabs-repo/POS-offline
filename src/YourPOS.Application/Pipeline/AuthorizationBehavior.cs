using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Licensing;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Pipeline;

/// <summary>
/// Enforces the single authorization declaration of every command and query (ARCHITECTURE §9.2, SECURITY.md §6.5,
/// §7.1), plus the session gates (a locked session, a temporary password) and step-up re-authentication.
/// <list type="bullet">
/// <item>Denials return <see cref="ErrorCategory.Forbidden"/>, are logged, and are audited as <c>permission.denied</c>
/// through <see cref="IIndependentAuditWriter"/> (the command transaction never starts), throttled to one row per
/// user + permission per minute.</item>
/// <item>A missing permission that is override-eligible returns <see cref="ErrorCodes.OverrideRequired"/>; a held
/// permission on a <see cref="RequiresStepUpAttribute"/> command returns <see cref="ErrorCodes.StepUpRequired"/>; in both
/// cases the request is admitted when it carries (<see cref="IGrantBearer"/>) the id of a matching grant from
/// <see cref="IOverrideGrantStore"/>, which is then consumed — unless the license gate is about to block the command,
/// in which case the grant is left for a later attempt.</item>
/// <item>A locked session admits only <see cref="AllowedWhileLockedAttribute"/> requests (<see cref="ErrorCodes.SessionLocked"/>),
/// a must-change-password session only <see cref="AllowedBeforePasswordChangeAttribute"/> requests
/// (<see cref="ErrorCodes.PasswordChangeRequired"/>). These are session states, not permission denials: logged, not audited.</item>
/// </list>
/// </summary>
internal sealed class AuthorizationBehavior<TRequest, TResult>(
    ICurrentUser currentUser,
    IOverrideGrantStore grants,
    ILicenseState licenseState,
    DispatchContext context,
    PermissionDenialThrottle throttle,
    IIndependentAuditWriter auditWriter,
    ILoggerFactory loggerFactory) : IPipelineBehavior<TRequest, TResult>
    where TRequest : notnull
{
    public const string DeniedEventType = "permission.denied";

    private static readonly string RequestName = typeof(TRequest).Name;
    private static readonly bool IsCommand = typeof(TRequest).GetInterfaces().Any(IsCommandInterface);

    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IOverrideGrantStore _grants = grants;
    private readonly ILicenseState _licenseState = licenseState;
    private readonly DispatchContext _context = context;
    private readonly PermissionDenialThrottle _throttle = throttle;
    private readonly IIndependentAuditWriter _auditWriter = auditWriter;
    private readonly ILogger _logger = loggerFactory.CreateLogger(PipelineLog.Category);

    public async Task<Result<TResult>> HandleAsync(TRequest request, PipelineNext<TResult> next, CancellationToken ct)
    {
        // Throws for a missing/duplicate declaration: a programming error that the architecture test prevents.
        var declaration = AuthorizationDeclaration.For(typeof(TRequest));

        if (_currentUser.IsSystem)
        {
            // R5: the system principal is admitted only for [SystemOperation] commands, and only for the permission it
            // was created for (a system run cannot chain into a different system operation).
            var admitted = declaration is { Kind: AuthorizationKind.Permission, IsSystemOperation: true }
                && _currentUser.Has(declaration.Permission!)
                && IsCommand;
            return admitted
                ? await next().ConfigureAwait(false)
                : await DenyAsync(ErrorCodes.SystemPrincipalNotAllowed, declaration.Permission, ct).ConfigureAwait(false);
        }

        if (declaration.Kind == AuthorizationKind.Anonymous)
        {
            return await next().ConfigureAwait(false);
        }

        if (!_currentUser.IsAuthenticated || _currentUser.UserId is not { } userId)
        {
            return await DenyAsync(ErrorCodes.NotAuthenticated, declaration.Permission, ct).ConfigureAwait(false);
        }

        if (SessionGate(declaration) is { } gate)
        {
            PipelineLog.SessionGateRefused(_logger, RequestName, gate, userId);
            return Result<TResult>.Failure(Error.Create(ErrorCategory.Forbidden, gate));
        }

        return declaration.Kind == AuthorizationKind.AuthenticatedUser
            ? await next().ConfigureAwait(false)
            : await AuthorizePermissionAsync(request, declaration, userId, next, ct).ConfigureAwait(false);
    }

    private string? SessionGate(AuthorizationDeclaration declaration)
    {
        if (_currentUser.IsLocked && !declaration.AllowedWhileLocked)
        {
            return ErrorCodes.SessionLocked;
        }

        return _currentUser.MustChangePassword && !declaration.AllowedBeforePasswordChange
            ? ErrorCodes.PasswordChangeRequired
            : null;
    }

    private async Task<Result<TResult>> AuthorizePermissionAsync(
        TRequest request, AuthorizationDeclaration declaration, Guid userId, PipelineNext<TResult> next, CancellationToken ct)
    {
        var permission = declaration.Permission!;
        var grantId = (request as IGrantBearer)?.GrantId;

        if (_currentUser.Has(permission))
        {
            if (!declaration.RequiresStepUp)
            {
                return await next().ConfigureAwait(false);
            }

            // SECURITY.md §6.5: the holder re-enters their own password (a step-up grant: approver = requester).
            if (TryAdmitWithGrant(grantId, permission, userId, OverrideGrantKind.StepUp))
            {
                return await next().ConfigureAwait(false);
            }

            PipelineLog.StepUpRequired(_logger, RequestName, permission, userId);
            return Result<TResult>.Failure(Error.Create(ErrorCategory.Forbidden, ErrorCodes.StepUpRequired, PermissionArgs(permission)));
        }

        if (!PermissionCatalog.IsOverrideEligible(permission))
        {
            return await DenyAsync(ErrorCodes.Forbidden, permission, ct).ConfigureAwait(false);
        }

        if (TryAdmitWithGrant(grantId, permission, userId, OverrideGrantKind.Override))
        {
            return await next().ConfigureAwait(false);
        }

        // Not a final denial: the UI opens the override dialog; override.granted/denied are audited by RequestOverrideCommand.
        PipelineLog.OverrideRequired(_logger, RequestName, permission, userId);
        return Result<TResult>.Failure(Error.Create(ErrorCategory.Forbidden, ErrorCodes.OverrideRequired, PermissionArgs(permission)));
    }

    /// <summary>
    /// Admits the request with the grant it carries when one matches (id, permission, requester, request name, kind).
    /// The grant is consumed and exposed to the handler scope — except for a command the license gate will block next:
    /// then the grant stays unused (the gate returns LicenseRestricted) so it is not wasted (ROADMAP Phase 1 note).
    /// </summary>
    private bool TryAdmitWithGrant(Guid? grantId, string permission, Guid userId, OverrideGrantKind kind)
    {
        if (grantId is not { } id
            || !_grants.TryPeek(id, permission, userId, RequestName, out var peeked)
            || peeked.Kind != kind)
        {
            return false;
        }

        if (IsCommand && RestrictedModePolicy.Blocks(_licenseState.Current, typeof(TRequest)))
        {
            return true;
        }

        if (!_grants.TryConsume(id, permission, userId, RequestName, out var grant))
        {
            return false;
        }

        _context.ConsumedOverride = grant;
        PipelineLog.OverrideConsumed(_logger, RequestName, grant.GrantId, permission, grant.ApproverUserId);
        return true;
    }

    private static Dictionary<string, object> PermissionArgs(string permission)
        => new(StringComparer.Ordinal) { ["Permission"] = permission };

    private async Task<Result<TResult>> DenyAsync(string code, string? permission, CancellationToken ct)
    {
        var userId = _currentUser.UserId;
        PipelineLog.AuthorizationDenied(_logger, RequestName, code, permission, userId);

        if (_throttle.ShouldAudit(userId, permission ?? RequestName))
        {
            var metadata = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["permission"] = permission,
                ["command"] = RequestName,
                ["reason"] = code,
            };
            if (_currentUser.IsSystem)
            {
                metadata["actor"] = "system";
            }

            try
            {
                await _auditWriter.WriteAsync(new AuditEntry(DeniedEventType, null, null, metadata), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // A failing audit write must not turn a denial into an admission or hide it; it is logged.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                PipelineLog.DenialAuditFailed(_logger, exception, RequestName);
            }
        }

        return Result<TResult>.Failure(Error.Create(ErrorCategory.Forbidden, code));
    }

    private static bool IsCommandInterface(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ICommand<>);
}
