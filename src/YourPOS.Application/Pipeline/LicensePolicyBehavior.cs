using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Common;
using YourPOS.Application.Licensing;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Pipeline;

/// <summary>
/// The Restricted/Invalid gate (LICENSING.md §6.1): in those modes a command runs only when
/// <see cref="RestrictedModePolicy"/> allows it; unclassified commands are blocked. Commands only — queries never
/// reach this behavior.
/// </summary>
internal sealed class LicensePolicyBehavior<TCommand, TResult>(ILicenseState licenseState, ILoggerFactory loggerFactory)
    : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private static readonly string CommandName = typeof(TCommand).Name;
    private static readonly bool AllowedInRestricted = RestrictedModePolicy.IsAllowedInRestricted(typeof(TCommand));

    private readonly ILicenseState _licenseState = licenseState;
    private readonly ILogger _logger = loggerFactory.CreateLogger(PipelineLog.Category);

    public Task<Result<TResult>> HandleAsync(TCommand request, PipelineNext<TResult> next, CancellationToken ct)
    {
        var snapshot = _licenseState.Current;
        if (!snapshot.IsRestricted || AllowedInRestricted)
        {
            return next();
        }

        PipelineLog.LicenseBlocked(_logger, CommandName, snapshot.Mode.ToString(), snapshot.Reason.ToString());
        return Task.FromResult(Result<TResult>.Failure(Error.Create(
            ErrorCategory.LicenseRestricted,
            ErrorCodes.LicenseRestricted,
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Mode"] = snapshot.Mode,
                ["Reason"] = snapshot.Reason,
            })));
    }
}
