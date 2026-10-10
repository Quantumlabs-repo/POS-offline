using Microsoft.Extensions.Logging;
using YourPOS.Application.Common;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Errors;

/// <summary>
/// ARCHITECTURE §13.3 category presentation. Validation: field texts only. BusinessRule, Conflict, NotFound, Forbidden,
/// LicenseRestricted, LicenseFailure, BackupFailure, ConfigurationFailure: inline text. PrinterUnavailable and
/// CashDrawerUnavailable: inline text plus a persistent status warning (the sale is never blocked by them).
/// DatabaseUnavailable: inline text and the database is marked unavailable. Unexpected: the Unexpected dialog with the
/// correlation id (and a generic inline text).
/// </summary>
public sealed partial class ErrorPresenter(
    IDialogService dialogs,
    IStatusMessageService status,
    IDatabaseStatus database,
    ILogger<ErrorPresenter> logger) : IErrorPresenter
{
    public PresentedError Present(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var fields = ErrorText.FieldTexts(error);
        var text = ErrorText.ToText(error);

        switch (error.Category)
        {
            case ErrorCategory.Validation:
                return new PresentedError(null, fields, ErrorPresentationOutcome.InlineOnly);

            case ErrorCategory.PrinterUnavailable:
                status.SetCondition(ErrorConditionKeys.Printer, new StatusMessage(text, StatusSeverity.Warning));
                return new PresentedError(text, fields, ErrorPresentationOutcome.StatusCondition, ErrorConditionKeys.Printer);

            case ErrorCategory.CashDrawerUnavailable:
                status.SetCondition(ErrorConditionKeys.CashDrawer, new StatusMessage(text, StatusSeverity.Warning));
                return new PresentedError(text, fields, ErrorPresentationOutcome.StatusCondition, ErrorConditionKeys.CashDrawer);

            case ErrorCategory.DatabaseUnavailable:
                database.ReportUnavailable();
                return new PresentedError(text, fields, ErrorPresentationOutcome.DatabaseUnavailable);

            case ErrorCategory.Unexpected:
                _ = ShowUnexpectedAsync(ErrorText.CorrelationId(error));
                return new PresentedError(text, fields, ErrorPresentationOutcome.UnexpectedDialog);

            default:
                return new PresentedError(text, fields, ErrorPresentationOutcome.InlineOnly);
        }
    }

    private async Task ShowUnexpectedAsync(string? correlationId)
    {
        try
        {
            await dialogs.ShowAsync(new UnexpectedErrorDialogViewModel(correlationId));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogDialogFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The unexpected-error dialog could not be shown.")]
    private partial void LogDialogFailed(Exception exception);
}
