namespace YourPOS.Infrastructure.Backup;

/// <summary>
/// A <c>pg_dump</c>/<c>pg_restore</c> or backup-file failure (translated to <c>BackupFailure</c>, ARCHITECTURE §13.2).
/// Messages never contain credentials or command lines with secrets.
/// </summary>
public sealed class BackupProcessException : Exception
{
    public BackupProcessException()
    {
    }

    public BackupProcessException(string message)
        : base(message)
    {
    }

    public BackupProcessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The child process exit code, when the failure came from a tool run.</summary>
    public int? ExitCode { get; init; }
}
