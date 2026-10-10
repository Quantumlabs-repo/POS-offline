using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Rules shared by the credential-checking handlers (Login, UnlockSession, RequestOverride, RecoverOwnerPassword,
/// ChangeOwnPassword): error factories, audit entries, failure-counter computation (SECURITY.md §5.4, D-A7) and the
/// success-path bookkeeping (rehash-on-login, counter reset; D-A1).
/// </summary>
internal static class AuthenticationSupport
{
    /// <summary>The longest secret accepted as input (UTF-16 units) — bounds hashing work; far above the 128-rune policy.</summary>
    public const int MaximumSecretInputLength = 1024;

    public static Error BusinessRule(string code) => Error.Create(ErrorCategory.BusinessRule, code);

    public static Error Locked(string code, DateTimeOffset lockedUntil)
        => Error.Create(ErrorCategory.BusinessRule, code, new Dictionary<string, object>(StringComparer.Ordinal) { ["LockedUntil"] = lockedUntil });

    public static Error UserNotFound() => Error.Create(ErrorCategory.NotFound, IdentityErrorCodes.UserNotFound);

    public static Error FieldError(string field, IEnumerable<string> codes)
        => Error.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [.. codes] });

    public static Dictionary<string, object?> Metadata(params (string Key, object? Value)[] pairs)
    {
        var metadata = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in pairs)
        {
            metadata[key] = value;
        }

        return metadata;
    }

    /// <summary>An audit entry about the user <paramref name="userId"/> (entity <c>User</c>), or without entity when null.</summary>
    public static AuditEntry UserAudit(string eventType, Guid? userId, Dictionary<string, object?> metadata)
        => userId is { } id
            ? new AuditEntry(eventType, IdentityAuditEvents.UserEntity, id.ToString(), metadata)
            : new AuditEntry(eventType, null, null, metadata);

    /// <summary>
    /// The absolute counter state after one more failed verification of <paramref name="user"/>'s password, with the
    /// failure audit row and — when this failure starts a lockout — a <c>user.locked_out</c> row (R4).
    /// <paramref name="metadata"/> receives <c>failedCount</c> (and <c>lockedUntil</c>).
    /// </summary>
    public static SecurityCounterWrite UserFailure(User user, DateTimeOffset now, string eventType, Dictionary<string, object?> metadata, Guid? approverUserId = null)
    {
        var failedCount = user.FailedLoginCount + 1;
        var lockedUntil = LockoutPolicy.LockedUntilAfter(failedCount, now);
        metadata["failedCount"] = failedCount;
        if (lockedUntil is not null)
        {
            metadata["lockedUntil"] = lockedUntil;
        }

        var failure = UserAudit(eventType, user.Id, metadata) with { ApproverUserId = approverUserId };
        IReadOnlyList<AuditEntry> additional = lockedUntil is { } until
            ? [UserAudit(IdentityAuditEvents.UserLockedOut, user.Id, Metadata(("failedCount", failedCount), ("lockedUntil", until)))]
            : [];

        return new SecurityCounterWrite(SecurityCounterKinds.FailedLogin, user.Id, failure)
        {
            Values = new SecurityCounterValues(failedCount, lockedUntil, now),
            AdditionalAudit = additional,
        };
    }

    /// <summary>A failure that leaves the counters unchanged (unknown user, active lockout, disabled, unsupported hash).</summary>
    public static SecurityCounterWrite AuditOnly(string counterKind, Guid? subjectId, AuditEntry failureAudit)
        => new(counterKind, subjectId, failureAudit);

    /// <summary>
    /// Success-path bookkeeping after a verified password (staged, persisted by the handler's SaveChanges): rehash with
    /// the current parameters when the hasher asks for it, and clear the failed-attempt counter and lockout.
    /// Returns true when the hash was replaced.
    /// </summary>
    public static async Task<bool> ApplyVerifiedAsync(
        User user, string normalizedPassword, PasswordVerificationResult verification, IPasswordHasher hasher, DateTimeOffset now, CancellationToken ct)
    {
        var rehashed = false;
        if (verification == PasswordVerificationResult.SucceededRehashNeeded)
        {
            var hash = await hasher.HashAsync(normalizedPassword, ct).ConfigureAwait(false);
            user.ChangePasswordHash(hash, user.MustChangePassword, now);
            rehashed = true;
        }

        if (user.FailedLoginCount != 0 || user.LockedUntil is not null)
        {
            user.ClearFailedLogins(now);
        }

        return rehashed;
    }

    public static bool IsVerified(PasswordVerificationResult result)
        => result is PasswordVerificationResult.Succeeded or PasswordVerificationResult.SucceededRehashNeeded;
}

/// <summary>Identity log events: ids and codes only — never usernames typed by a person, passwords or hashes.</summary>
internal static partial class AuthenticationLog
{
    public const string Category = "YourPOS.Application.Identity";

    [LoggerMessage(EventId = 4001, Level = LogLevel.Error, Message = "The stored hash of {Subject} {SubjectId} uses an unsupported format; sign-in refused (fail closed)")]
    public static partial void UnsupportedHashFormat(ILogger logger, string subject, Guid? subjectId);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Information, Message = "User {UserId} signed in (session {SessionId})")]
    public static partial void SignedIn(ILogger logger, Guid userId, Guid sessionId);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Information, Message = "Credential check failed in {Flow}: {Reason} (user {UserId})")]
    public static partial void CredentialFailed(ILogger logger, string flow, string reason, Guid? userId);

    [LoggerMessage(EventId = 4004, Level = LogLevel.Warning, Message = "Lockout started for {Subject} {SubjectId} until {LockedUntil}")]
    public static partial void LockoutStarted(ILogger logger, string subject, Guid? subjectId, DateTimeOffset lockedUntil);
}
