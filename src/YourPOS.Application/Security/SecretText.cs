namespace YourPOS.Application.Security;

/// <summary>
/// A secret typed by a person — a password, a temporary password or an Owner recovery code (SECURITY.md §12). It is
/// carried by commands and results instead of a plain <see cref="string"/> so that a record's generated
/// <c>ToString()</c>, a log template or a debugger display never reveals it: <see cref="ToString"/> returns
/// <c>***</c>. The value is read only where it is needed (hashing, display of a newly generated recovery code) through
/// <see cref="Reveal"/>. Two instances never compare equal by value (no accidental equality/hash leaks).
/// </summary>
public sealed class SecretText
{
    public const string Mask = "***";

    private readonly string _value;

    public SecretText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
    }

    /// <summary>The number of UTF-16 code units (validators check emptiness/length without revealing the value).</summary>
    public int Length => _value.Length;

    public bool IsEmpty => _value.Length == 0;

    /// <summary>True when the value is empty or whitespace only.</summary>
    public bool IsBlank => string.IsNullOrWhiteSpace(_value);

    /// <summary>The plain value. Never log it, never store it in a long-lived object.</summary>
    public string Reveal() => _value;

    public override string ToString() => Mask;
}
