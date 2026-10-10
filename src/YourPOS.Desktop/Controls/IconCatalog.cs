namespace YourPOS.Desktop.Controls;

/// <summary>
/// Facts about the icon catalog (Themes/Tokens/Icons.xaml) that a Geometry resource cannot carry
/// (DESIGN-SYSTEM §6, §13.4).
/// </summary>
public static class IconCatalog
{
    /// <summary>Resource-key prefix of every icon geometry: <c>Icon.&lt;Kind&gt;[.&lt;size&gt;]</c>.</summary>
    public const string KeyPrefix = "Icon.";

    /// <summary>
    /// Directional icons: they mirror under RightToLeft (chevrons, back/forward and undo arrows, sign-out, cart).
    /// Every other icon (barcode, printer, check mark, warning, lock, search...) never mirrors. Declared once here,
    /// per icon, not per use.
    /// </summary>
    public static IReadOnlySet<string> Directional { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "ChevronLeft", "ChevronRight", "ArrowUndo", "ArrowCounterclockwise", "SignOut", "Cart",
    };

    public static bool MirrorsInRightToLeft(string? kind) => kind is not null && Directional.Contains(kind);

    /// <summary>
    /// Candidate resource keys for <paramref name="kind"/> drawn at <paramref name="size"/>: the exact size variant
    /// first (§6: never scale a 24 drawing down to 16), then the default 20 px drawing.
    /// </summary>
    public static IEnumerable<string> CandidateKeys(string kind, double size)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        var rounded = (int)Math.Round(size);
        if (rounded != 20)
        {
            yield return KeyPrefix + kind + "." + rounded.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        yield return KeyPrefix + kind;
    }
}
