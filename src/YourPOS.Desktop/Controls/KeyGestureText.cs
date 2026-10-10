using System.Globalization;
using System.Text;
using System.Windows.Input;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Display text for a shortcut (DESIGN-SYSTEM §7.14, §13.10): key names are never translated and always LTR ("F12",
/// "Ctrl+B", "Del", "Esc"); they name physical keycaps. Used by <see cref="KeyHint"/> so views never write key names as
/// literal text.
/// </summary>
public static class KeyGestureText
{
    public static string Format(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (key == Key.None)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            builder.Append("Ctrl+");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            builder.Append("Shift+");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            builder.Append("Alt+");
        }

        builder.Append(KeyName(key));
        return builder.ToString();
    }

    public static string KeyName(Key key) => key switch
    {
        Key.Delete => "Del",
        Key.Escape => "Esc",
        Key.Return => "Enter",
        Key.Back => "Backspace",
        Key.Insert => "Ins",
        Key.PageUp => "PgUp",
        Key.PageDown => "PgDn",
        Key.Add => "Num +",
        Key.Subtract => "Num -",
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Space => "Space",
        Key.Tab => "Tab",
        Key.Up => "Up",
        Key.Down => "Down",
        Key.Left => "Left",
        Key.Right => "Right",
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + ((int)(key - Key.NumPad0)).ToString(CultureInfo.InvariantCulture),
        _ => key.ToString(),
    };
}
