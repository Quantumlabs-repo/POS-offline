using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Infrastructure.Backup;
using YourPOS.Infrastructure.Hardware;

namespace YourPOS.Infrastructure.Errors;

/// <summary>Printer, cash-drawer and backup exceptions (ARCHITECTURE §13.2, U10).</summary>
public sealed class DeviceExceptionTranslator : IExceptionTranslator
{
    public bool TryTranslate(Exception exception, out Error? error)
    {
        ArgumentNullException.ThrowIfNull(exception);

        error = exception switch
        {
            PrinterException => Error.Create(ErrorCategory.PrinterUnavailable, ErrorCodes.PrinterUnavailable),
            CashDrawerException => Error.Create(ErrorCategory.CashDrawerUnavailable, ErrorCodes.CashDrawerUnavailable),
            BackupProcessException => Error.Create(ErrorCategory.BackupFailure, ErrorCodes.BackupFailed),
            _ => null,
        };
        return error is not null;
    }
}
