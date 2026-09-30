using System.Diagnostics;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Pipeline;

/// <summary>
/// Outermost step (ARCHITECTURE §9.2, §13.2, §14): assigns a UUIDv7 correlation id, opens a log scope
/// (CorrelationId, Command type name), times the call, and is the single place exceptions are caught and translated
/// into categorized errors. Cancellation requested by the caller is rethrown, not converted.
/// </summary>
internal sealed class CorrelationBehavior<TRequest, TResult>(
    DispatchContext context,
    IEnumerable<IExceptionTranslator> translators,
    ILoggerFactory loggerFactory) : IPipelineBehavior<TRequest, TResult>
    where TRequest : notnull
{
    private static readonly string RequestName = typeof(TRequest).Name;

    private readonly DispatchContext _context = context;
    private readonly IExceptionTranslator[] _translators = translators.ToArray();
    private readonly ILogger _logger = loggerFactory.CreateLogger(PipelineLog.Category);

    public async Task<Result<TResult>> HandleAsync(TRequest request, PipelineNext<TResult> next, CancellationToken ct)
    {
        var correlationId = Guid.CreateVersion7();
        _context.CorrelationId = correlationId;
        _context.RequestName = RequestName;

        using var scope = _logger.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["CorrelationId"] = correlationId,
            ["Command"] = RequestName,
        });

        var started = Stopwatch.GetTimestamp();
        PipelineLog.Started(_logger, RequestName);
        try
        {
            var result = await next().ConfigureAwait(false);
            var elapsed = ElapsedMs(started);
            if (result.IsFailure)
            {
                PipelineLog.ExpectedFailure(_logger, RequestName, result.Error.Category.ToString(), result.Error.Code, elapsed);
            }
            else
            {
                PipelineLog.Succeeded(_logger, RequestName, elapsed);
            }

            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            PipelineLog.Cancelled(_logger, RequestName, ElapsedMs(started));
            throw;
        }
#pragma warning disable CA1031 // The pipeline edge must catch every exception exactly once and translate it (§13.1).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            var elapsed = ElapsedMs(started);
            var translated = Translate(exception);
            if (translated is not null)
            {
                PipelineLog.TranslatedException(_logger, exception, RequestName, translated.Category.ToString(), translated.Code, elapsed);
                return Result<TResult>.Failure(translated);
            }

            PipelineLog.UnexpectedException(_logger, exception, RequestName, elapsed);
            return Result<TResult>.Failure(Error.Create(
                ErrorCategory.Unexpected,
                ErrorCodes.Unexpected,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["CorrelationId"] = correlationId }));
        }
    }

    private Error? Translate(Exception exception)
    {
        foreach (var translator in _translators)
        {
            try
            {
                if (translator.TryTranslate(exception, out var error) && error is not null)
                {
                    return error;
                }
            }
#pragma warning disable CA1031 // A faulty translator must not hide the original failure; it falls through to Unexpected.
            catch (Exception translatorFailure)
#pragma warning restore CA1031
            {
                PipelineLog.TranslatorFailed(_logger, translatorFailure, translator.GetType().Name, RequestName);
            }
        }

        return null;
    }

    private static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
