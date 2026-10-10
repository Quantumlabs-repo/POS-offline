using System.Windows.Data;
using System.Windows.Markup;
using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// <c>{loc:TrBinding Path}</c>: renders a ViewModel property holding a <see cref="LocalizedText"/> (or an enum /
/// <see cref="YourPOS.Application.Common.Error"/>) through <see cref="LocalizedTextConverter"/>. The binding also
/// listens to <see cref="ILocalizationService.CurrentLanguage"/>, so the text re-renders on a runtime language switch.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrBindingExtension : MarkupExtension
{
    public TrBindingExtension()
    {
    }

    public TrBindingExtension(string path) => Path = path;

    [ConstructorArgument("path")]
    public string Path { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var multi = new MultiBinding
        {
            Converter = LocalizedTextConverter.Instance,
            Mode = BindingMode.OneWay,
        };
        multi.Bindings.Add(new Binding(Path) { Mode = BindingMode.OneWay });

        var source = LocalizationSource.Instance;
        if (source is not null)
        {
            multi.Bindings.Add(new Binding(nameof(ILocalizationService.CurrentLanguage))
            {
                Source = source,
                Mode = BindingMode.OneWay,
            });
        }

        return multi.ProvideValue(serviceProvider);
    }
}
