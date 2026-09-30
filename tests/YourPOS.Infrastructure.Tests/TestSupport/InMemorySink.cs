using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace YourPOS.Infrastructure.Tests.TestSupport;

/// <summary>Captures events and renders them with the production formatter (compact JSON).</summary>
internal sealed class InMemorySink : ILogEventSink
{
    private readonly CompactJsonFormatter _formatter = new();

    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

    public string RenderAll()
    {
        using var writer = new StringWriter();
        foreach (var logEvent in Events)
        {
            _formatter.Format(logEvent, writer);
        }

        return writer.ToString();
    }
}
