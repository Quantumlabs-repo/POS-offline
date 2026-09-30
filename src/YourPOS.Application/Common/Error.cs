namespace YourPOS.Application.Common;

/// <summary>
/// A language-neutral failure (ARCHITECTURE §13.1, §11.6). Application and Domain never produce display text:
/// Desktop maps <see cref="MessageKey"/> (default <c>Error.{Code}</c>) plus <see cref="Args"/> to a localized string.
/// </summary>
public sealed record Error(
    ErrorCategory Category,
    string Code,
    string MessageKey,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null,
    IReadOnlyDictionary<string, object>? Args = null)
{
    public static Error Create(ErrorCategory category, string code, IReadOnlyDictionary<string, object>? args = null)
        => new(category, code, MessageKeyFor(code), null, args);

    public static Error Validation(IReadOnlyDictionary<string, string[]> fieldErrors)
        => new(ErrorCategory.Validation, ErrorCodes.ValidationFailed, MessageKeyFor(ErrorCodes.ValidationFailed), fieldErrors);

    public static string MessageKeyFor(string code) => "Error." + code;
}
