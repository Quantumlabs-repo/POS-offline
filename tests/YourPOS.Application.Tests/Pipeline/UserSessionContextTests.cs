using YourPOS.Application.Security;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class UserSessionContextTests
{
    [Fact]
    public void BeginAndEnd_ExposeTheSession()
    {
        var context = new UserSessionContext();
        var changes = 0;
        context.SessionChanged += (_, _) => changes++;
        var userId = Guid.CreateVersion7();
        var sessionId = Guid.CreateVersion7();

        context.IsAuthenticated.ShouldBeFalse();
        context.BeginSession(userId, sessionId, "cashier1", ["sales.create"]);

        context.IsAuthenticated.ShouldBeTrue();
        context.IsSystem.ShouldBeFalse();
        context.UserId.ShouldBe(userId);
        context.SessionId.ShouldBe(sessionId);
        context.Username.ShouldBe("cashier1");
        context.Has("sales.create").ShouldBeTrue();
        context.Has("sales.view").ShouldBeFalse();

        context.EndSession()!.UserId.ShouldBe(userId);
        context.IsAuthenticated.ShouldBeFalse();
        context.Has("sales.create").ShouldBeFalse();
        changes.ShouldBe(2);
    }

    [Fact]
    public void BeginSession_WhileActive_Throws()
    {
        var context = new UserSessionContext();
        context.BeginSession(Guid.CreateVersion7(), Guid.CreateVersion7(), "a", []);

        Should.Throw<InvalidOperationException>(() => context.BeginSession(Guid.CreateVersion7(), Guid.CreateVersion7(), "b", []));
    }

    [Fact]
    public void Permissions_AreASnapshot()
    {
        var context = new UserSessionContext();
        var permissions = new List<string> { "sales.create" };
        context.BeginSession(Guid.CreateVersion7(), Guid.CreateVersion7(), "a", permissions);

        permissions.Add("backup.restore");

        context.Has("backup.restore").ShouldBeFalse();
    }
}
