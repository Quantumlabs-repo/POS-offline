using YourPOS.Application.Common;

namespace YourPOS.Application.Abstractions.Errors;

/// <summary>
/// Translates infrastructure exceptions (Npgsql, printer, drawer, backup, options) into categorized errors
/// (ARCHITECTURE §13.2). Implemented in Infrastructure because Application must not reference those libraries.
/// CorrelationBehavior asks every registered translator; unmatched exceptions become <see cref="ErrorCategory.Unexpected"/>.
/// </summary>
public interface IExceptionTranslator
{
    bool TryTranslate(Exception exception, out Error? error);
}
