using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// <see cref="OptionsValidationException"/> and missing database credentials → <see cref="ErrorCategory.ConfigurationFailure"/>.
/// Args carry only the failing option/key names (<c>Section</c>, <c>Keys</c>), never configured values.
/// </summary>
public sealed class ConfigurationExceptionTranslator : IExceptionTranslator
{
    public const string SectionArg = "Section";
    public const string KeysArg = "Keys";

    public bool TryTranslate(Exception exception, out Error? error)
    {
        ArgumentNullException.ThrowIfNull(exception);

        switch (exception)
        {
            case OptionsValidationException options:
                error = Error.Create(ErrorCategory.ConfigurationFailure, ErrorCodes.ConfigurationInvalid, ArgsFor(options));
                return true;

            case DatabaseCredentialUnavailableException credential:
                error = Error.Create(ErrorCategory.ConfigurationFailure, ErrorCodes.ConfigurationInvalid,
                    new Dictionary<string, object> { [SectionArg] = "Credentials", [KeysArg] = credential.CredentialName });
                return true;

            default:
                error = null;
                return false;
        }
    }

    internal static Dictionary<string, object> ArgsFor(OptionsValidationException exception)
    {
        var keys = exception.Failures
            .Select(OptionsFailure.KeyOf)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var section = SectionOf(exception.OptionsType) ?? exception.OptionsType.Name;
        return new Dictionary<string, object>
        {
            [SectionArg] = section,
            [KeysArg] = keys.Length > 0 ? string.Join(", ", keys) : section,
        };
    }

    private static string? SectionOf(Type optionsType)
        => optionsType.GetField("SectionName", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?.GetRawConstantValue() as string;
}
