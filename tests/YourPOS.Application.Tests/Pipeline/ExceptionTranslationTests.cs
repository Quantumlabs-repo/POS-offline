using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class ExceptionTranslationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TranslatorHit_ReturnsItsCategory_AndLogsWarning()
    {
        await using var harness = PipelineHarness.Create(s => s.AddSingleton<IExceptionTranslator, TimeoutTranslator>());

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Throw, new TimeoutException("socket")), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.DatabaseUnavailable);
        result.Error.Code.ShouldBe(ErrorCodes.DatabaseUnavailable);
        harness.Logs.Records.ShouldContain(r => r.Level == LogLevel.Warning && r.Exception is TimeoutException);
    }

    [Fact]
    public async Task UnknownException_IsUnexpected_WithCorrelationIdArg_AndLoggedAtError()
    {
        await using var harness = PipelineHarness.Create(s => s.AddSingleton<IExceptionTranslator, TimeoutTranslator>());

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Throw, new InvalidOperationException("boom")), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Unexpected);
        result.Error.Code.ShouldBe(ErrorCodes.Unexpected);
        var correlationId = result.Error.Args!["CorrelationId"].ShouldBeOfType<Guid>();
        var errorLog = harness.Logs.Records.Single(r => r.Level == LogLevel.Error);
        errorLog.Exception.ShouldBeOfType<InvalidOperationException>();
        errorLog.Scopes.OfType<IReadOnlyDictionary<string, object>>().Single()["CorrelationId"].ShouldBe(correlationId);
    }

    [Fact]
    public async Task FaultyTranslator_FallsThroughToUnexpected()
    {
        await using var harness = PipelineHarness.Create(s => s.AddSingleton<IExceptionTranslator, ThrowingTranslator>());

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Throw, new TimeoutException()), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Unexpected);
    }

    [Fact]
    public async Task CancellationRequestedByCaller_IsRethrown()
    {
        await using var harness = PipelineHarness.Create();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Throw, new OperationCanceledException(cts.Token)), cts.Token));
    }

    [Fact]
    public async Task CancellationNotRequestedByCaller_IsTranslated()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Throw, new OperationCanceledException()), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Unexpected);
    }

    [Fact]
    public async Task ExpectedFailure_IsLoggedAtWarning_NotError()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Fail), Ct);

        result.Error.ShouldBe(ProbeErrors.HandlerFailed);
        harness.Logs.Records.ShouldContain(r => r.Level == LogLevel.Warning && r.Message.Contains("Test.HandlerFailed", StringComparison.Ordinal));
        harness.Logs.Records.ShouldNotContain(r => r.Level >= LogLevel.Error);
    }

    private sealed class TimeoutTranslator : IExceptionTranslator
    {
        public bool TryTranslate(Exception exception, out Error? error)
        {
            error = exception is TimeoutException ? Error.Create(ErrorCategory.DatabaseUnavailable, ErrorCodes.DatabaseUnavailable) : null;
            return error is not null;
        }
    }

    private sealed class ThrowingTranslator : IExceptionTranslator
    {
        public bool TryTranslate(Exception exception, out Error? error) => throw new NotSupportedException("broken translator");
    }
}
