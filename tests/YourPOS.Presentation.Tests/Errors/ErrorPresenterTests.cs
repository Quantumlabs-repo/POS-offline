using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Startup;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Errors;

public sealed class ErrorPresenterTests
{
    private readonly ShellHarness _h = new();
    private readonly ErrorPresenter _presenter;

    public ErrorPresenterTests() => _presenter = new ErrorPresenter(_h.Dialogs, _h.Status, _h.Database, TestLog.For<ErrorPresenter>());

    [Fact]
    public void Validation_ReturnsFieldTextsOnly()
    {
        var error = Error.Validation(new Dictionary<string, string[]> { ["Name"] = ["Validation.Required"] });

        var presented = _presenter.Present(error);

        presented.Inline.ShouldBeNull();
        presented.Fields["Name"].Single().Key.ShouldBe("Error.Validation.Required");
        presented.Outcome.ShouldBe(ErrorPresentationOutcome.InlineOnly);
        _h.Status.Current.ShouldBeNull();
        _h.DialogHost.IsDialogOpen.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ErrorCategory.BusinessRule)]
    [InlineData(ErrorCategory.Conflict)]
    [InlineData(ErrorCategory.NotFound)]
    [InlineData(ErrorCategory.Forbidden)]
    [InlineData(ErrorCategory.LicenseRestricted)]
    [InlineData(ErrorCategory.LicenseFailure)]
    [InlineData(ErrorCategory.BackupFailure)]
    [InlineData(ErrorCategory.ConfigurationFailure)]
    public void InlineCategories_ReturnTheErrorTextAndDoNothingGlobal(ErrorCategory category)
    {
        var presented = _presenter.Present(Error.Create(category, "Some.Code"));

        presented.Inline!.Key.ShouldBe("Error.Some.Code");
        presented.Outcome.ShouldBe(ErrorPresentationOutcome.InlineOnly);
        _h.Status.Current.ShouldBeNull();
        _h.DialogHost.IsDialogOpen.ShouldBeFalse();
        _h.Database.IsAvailable.ShouldBeTrue();
    }

    [Theory]
    [InlineData(ErrorCategory.PrinterUnavailable, ErrorConditionKeys.Printer)]
    [InlineData(ErrorCategory.CashDrawerUnavailable, ErrorConditionKeys.CashDrawer)]
    public void DeviceErrors_SetAPersistentWarningCondition_AndKeepTheInlineText(ErrorCategory category, string key)
    {
        var presented = _presenter.Present(Error.Create(category, "Device.Code"));

        presented.Outcome.ShouldBe(ErrorPresentationOutcome.StatusCondition);
        presented.ConditionKey.ShouldBe(key);
        presented.Inline!.Key.ShouldBe("Error.Device.Code");
        _h.Status.Current!.Severity.ShouldBe(StatusSeverity.Warning);
        _h.Status.ClearCondition(key);
        _h.Status.Current.ShouldBeNull();
    }

    [Fact]
    public void DatabaseUnavailable_MarksTheDatabaseDown_AndShowsInline()
    {
        var presented = _presenter.Present(Error.Create(ErrorCategory.DatabaseUnavailable, "Database.Unavailable"));

        presented.Outcome.ShouldBe(ErrorPresentationOutcome.DatabaseUnavailable);
        presented.Inline.ShouldNotBeNull();
        _h.Database.IsAvailable.ShouldBeFalse();
    }

    [Fact]
    public void Unexpected_OpensTheDialogWithTheCorrelationId()
    {
        var id = Guid.CreateVersion7();
        var error = Error.Create(ErrorCategory.Unexpected, ErrorCodes.Unexpected, new Dictionary<string, object> { ["CorrelationId"] = id });

        var presented = _presenter.Present(error);

        presented.Outcome.ShouldBe(ErrorPresentationOutcome.UnexpectedDialog);
        var dialog = _h.DialogHost.Current.ShouldBeOfType<UnexpectedErrorDialogViewModel>();
        dialog.CorrelationId.ShouldBe(id.ToString("D"));
        dialog.HasReference.ShouldBeTrue();
        dialog.Title.Key.ShouldBe("Error.Unexpected.Title");
    }

    [Fact]
    public void Unexpected_WithoutAnId_HasNoReference()
    {
        _presenter.Present(Error.Create(ErrorCategory.Unexpected, ErrorCodes.Unexpected));

        _h.DialogHost.Current.ShouldBeOfType<UnexpectedErrorDialogViewModel>().HasReference.ShouldBeFalse();
    }

    [Fact]
    public void CodeArguments_AreIsolatedAsLtrRuns_InTheInlineText()
    {
        var args = new Dictionary<string, object> { ["receipt"] = "S-000123", ["product"] = "حليب" };

        var presented = _presenter.Present(Error.Create(ErrorCategory.BusinessRule, "Sale.Receipt", args));

        presented.Inline!.Args!["receipt"].ShouldBeOfType<YourPOS.Presentation.Localization.LtrText>();
        presented.Inline.Args["product"].ShouldBe("حليب");
    }

    [Fact]
    public async Task DatabaseStatusMonitor_RechecksEveryFiveSeconds_AndAnnouncesRecovery()
    {
        var healthy = false;
        _h.Dispatcher.OnQuery<CheckDatabaseHealthQuery, DatabaseHealthReport>(_ => Result.Success(Report(
            healthy ? DatabaseHealthStatus.Healthy : DatabaseHealthStatus.Unavailable)));
        var changes = 0;
        _h.Database.Changed += (_, _) => changes++;

        _h.Database.ReportUnavailable();
        _h.Database.ReportUnavailable();
        changes.ShouldBe(1);
        _h.Time.Advance(TimeSpan.FromSeconds(5));
        _h.Database.IsAvailable.ShouldBeFalse();
        _h.Dispatcher.Queries.Count.ShouldBe(1);

        healthy = true;
        _h.Time.Advance(TimeSpan.FromSeconds(5));
        await Task.Yield();

        _h.Database.IsAvailable.ShouldBeTrue();
        changes.ShouldBe(2);
        _h.Status.Current!.Text.Key.ShouldBe("Status.Database.Restored");
        _h.Time.Advance(TimeSpan.FromSeconds(30));
        _h.Dispatcher.Queries.Count.ShouldBe(2);
    }

    internal static DatabaseHealthReport Report(DatabaseHealthStatus status, params DatabaseHealthFinding[] findings)
        => new(status, findings, [], []);
}
