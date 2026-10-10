namespace YourPOS.Desktop.Behaviors;

/// <summary>Script of the first strong character, used to tag <c>Language</c> for Narrator (§12.1 item 13).</summary>
public enum TextScript
{
    None,
    Latin,
    Arabic,
    Hebrew,

    /// <summary>Another left-to-right script (Greek, Cyrillic, CJK...): direction LTR, language not changed.</summary>
    OtherLeftToRight,
}
