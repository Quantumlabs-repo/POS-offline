namespace YourPOS.Desktop.Behaviors;

/// <summary>Reading direction of a text, from its first strong character (DESIGN-SYSTEM §13.8).</summary>
public enum TextReadingDirection
{
    /// <summary>No strong character (empty, digits, punctuation): the element keeps the UI direction.</summary>
    Neutral,

    LeftToRight,

    RightToLeft,
}
