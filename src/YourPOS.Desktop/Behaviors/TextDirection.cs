using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace YourPOS.Desktop.Behaviors;

/// <summary>
/// <c>bhv:TextDirection.Auto="True"</c> (DESIGN-SYSTEM §13.8) for user-entered text in a <see cref="TextBox"/> or a
/// display <see cref="TextBlock"/>: the element's <c>FlowDirection</c> follows the first strong character of its text
/// (Arabic/Hebrew → RTL, Latin → LTR, none → the inherited UI direction), live while typing; the text stays at the UI
/// START edge by compensating <c>TextAlignment</c>; and <c>Language</c> is set from the detected script so Narrator
/// reads it with the right voice (§12.1 item 13). Presentation only: the stored text is never changed.
/// <para>
/// Implementation: the element's own Text and its parent's FlowDirection are observed through bindings into private
/// attached properties (no event subscriptions, so nothing leaks). Assumes start-aligned text (the design default).
/// </para>
/// </summary>
public static class TextDirection
{
    public static readonly DependencyProperty AutoProperty = DependencyProperty.RegisterAttached(
        "Auto", typeof(bool), typeof(TextDirection), new PropertyMetadata(false, OnAutoChanged));

    private static readonly DependencyProperty ObservedTextProperty = DependencyProperty.RegisterAttached(
        "ObservedText", typeof(string), typeof(TextDirection), new PropertyMetadata(null, OnObservedChanged));

    private static readonly DependencyProperty UiFlowDirectionProperty = DependencyProperty.RegisterAttached(
        "UiFlowDirection", typeof(FlowDirection), typeof(TextDirection),
        new PropertyMetadata(FlowDirection.LeftToRight, OnObservedChanged));

    private static readonly DependencyPropertyKey DiffersFromUiPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "DiffersFromUi", typeof(bool), typeof(TextDirection), new PropertyMetadata(false));

    /// <summary>
    /// True while the element's own reading direction differs from the UI direction (auto text in the other script, or
    /// a fixed-LTR field in an RTL UI). Input templates use it to keep adornments (search icon, Clear button, error
    /// icon) at the UI start/end edges although the box itself is mirrored back.
    /// </summary>
    public static readonly DependencyProperty DiffersFromUiProperty = DiffersFromUiPropertyKey.DependencyProperty;

    public static bool GetDiffersFromUi(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(DiffersFromUiProperty);
    }

    internal static void SetDiffersFromUi(DependencyObject element, bool value) => element.SetValue(DiffersFromUiPropertyKey, value);

    public static bool GetAuto(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(AutoProperty);
    }

    public static void SetAuto(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(AutoProperty, value);
    }

    /// <summary>
    /// Binds <paramref name="target"/> to the FlowDirection of its nearest FrameworkElement ancestor, i.e. the UI
    /// direction the element would inherit if it did not set its own. Shared with <c>InputAssist</c> (fixed-LTR fields).
    /// </summary>
    internal static void BindUiFlowDirection(FrameworkElement element, DependencyProperty target)
        => BindingOperations.SetBinding(element, target, new Binding(nameof(FrameworkElement.FlowDirection))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(FrameworkElement), 1),
            Mode = BindingMode.OneWay,
            FallbackValue = FlowDirection.LeftToRight,
        });

    /// <summary>TextAlignment that keeps text at the UI start edge when the element's own direction may differ.</summary>
    internal static TextAlignment StartAlignment(FlowDirection element, FlowDirection ui)
        => element == ui ? TextAlignment.Left : TextAlignment.Right;

    private static void OnAutoChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (e.NewValue is true)
        {
            var textProperty = element switch
            {
                TextBox => TextBox.TextProperty,
                TextBlock => TextBlock.TextProperty,
                _ => null,
            };
            if (textProperty is null)
            {
                return;
            }

            BindingOperations.SetBinding(element, ObservedTextProperty, new Binding { Path = new PropertyPath(textProperty), Source = element, Mode = BindingMode.OneWay });
            BindUiFlowDirection(element, UiFlowDirectionProperty);
        }
        else
        {
            BindingOperations.ClearBinding(element, ObservedTextProperty);
            BindingOperations.ClearBinding(element, UiFlowDirectionProperty);
            element.ClearValue(FrameworkElement.FlowDirectionProperty);
            element.ClearValue(FrameworkElement.LanguageProperty);
            element.ClearValue(DiffersFromUiPropertyKey);
            element.ClearValue(element is TextBox ? TextBox.TextAlignmentProperty : TextBlock.TextAlignmentProperty);
        }
    }

    private static void OnObservedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || !GetAuto(element))
        {
            return;
        }

        var ui = (FlowDirection)element.GetValue(UiFlowDirectionProperty);
        var (direction, script) = BidiDetection.Detect((string?)element.GetValue(ObservedTextProperty));
        var own = direction switch
        {
            TextReadingDirection.LeftToRight => FlowDirection.LeftToRight,
            TextReadingDirection.RightToLeft => FlowDirection.RightToLeft,
            _ => ui,
        };

        element.SetCurrentValue(FrameworkElement.FlowDirectionProperty, own);
        SetDiffersFromUi(element, own != ui);
        var alignment = StartAlignment(own, ui);
        element.SetCurrentValue(element is TextBox ? TextBox.TextAlignmentProperty : TextBlock.TextAlignmentProperty, alignment);

        var language = script switch
        {
            TextScript.Arabic => "ar",
            TextScript.Hebrew => "he",
            TextScript.Latin => "en",
            _ => null,
        };
        if (language is null)
        {
            element.ClearValue(FrameworkElement.LanguageProperty);
        }
        else
        {
            element.SetCurrentValue(FrameworkElement.LanguageProperty, XmlLanguage.GetLanguage(language));
        }
    }
}
