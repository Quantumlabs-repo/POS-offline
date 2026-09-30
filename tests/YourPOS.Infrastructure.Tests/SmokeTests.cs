namespace YourPOS.Infrastructure.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads() => typeof(YourPOS.Infrastructure.AssemblyMarker).Assembly.ShouldNotBeNull();
}
