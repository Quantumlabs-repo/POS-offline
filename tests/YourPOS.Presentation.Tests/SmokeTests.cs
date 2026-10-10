namespace YourPOS.Presentation.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_Loads() => typeof(YourPOS.Presentation.AssemblyMarker).Assembly.ShouldNotBeNull();
}
