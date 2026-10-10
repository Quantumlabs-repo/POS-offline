using YourPOS.Application.Common;
using YourPOS.Presentation.Errors;

namespace YourPOS.Presentation.Tests.Errors;

public sealed class ErrorTextTests
{
    [Fact]
    public void ToText_UsesMessageKeyAndArgs()
    {
        var args = new Dictionary<string, object> { ["product"] = "Milk" };
        var error = Error.Create(ErrorCategory.Conflict, "Sale.PriceChanged", args);

        var text = ErrorText.ToText(error);

        text.Key.ShouldBe("Error.Sale.PriceChanged");
        text.Args.ShouldBeSameAs(args);
    }

    [Fact]
    public void ToText_BlankMessageKey_DefaultsToErrorCode()
        => ErrorText.ToText(new Error(ErrorCategory.Validation, "Some.Code", " ")).Key.ShouldBe("Error.Some.Code");

    [Fact]
    public void ToText_CustomMessageKey_IsKept()
        => ErrorText.ToText(new Error(ErrorCategory.Validation, "Some.Code", "Custom.Key")).Key.ShouldBe("Custom.Key");

    [Fact]
    public void CategoryText_IsEnumKey()
        => ErrorText.CategoryText(ErrorCategory.DatabaseUnavailable).Key.ShouldBe("Enum.ErrorCategory.DatabaseUnavailable");

    [Fact]
    public void FieldTexts_MapsEveryCodeToItsKey()
    {
        var error = Error.Validation(new Dictionary<string, string[]>
        {
            ["Name"] = ["Validation.Required", "Validation.TooLong"],
            ["Price"] = ["Validation.Negative"],
        });

        var texts = ErrorText.FieldTexts(error);

        texts["Name"].Select(t => t.Key).ShouldBe(["Error.Validation.Required", "Error.Validation.TooLong"]);
        texts["Price"].Single().Key.ShouldBe("Error.Validation.Negative");
    }

    [Fact]
    public void FieldTexts_NoFieldErrors_IsEmpty()
        => ErrorText.FieldTexts(Error.Create(ErrorCategory.Conflict, "X")).ShouldBeEmpty();

    [Fact]
    public void CorrelationId_ReadsGuidFromArgs()
    {
        var id = Guid.CreateVersion7();
        var error = Error.Create(ErrorCategory.Unexpected, ErrorCodes.Unexpected, new Dictionary<string, object> { ["CorrelationId"] = id });

        ErrorText.CorrelationId(error).ShouldBe(id.ToString("D"));
    }

    [Fact]
    public void CorrelationId_ReadsString_AndIsNullWhenAbsent()
    {
        ErrorText.CorrelationId(Error.Create(ErrorCategory.Unexpected, "X", new Dictionary<string, object> { ["CorrelationId"] = "ABC123" }))
            .ShouldBe("ABC123");
        ErrorText.CorrelationId(Error.Create(ErrorCategory.Unexpected, "X")).ShouldBeNull();
        ErrorText.CorrelationId(Error.Create(ErrorCategory.Unexpected, "X", new Dictionary<string, object> { ["Other"] = 1 })).ShouldBeNull();
    }
}
