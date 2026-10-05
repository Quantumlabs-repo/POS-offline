namespace YourPOS.Domain.Common;

/// <summary>
/// An expected, language-neutral business-rule failure raised by the Domain (ARCHITECTURE §13.1, §11.6).
/// <see cref="Code"/> is a stable <c>Module.Reason</c> constant from the module's error class; Application maps it to
/// its own <c>Error</c> (and Desktop to the <c>Error.{Code}</c> resource key). Programming errors throw instead.
/// </summary>
public sealed record DomainError(string Code, IReadOnlyDictionary<string, object>? Args = null)
{
    public static DomainError Create(string code, IReadOnlyDictionary<string, object>? args = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return new DomainError(code, args);
    }
}
