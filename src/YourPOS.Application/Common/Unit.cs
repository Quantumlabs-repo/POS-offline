namespace YourPOS.Application.Common;

/// <summary>The "no value" result type for commands that return nothing.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value;
}
