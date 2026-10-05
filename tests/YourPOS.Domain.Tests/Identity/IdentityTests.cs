using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Partners;

namespace YourPOS.Domain.Tests.Identity;

public sealed class IdentityTests
{
    [Fact]
    public void SystemRoles_FixedIds()
    {
        SystemRoles.OwnerId.ShouldBe(new Guid("01920000-0000-7000-8000-000000000001"));
        SystemRoles.All.Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public void UserCreate_SetsDefaults()
    {
        var user = User.Create(Username.Parse("cashier1"), " Lina ", "$argon2id$hash", SystemRoles.CashierId, UiLanguages.Arabic, TestData.Now);

        user.DisplayName.ShouldBe("Lina");
        user.PreferredLanguage.ShouldBe("ar");
        user.IsActive.ShouldBeTrue();
        user.FailedLoginCount.ShouldBe(0);
        user.MustChangePassword.ShouldBeFalse();
    }

    [Fact]
    public void UserCreate_UnsupportedLanguage_Throws()
        => Should.Throw<ArgumentException>(() => User.Create(Username.Parse("abc"), "A", "h", SystemRoles.CashierId, "fr", TestData.Now));

    [Fact]
    public void User_FailedLogins_CountAndClear()
    {
        var user = User.Create(Username.Parse("abc"), "A", "h", SystemRoles.CashierId, null, TestData.Now);
        user.RecordFailedLogin(null, TestData.Now.AddMinutes(1));
        user.RecordFailedLogin(TestData.Now.AddMinutes(10), TestData.Now.AddMinutes(2));

        user.FailedLoginCount.ShouldBe(2);
        user.LastFailedLoginAt.ShouldBe(TestData.Now.AddMinutes(2));
        user.LockedUntil.ShouldBe(TestData.Now.AddMinutes(10));

        user.ClearFailedLogins(TestData.Now.AddMinutes(11));
        user.FailedLoginCount.ShouldBe(0);
        user.LockedUntil.ShouldBeNull();
    }

    [Fact]
    public void Role_OwnerPermissions_CannotBeReplaced()
    {
        var owner = Role.CreateSystem(SystemRoles.OwnerId, SystemRoles.OwnerName, ["sales.create"], TestData.Now);
        owner.ReplacePermissions(["sales.create", "reports.view"], TestData.Now).Error!.Code.ShouldBe(IdentityErrors.OwnerRolePermissionsImmutable);
        owner.Permissions.Count.ShouldBe(1);
    }

    [Fact]
    public void Role_ReplacePermissions_SetsExactSet()
    {
        var cashier = Role.CreateSystem(SystemRoles.CashierId, SystemRoles.CashierName, ["sales.create", "returns.create"], TestData.Now);

        cashier.ReplacePermissions(["sales.create", "reports.view", "reports.view"], TestData.Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        cashier.Permissions.Select(p => p.PermissionCode).Order(StringComparer.Ordinal).ShouldBe(["reports.view", "sales.create"]);
        cashier.Permissions.ShouldAllBe(p => p.RoleId == SystemRoles.CashierId);
        cashier.HasPermission("returns.create").ShouldBeFalse();
    }

    [Theory]
    [InlineData("sales")]
    [InlineData("Sales.create")]
    [InlineData("sales..create")]
    [InlineData("sales.create.")]
    [InlineData("sales_x.create")]
    public void Permission_InvalidCode_Rejected(string code) => Permission.IsValidCode(code).ShouldBeFalse();

    [Fact]
    public void Role_NonSystemId_Throws()
        => Should.Throw<ArgumentException>(() => Role.CreateSystem(Guid.CreateVersion7(), "Custom", [], TestData.Now));

    [Fact]
    public void Customer_CreateNormalizesSearchAndBlankContacts()
    {
        var customer = Customer.Create(" إبراهيم ", "  ", " a@b.c ", null, TestData.Now);
        customer.SearchName.ShouldBe("ابراهيم");
        customer.Phone.ShouldBeNull();
        customer.Email.ShouldBe("a@b.c");
        Should.Throw<ArgumentException>(() => Customer.Create("x", new string('1', 33), null, null, TestData.Now));
    }
}
