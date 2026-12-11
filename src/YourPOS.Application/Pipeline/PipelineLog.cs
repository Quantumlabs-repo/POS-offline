using Microsoft.Extensions.Logging;

namespace YourPOS.Application.Pipeline;

/// <summary>Pipeline log events. Identifiers and type names only — payloads are never logged (ARCHITECTURE §14).</summary>
internal static partial class PipelineLog
{
    public const string Category = "YourPOS.Application.Pipeline";

    [LoggerMessage(EventId = 1000, Level = LogLevel.Debug, Message = "{Command} started")]
    public static partial void Started(ILogger logger, string command);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Debug, Message = "{Command} succeeded in {ElapsedMs} ms")]
    public static partial void Succeeded(ILogger logger, string command, long elapsedMs);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning, Message = "{Command} failed with {ErrorCategory} {ErrorCode} in {ElapsedMs} ms")]
    public static partial void ExpectedFailure(ILogger logger, string command, string errorCategory, string errorCode, long elapsedMs);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Warning, Message = "{Command} raised an exception translated to {ErrorCategory} {ErrorCode} in {ElapsedMs} ms")]
    public static partial void TranslatedException(ILogger logger, Exception exception, string command, string errorCategory, string errorCode, long elapsedMs);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Error, Message = "{Command} failed unexpectedly in {ElapsedMs} ms")]
    public static partial void UnexpectedException(ILogger logger, Exception exception, string command, long elapsedMs);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug, Message = "{Command} cancelled after {ElapsedMs} ms")]
    public static partial void Cancelled(ILogger logger, string command, long elapsedMs);

    [LoggerMessage(EventId = 1006, Level = LogLevel.Error, Message = "Exception translator {Translator} threw while translating a failure of {Command}")]
    public static partial void TranslatorFailed(ILogger logger, Exception exception, string translator, string command);

    [LoggerMessage(EventId = 1100, Level = LogLevel.Warning, Message = "Authorization denied for {Command}: {ErrorCode} (permission {Permission}, user {UserId})")]
    public static partial void AuthorizationDenied(ILogger logger, string command, string errorCode, string? permission, Guid? userId);

    [LoggerMessage(EventId = 1101, Level = LogLevel.Information, Message = "{Command} requires a manager override for {Permission} (user {UserId})")]
    public static partial void OverrideRequired(ILogger logger, string command, string permission, Guid? userId);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Information, Message = "{Command} admitted with override grant {GrantId} for {Permission} (approver {ApproverUserId})")]
    public static partial void OverrideConsumed(ILogger logger, string command, Guid grantId, string permission, Guid approverUserId);

    [LoggerMessage(EventId = 1103, Level = LogLevel.Error, Message = "Writing the permission.denied audit for {Command} failed")]
    public static partial void DenialAuditFailed(ILogger logger, Exception exception, string command);

    [LoggerMessage(EventId = 1104, Level = LogLevel.Information, Message = "{Command} requires step-up re-authentication for {Permission} (user {UserId})")]
    public static partial void StepUpRequired(ILogger logger, string command, string permission, Guid? userId);

    [LoggerMessage(EventId = 1105, Level = LogLevel.Information, Message = "{Command} refused by the session state {ErrorCode} (user {UserId})")]
    public static partial void SessionGateRefused(ILogger logger, string command, string errorCode, Guid? userId);

    [LoggerMessage(EventId = 1200, Level = LogLevel.Warning, Message = "{Command} blocked by license mode {Mode} ({Reason})")]
    public static partial void LicenseBlocked(ILogger logger, string command, string mode, string reason);

    [LoggerMessage(EventId = 1300, Level = LogLevel.Error, Message = "Rolling back the transaction of {Command} failed")]
    public static partial void RollbackFailed(ILogger logger, Exception exception, string command);
}
