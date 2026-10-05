namespace YourPOS.Domain.Common;

/// <summary>Small text checks shared by entities whose user-entered text is an expected-failure source.</summary>
public static class TextRules
{
    /// <summary>Trims; null, empty or whitespace-only becomes null.</summary>
    public static string? NullIfBlank(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    /// <summary>True when the trimmed value has <paramref name="minLength"/>..<paramref name="maxLength"/> characters.</summary>
    public static bool HasTrimmedLength(string? value, int minLength, int maxLength)
    {
        var length = value?.Trim().Length ?? 0;
        return length >= minLength && length <= maxLength;
    }
}
