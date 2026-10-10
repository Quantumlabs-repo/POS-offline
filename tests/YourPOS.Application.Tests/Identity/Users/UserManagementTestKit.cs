using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Tests.Fakes;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Users;

internal static class UserManagementTestKit
{
    /// <summary>Re-authenticates the signed-in user (step-up, approver = requester) for <paramref name="requestName"/>; returns the grant id.</summary>
    public static async Task<Guid> StepUpAsync(this PipelineHarness harness, string username, string permission, string requestName)
    {
        var result = await harness.Dispatcher.SendAsync(
            new RequestOverrideCommand(permission, requestName, username, Secret(Password)), Ct);
        result.IsSuccess.ShouldBeTrue();
        return result.Value.GrantId;
    }

    public static string Events(this PipelineHarness harness) => string.Join(",", harness.UnitOfWork.Events);
}
