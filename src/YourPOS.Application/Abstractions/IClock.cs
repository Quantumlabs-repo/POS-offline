namespace YourPOS.Application.Abstractions;

/// <summary>The single source of "now" (D16: IClock timestamps, no DB now()). Domain receives time as an argument.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
