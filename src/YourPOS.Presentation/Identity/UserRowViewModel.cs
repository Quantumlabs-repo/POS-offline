using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Identity.Policies;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Identity;

/// <summary>One row of the users list. Flags are UI conveniences (what to enable); the Application layer enforces the same rules.</summary>
public sealed class UserRowViewModel
{
    public UserRowViewModel(UserSummary user, IReadOnlyList<RoleOption> roles, ICurrentUser currentUser, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(user);
        User = user;
        Role = RoleOption.LabelFor(user.RoleId, roles);
        IsSelf = user.Id == currentUser.UserId;
        IsLocked = user.LockedUntil is { } until && until > now;
        CanManage = !IsSelf && IdentityRules.CanManageAccountWithRole(currentUser.RoleId, user.RoleId);
        Language = LanguageChoice.For(user.PreferredLanguage).Label;
        (Status, StatusTone) = (user.IsActive, IsLocked, user.MustChangePassword) switch
        {
            (false, _, _) => (LocalizedText.Of("Users.Status.Disabled"), BadgeTone.Neutral),
            (true, true, _) => (LocalizedText.Of("Users.Status.Locked"), BadgeTone.Danger),
            (true, false, true) => (LocalizedText.Of("Users.Status.MustChangePassword"), BadgeTone.Warning),
            _ => (LocalizedText.Of("Users.Status.Active"), BadgeTone.Success),
        };
    }

    public UserSummary User { get; }

    public Guid Id => User.Id;

    public string Username => User.Username;

    public string DisplayName => User.DisplayName;

    public LocalizedText Role { get; }

    public LocalizedText Language { get; }

    public LocalizedText Status { get; }

    public BadgeTone StatusTone { get; }

    public bool IsActive => User.IsActive;

    public bool IsSelf { get; }

    public bool IsLocked { get; }

    /// <summary>Another account the signed-in user may administer (not oneself; Manager hierarchy rule).</summary>
    public bool CanManage { get; }

    public bool CanDisable => CanManage && IsActive;

    public bool CanEnable => CanManage && !IsActive;

    public bool CanUnlock => CanManage && IsActive && (IsLocked || User.FailedLoginCount > 0);

    public bool CanReset => CanManage;
}
