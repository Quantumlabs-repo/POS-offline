namespace YourPOS.Infrastructure.Hardware;

/// <summary>A receipt-printer failure (translated to <c>PrinterUnavailable</c>, ARCHITECTURE §13.2). Messages carry no secrets.</summary>
public sealed class PrinterException : Exception
{
    public PrinterException()
    {
    }

    public PrinterException(string message)
        : base(message)
    {
    }

    public PrinterException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A cash-drawer failure, through-printer or direct (translated to <c>CashDrawerUnavailable</c>, U10).</summary>
public sealed class CashDrawerException : Exception
{
    public CashDrawerException()
    {
    }

    public CashDrawerException(string message)
        : base(message)
    {
    }

    public CashDrawerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
