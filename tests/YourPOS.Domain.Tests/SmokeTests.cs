namespace YourPOS.Domain.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads() => typeof(YourPOS.Domain.AssemblyMarker).Assembly.ShouldNotBeNull();
}
