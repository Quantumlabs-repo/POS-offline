namespace YourPOS.Licensing.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads() => typeof(YourPOS.Licensing.AssemblyMarker).Assembly.ShouldNotBeNull();
}
