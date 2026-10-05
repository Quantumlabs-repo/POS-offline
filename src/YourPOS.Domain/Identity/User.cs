using YourPOS.Domain.Common;

namespace YourPOS.Domain.Identity;

/// <summary>
/// A local user account (DATABASE §3.8 <c>users</c>, ARCHITECTURE §3.8). One role per user; users are deactivated,
/// never deleted. Hashing, lockout policy and the at-least-one-active-Owner invariant are Application rules
/// (backstopped by <c>trg_users_owner_invariant</c>); this entity only holds the state.
/// </summary>
public sealed class User
{
    public const int DisplayNameMaxLength = 100;

    private User()
    {
    }

    public Guid Id { get; private set; }

    public Username Username { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Encoded hash string (SECURITY §5). Never logged or audited.</summary>
    public string PasswordHash { get; private set; } = string.Empty;

    public Guid RoleId { get; private set; }

    /// <summary><see cref="UiLanguages.English"/>, <see cref="UiLanguages.Arabic"/>, or null for the store default.</summary>
    public string? PreferredLanguage { get; private set; }

    public bool MustChangePassword { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    public DateTimeOffset? LastFailedLoginAt { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static User Create(Username username, string displayName, string passwordHash, Guid roleId, string? preferredLanguage, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(username.Value, nameof(username));
        Ensure.Utc(now);
        return new User
        {
            Id = Guid.CreateVersion7(),
            Username = username,
            DisplayName = Ensure.Text(displayName, 1, DisplayNameMaxLength),
            PasswordHash = RequireHash(passwordHash),
            RoleId = Ensure.NotEmpty(roleId),
            PreferredLanguage = RequireLanguage(preferredLanguage),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void ChangeDisplayName(string displayName, DateTimeOffset now)
    {
        DisplayName = Ensure.Text(displayName, 1, DisplayNameMaxLength);
        Touch(now);
    }

    /// <summary>Stores a new hash; <paramref name="mustChangePassword"/> is true after an administrative reset.</summary>
    public void ChangePasswordHash(string passwordHash, bool mustChangePassword, DateTimeOffset now)
    {
        PasswordHash = RequireHash(passwordHash);
        MustChangePassword = mustChangePassword;
        Touch(now);
    }

    public void ChangeRole(Guid roleId, DateTimeOffset now)
    {
        RoleId = Ensure.NotEmpty(roleId);
        Touch(now);
    }

    public void ChangePreferredLanguage(string? preferredLanguage, DateTimeOffset now)
    {
        PreferredLanguage = RequireLanguage(preferredLanguage);
        Touch(now);
    }

    /// <summary>Counts a failed sign-in; <paramref name="lockedUntil"/> is set when the lockout policy decides so.</summary>
    public void RecordFailedLogin(DateTimeOffset? lockedUntil, DateTimeOffset now)
    {
        Touch(now);
        FailedLoginCount = checked(FailedLoginCount + 1);
        LastFailedLoginAt = now;
        if (lockedUntil is { } until)
        {
            LockedUntil = Ensure.Utc(until);
        }
    }

    /// <summary>Clears the failed-attempt counter and any lockout (successful sign-in or administrative unlock).</summary>
    public void ClearFailedLogins(DateTimeOffset now)
    {
        FailedLoginCount = 0;
        LockedUntil = null;
        Touch(now);
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = Ensure.Utc(now);

    private static string RequireHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return passwordHash;
    }

    private static string? RequireLanguage(string? language)
        => language is null || UiLanguages.IsSupported(language)
            ? language
            : throw new ArgumentException("Unsupported UI language.", nameof(language));
}
