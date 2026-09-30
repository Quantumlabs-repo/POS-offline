namespace YourPOS.Infrastructure.Tests.TestSupport;

/// <summary>
/// Tests that build a host with <c>AddYourPosLogging</c> touch Serilog's static logger, so they must not run in parallel.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerilogGlobalStateCollection
{
    public const string Name = "Serilog global state";
}
