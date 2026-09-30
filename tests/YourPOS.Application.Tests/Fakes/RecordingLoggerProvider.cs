using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.Extensions.Logging;

namespace YourPOS.Application.Tests.Fakes;

public sealed record LogRecord(LogLevel Level, EventId EventId, string Message, Exception? Exception, IReadOnlyList<object?> Scopes);

/// <summary>Captures every log entry together with the active scopes; records a "Correlation" step per BeginScope.</summary>
public sealed class RecordingLoggerProvider(StepRecorder steps) : ILoggerProvider
{
    private readonly StepRecorder _steps = steps;
    private readonly AsyncLocal<ImmutableStack<object?>> _scopes = new();
    private readonly ConcurrentQueue<LogRecord> _records = new();

    public IReadOnlyList<LogRecord> Records => [.. _records];

    public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

    public void Dispose()
    {
    }

    private sealed class RecordingLogger(RecordingLoggerProvider owner) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            owner._steps.Record("Correlation");
            var previous = owner._scopes.Value ?? [];
            owner._scopes.Value = previous.Push(state);
            return new PopScope(owner, previous);
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => owner._records.Enqueue(new LogRecord(logLevel, eventId, formatter(state, exception), exception, [.. owner._scopes.Value ?? []]));
    }

    private sealed class PopScope(RecordingLoggerProvider owner, ImmutableStack<object?> previous) : IDisposable
    {
        public void Dispose() => owner._scopes.Value = previous;
    }
}
