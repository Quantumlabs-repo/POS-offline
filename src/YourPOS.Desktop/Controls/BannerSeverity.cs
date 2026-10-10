namespace YourPOS.Desktop.Controls;

/// <summary>Shell license banner variants (DESIGN-SYSTEM §5.2 license table, §7.11, §8.4).</summary>
public enum BannerSeverity
{
    /// <summary>Approaching expiry: warning subtle background, primary text, dismissible.</summary>
    Warning,

    /// <summary>Grace period: warning fill, dark text, not dismissible.</summary>
    Grace,

    /// <summary>Restricted / invalid / clock rollback: dark red fill, white text, not dismissible.</summary>
    Restricted,
}
