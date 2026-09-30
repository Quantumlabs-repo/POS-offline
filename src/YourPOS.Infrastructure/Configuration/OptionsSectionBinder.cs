using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Binds an options section and turns a binder type error (for example <c>"Port": "abc"</c> or an unknown enum name
/// in a hand-edited file) into an <see cref="OptionsValidationException"/>, so it is reported like any other invalid
/// setting: the configuration error screen names the key (exit code 2) and <c>ConfigurationExceptionTranslator</c>
/// maps it to <c>ConfigurationFailure</c>, instead of a generic startup failure. The configured value is never echoed.
/// </summary>
internal static partial class OptionsSectionBinder
{
    public static void Bind<TOptions>(IConfiguration section, TOptions options, string sectionName)
        where TOptions : class
    {
        try
        {
            section.Bind(options);
        }
        catch (InvalidOperationException ex)
        {
            var key = BinderKeyPattern().Match(ex.Message) is { Success: true } match ? match.Groups[1].Value : sectionName;
            throw new OptionsValidationException(
                Options.DefaultName,
                typeof(TOptions),
                [OptionsFailure.For(key, "has a value of the wrong type.")]);
        }
    }

    // The binder message names the path as: ... at 'Section:Key' to type ...
    [GeneratedRegex(@"\bat '([^']+)'")]
    private static partial Regex BinderKeyPattern();
}
