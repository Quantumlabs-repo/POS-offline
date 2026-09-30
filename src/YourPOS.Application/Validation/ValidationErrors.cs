namespace YourPOS.Application.Validation;

/// <summary>Collects field → error-code pairs for <see cref="Common.Error.Validation"/>.</summary>
public sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool IsEmpty => _errors.Count == 0;

    /// <summary>Records <paramref name="code"/> (for example <c>Validation.Required</c>) against <paramref name="field"/>.</summary>
    public void Add(string field, string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        if (!_errors.TryGetValue(field, out var codes))
        {
            codes = [];
            _errors.Add(field, codes);
        }

        if (!codes.Contains(code, StringComparer.Ordinal))
        {
            codes.Add(code);
        }
    }

    public IReadOnlyDictionary<string, string[]> ToDictionary()
        => _errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
}
