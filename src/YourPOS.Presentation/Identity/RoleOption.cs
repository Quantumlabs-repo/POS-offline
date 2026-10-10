using YourPOS.Application.Abstractions.Identity;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>A role as the user form's role picker and the users list show it. System roles have localized names (<c>Role.Owner</c>...).</summary>
public sealed record RoleOption(Guid Id, LocalizedText Label)
{
    public static RoleOption From(RoleSummary role) => new(role.Id, LabelFor(role));

    public static LocalizedText LabelFor(RoleSummary role) => role.IsSystem ? LocalizedText.Of("Role." + role.Name) : new LocalizedText("Role.Custom", new Dictionary<string, object> { ["name"] = role.Name });

    public static LocalizedText LabelFor(Guid roleId, IEnumerable<RoleOption> roles)
        => roles.FirstOrDefault(role => role.Id == roleId)?.Label ?? LocalizedText.Of("Role.Unknown");

    public static bool IsOwner(Guid roleId) => roleId == SystemRoles.OwnerId;
}

/// <summary>A preferred-language choice: <see langword="null"/> code = the store default.</summary>
public sealed record LanguageChoice(string? Code, LocalizedText Label)
{
    public static IReadOnlyList<LanguageChoice> All { get; } =
    [
        new(null, LocalizedText.Of("Users.Language.StoreDefault")),
        new("en", LocalizedText.Of("Language.English")),
        new("ar", LocalizedText.Of("Language.Arabic")),
    ];

    public static LanguageChoice For(string? code) => All.FirstOrDefault(choice => choice.Code == code) ?? All[0];
}
