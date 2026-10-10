using System.Windows;
using System.Windows.Controls;
using YourPOS.Application.Security;

namespace YourPOS.Desktop.Behaviors;

/// <summary>
/// Two-way binding of a <see cref="PasswordBox"/> to a <see cref="SecretText"/> property (PasswordBox.Password is not a
/// dependency property, and a password must not travel as a plain string through bindings; SECURITY.md §12). Typing
/// updates the source; when the ViewModel sets the property to null or empty (after every attempt) the box is cleared.
/// The box is always left-to-right (credentials are not user text; DESIGN-SYSTEM §8.7).
/// </summary>
public static class PasswordAssist
{
    private static readonly SecretText Unset = new(string.Empty);

    public static readonly DependencyProperty SecretProperty = DependencyProperty.RegisterAttached(
        "Secret",
        typeof(SecretText),
        typeof(PasswordAssist),
        new FrameworkPropertyMetadata(Unset, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSecretChanged));

    private static readonly DependencyProperty IsUpdatingProperty = DependencyProperty.RegisterAttached(
        "IsUpdating", typeof(bool), typeof(PasswordAssist), new FrameworkPropertyMetadata(false));

    public static SecretText? GetSecret(DependencyObject element) => (SecretText?)Checked(element).GetValue(SecretProperty);

    public static void SetSecret(DependencyObject element, SecretText? value) => Checked(element).SetValue(SecretProperty, value);

    private static void OnSecretChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PasswordBox box)
        {
            return;
        }

        if (ReferenceEquals(e.OldValue, DependencyProperty.UnsetValue) || ReferenceEquals(e.OldValue, Unset))
        {
            box.PasswordChanged -= OnPasswordChanged;
            box.PasswordChanged += OnPasswordChanged;
        }

        if ((bool)box.GetValue(IsUpdatingProperty))
        {
            return;
        }

        if ((e.NewValue is not SecretText secret || secret.IsEmpty) && box.Password.Length > 0)
        {
            box.Clear();
        }
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        box.SetValue(IsUpdatingProperty, true);
        try
        {
            box.SetCurrentValue(SecretProperty, new SecretText(box.Password));
        }
        finally
        {
            box.SetValue(IsUpdatingProperty, false);
        }
    }

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }
}
