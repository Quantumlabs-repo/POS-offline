namespace YourPOS.Domain.Identity;

/// <summary>
/// The three seeded system roles with their fixed ids (DATABASE §2.2, §10). Migrations seed exactly these ids, and
/// <c>trg_users_owner_invariant</c> references <see cref="OwnerId"/>; display names come from the ids, not <c>roles.name</c>.
/// </summary>
public static class SystemRoles
{
    public static readonly Guid OwnerId = new("01920000-0000-7000-8000-000000000001");
    public static readonly Guid ManagerId = new("01920000-0000-7000-8000-000000000002");
    public static readonly Guid CashierId = new("01920000-0000-7000-8000-000000000003");

    public const string OwnerName = "Owner";
    public const string ManagerName = "Manager";
    public const string CashierName = "Cashier";

    public static IReadOnlyList<Guid> All { get; } = [OwnerId, ManagerId, CashierId];

    public static bool IsSystemRole(Guid roleId) => roleId == OwnerId || roleId == ManagerId || roleId == CashierId;
}
