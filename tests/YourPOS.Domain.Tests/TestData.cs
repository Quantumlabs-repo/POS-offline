namespace YourPOS.Domain.Tests;

/// <summary>Shared fixed instants and ids for domain tests.</summary>
internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 10, 1);

    public static readonly Guid UserId = Guid.CreateVersion7();
}
