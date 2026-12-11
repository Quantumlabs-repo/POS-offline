using YourPOS.Domain.Common;

namespace YourPOS.Application.Common;

/// <summary>Maps a language-neutral Domain failure to an Application <see cref="Error"/> (same code, same args).</summary>
public static class DomainErrorExtensions
{
    public static Error ToError(this DomainError error, ErrorCategory category = ErrorCategory.BusinessRule)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Error.Create(category, error.Code, error.Args);
    }
}
