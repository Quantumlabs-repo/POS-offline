namespace YourPOS.Application.Validation;

/// <summary>
/// Generic field-level validation codes (language-neutral; Desktop shows <c>Error.{Code}</c>). Feature validators prefer
/// their module's specific codes (for example <c>Catalog.InvalidName</c>) and use these only for generic shapes.
/// </summary>
public static class ValidationCodes
{
    /// <summary>A required value is missing (empty id, missing list).</summary>
    public const string Required = "Validation.Required";

    /// <summary>A number is outside its allowed range (page, page size, limit).</summary>
    public const string OutOfRange = "Validation.OutOfRange";

    /// <summary>An enum value that is not defined, or not allowed for this request.</summary>
    public const string InvalidOption = "Validation.InvalidOption";
}
