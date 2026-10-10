namespace YourPOS.Desktop.Controls;

/// <summary>Text-input reading direction (DESIGN-SYSTEM §13.8).</summary>
public enum InputDirection
{
    /// <summary>Not set: the input simply inherits the UI direction (default).</summary>
    Inherit,

    /// <summary>From the first strong character typed (user text: names, notes, search).</summary>
    Auto,

    /// <summary>Fixed left-to-right, IME off (codes, phone, email, username, scan box).</summary>
    Ltr,
}
