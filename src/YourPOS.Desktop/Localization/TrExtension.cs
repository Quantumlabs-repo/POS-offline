using System.Windows.Data;
using System.Windows.Markup;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// <c>{loc:Tr Key}</c>: a one-way <see cref="Binding"/> to <c>ILocalizationService[Key]</c>, so the text updates live
/// when the language changes (ARCHITECTURE §11.6). Never use <c>x:Static</c> or <c>StaticResource</c> for UI text.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var source = LocalizationSource.Instance;
        if (source is null)
        {
            // Designer / not yet composed: show the key marker rather than failing XAML load.
            return "[" + Key + "]";
        }

        var binding = new Binding("[" + Key + "]")
        {
            Source = source,
            Mode = BindingMode.OneWay,
        };
        return binding.ProvideValue(serviceProvider);
    }
}
