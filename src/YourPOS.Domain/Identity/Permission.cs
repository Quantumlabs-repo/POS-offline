using YourPOS.Domain.Common;

namespace YourPOS.Domain.Identity;

/// <summary>
/// Seeded permission reference data (DATABASE §3.8 <c>permissions</c>), keyed by its code
/// (<c>^[a-z]+(\.[a-z]+)+$</c>, e.g. <c>sales.create</c>). Only migrations insert permissions.
/// </summary>
public sealed class Permission
{
    private Permission()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public static Permission Create(string code, string description)
    {
        if (!IsValidCode(code))
        {
            throw new ArgumentException("Permission codes are dot-separated lower-case words, e.g. 'sales.create'.", nameof(code));
        }

        return new Permission { Code = code, Description = Ensure.Text(description, 1, 500) };
    }

    /// <summary>Matches <c>^[a-z]+(\.[a-z]+)+$</c>.</summary>
    public static bool IsValidCode(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return false;
        }

        var segments = code.Split('.');
        return segments.Length >= 2 && segments.All(segment => segment.Length > 0 && segment.All(c => c is >= 'a' and <= 'z'));
    }
}
