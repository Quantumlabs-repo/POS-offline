using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// Attached property for window roots: <c>loc:LocalizationRoot.IsEnabled="True"</c> binds <c>FlowDirection</c> and
/// <c>Language</c> (xml:lang) to <see cref="ILocalizationService.IsRightToLeft"/> / <see cref="ILocalizationService.CurrentLanguage"/>
/// (through <see cref="RightToLeftToFlowDirectionConverter"/> and <see cref="LanguageToXmlLanguageConverter"/>) and pins digit shapes to European
/// (<see cref="NumberSubstitution"/>), so Windows regional settings can never render Arabic-Indic digits
/// (DESIGN-SYSTEM §13.1, §13.5). Every window sets it.
/// </summary>
public static class LocalizationRoot
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(LocalizationRoot),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsEnabledProperty);
    }

    public static void SetIsEnabled(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsEnabledProperty, value);
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        NumberSubstitution.SetSubstitution(element, NumberSubstitutionMethod.European);

        var source = LocalizationSource.Instance;
        if (source is null)
        {
            return;
        }

        element.SetBinding(FrameworkElement.FlowDirectionProperty, new Binding(nameof(ILocalizationService.IsRightToLeft))
        {
            Source = source,
            Mode = BindingMode.OneWay,
            Converter = RightToLeftToFlowDirectionConverter.Instance,
        });
        element.SetBinding(FrameworkElement.LanguageProperty, new Binding(nameof(ILocalizationService.CurrentLanguage))
        {
            Source = source,
            Mode = BindingMode.OneWay,
            Converter = LanguageToXmlLanguageConverter.Instance,
        });
    }
}
