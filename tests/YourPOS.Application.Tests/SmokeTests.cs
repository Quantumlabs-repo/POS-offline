namespace YourPOS.Application.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads() => typeof(YourPOS.Application.AssemblyMarker).Assembly.ShouldNotBeNull();
}
