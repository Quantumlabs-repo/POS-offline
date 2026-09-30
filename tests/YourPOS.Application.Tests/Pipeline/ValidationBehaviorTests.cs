using YourPOS.Application.Common;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class ValidationBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InvalidRequest_ShortCircuits_WithFieldCodesFromAllValidators()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new ValidatedCommand("", 0), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.Code.ShouldBe(ErrorCodes.ValidationFailed);
        result.Error.MessageKey.ShouldBe("Error." + ErrorCodes.ValidationFailed);
        result.Error.FieldErrors!["Name"].ShouldBe(["Validation.Required"]);
        result.Error.FieldErrors["Quantity"].ShouldBe(["Validation.MustBePositive"]);
        harness.Steps.Steps.ShouldNotContain("Handler");
        harness.License.Reads.ShouldBe(0);
    }

    [Fact]
    public async Task ValidRequest_ReachesHandler()
    {
        await using var harness = PipelineHarness.Create();

        (await harness.Dispatcher.SendAsync(new ValidatedCommand("ok", 1), Ct)).IsSuccess.ShouldBeTrue();
        harness.Steps.Steps.ShouldContain("Handler");
    }

    [Fact]
    public void ValidationErrors_DeduplicatesCodesPerField()
    {
        var errors = new ValidationErrors();
        errors.Add("Field", "Code.A");
        errors.Add("Field", "Code.A");
        errors.Add("Field", "Code.B");

        errors.IsEmpty.ShouldBeFalse();
        errors.ToDictionary()["Field"].ShouldBe(["Code.A", "Code.B"]);
    }
}
