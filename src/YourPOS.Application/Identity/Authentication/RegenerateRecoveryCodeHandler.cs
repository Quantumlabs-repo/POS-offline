using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// An Owner replaces the Owner recovery code (SECURITY.md §5.5; step-up enforced by AuthorizationBehavior;
/// [Transactional]): a new code is generated, only its hash is staged (counter and lockout reset), and
/// <c>recovery_code.regenerated</c> is staged. The code is returned once for display and never stored or audited.
/// </summary>
internal sealed class RegenerateRecoveryCodeHandler(
    IOwnerRecoveryStore recovery,
    IPasswordHasher hasher,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<RegenerateRecoveryCodeCommand, RecoveryCodeIssued>
{
    public async Task<Result<RecoveryCodeIssued>> HandleAsync(RegenerateRecoveryCodeCommand command, CancellationToken ct)
    {
        var code = OwnerRecoveryCode.Generate();
        var codeHash = await hasher.HashAsync(OwnerRecoveryCode.Normalize(code)!, ct).ConfigureAwait(false);
        await recovery.SetCodeAsync(codeHash, clock.UtcNow, ct).ConfigureAwait(false);
        audit.Stage(UserAudit(IdentityAuditEvents.RecoveryCodeRegenerated, currentUser.UserId, Metadata()));
        return Result.Success(new RecoveryCodeIssued(new SecretText(code)));
    }
}
