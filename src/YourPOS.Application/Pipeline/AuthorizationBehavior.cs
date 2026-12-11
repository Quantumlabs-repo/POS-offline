using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Pipeline;

/// <summary>
/// Enforces the single authorization declaration of every command and query (ARCHITECTURE §9.2, SECURITY.md §6.5,
/// §7.1). Denials return <see cref="ErrorCategory.Forbidden"/>, are logged, and are audited as <c>permission.denied</c>
/// through <see cref="IIndependentAuditWriter"/> (the command transaction never starts), throttled to one row per
/// user + permission per minute. A missing permission that is override-eligible returns
/// <see cref="ErrorCodes.OverrideRequired"/> unless a matching grant is waiting in <see cref="IOverrideGrantStore"/>.
/// </summary>
internal sealed class AuthorizationBehavior<TRequest, TResult>(
    ICurrentUser currentUser,
    IOverrideGrantStore grants,
    DispatchContext context,
    PermissionDenialThrottle throttle,
    IIndependentAuditWriter auditWriter,
    ILoggerFactory loggerFactory) : IPipelineBehavior<TRequest, TResult>
    where TRequest : notnull
{
    public const string DeniedEventType = "permission.denied";

    private static readonly string RequestName = typeof(TRequest).Name;

    /// <summary>[RequiresStepUp] (SECURITY.md §6.5; Phase 5 marker, reconcile with Phase 4 at merge).</summary>
    private static readonly bool RequiresStepUp = typeof(TRequest).IsDefined(typeof(RequiresStepUpAttribute), inherit: false);

    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IOverrideGrantStore _grants = grants;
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
                && typeof(TRequest).GetInterfaces().Any(IsCommandInterface);
            return admitted
                ? await next().ConfigureAwait(false)
                : await DenyAsync(ErrorCodes.SystemPrincipalNotAllowed, declaration.Permission, ct).ConfigureAwait(false);
        }

        switch (declaration.Kind)
        {
            case AuthorizationKind.Anonymous:
                return await next().ConfigureAwait(false);

            case AuthorizationKind.AuthenticatedUser:
                return _currentUser.IsAuthenticated
                    ? await next().ConfigureAwait(false)
                    : await DenyAsync(ErrorCodes.NotAuthenticated, null, ct).ConfigureAwait(false);

            default:
                return await AuthorizePermissionAsync(declaration.Permission!, next, ct).ConfigureAwait(false);
        }
    }

    private async Task<Result<TResult>> AuthorizePermissionAsync(string permission, PipelineNext<TResult> next, CancellationToken ct)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId is not { } userId)
        {
            return await DenyAsync(ErrorCodes.NotAuthenticated, permission, ct).ConfigureAwait(false);
        }

        if (_currentUser.Has(permission))
        {
            if (!RequiresStepUp)
            {
                return await next().ConfigureAwait(false);
            }

            // Step-up: the holder must have just re-entered their own password (a grant whose approver is the requester).
            // A manager-override grant (approver ≠ requester) never satisfies a step-up and is not consumed here.
            if (_grants.TryConsumeStepUp(permission, userId, out var stepUp))
            {
                _context.ConsumedOverride = stepUp;
                PipelineLog.OverrideConsumed(_logger, RequestName, stepUp.GrantId, permission, stepUp.ApproverUserId);
                return await next().ConfigureAwait(false);
            }

            PipelineLog.OverrideRequired(_logger, RequestName, permission, userId);
            return Result<TResult>.Failure(Error.Create(
                ErrorCategory.Forbidden,
                ErrorCodes.StepUpRequired,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["Permission"] = permission }));
        }

        if (!PermissionCatalog.IsOverrideEligible(permission))
        {
            return await DenyAsync(ErrorCodes.Forbidden, permission, ct).ConfigureAwait(false);
        }

        if (_grants.TryConsume(permission, userId, out var grant))
        {
            _context.ConsumedOverride = grant;
            PipelineLog.OverrideConsumed(_logger, RequestName, grant.GrantId, permission, grant.ApproverUserId);
            return await next().ConfigureAwait(false);
        }

        // Not a final denial: the UI opens the override dialog; override.granted/denied are audited by Phase 4.
        PipelineLog.OverrideRequired(_logger, RequestName, permission, userId);
        return Result<TResult>.Failure(Error.Create(
            ErrorCategory.Forbidden,
            ErrorCodes.OverrideRequired,
            new Dictionary<string, object>(StringComparer.Ordinal) { ["Permission"] = permission }));
    }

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
