namespace YourPOS.Presentation.Localization;

/// <summary>
/// Keeps numbers, codes and Latin values in their own left-to-right run inside Arabic sentences (DESIGN-SYSTEM §13.5).
/// Uses Unicode isolates (LRI … PDI). If the Phase 3 render test shows WPF ignores isolates, switch
/// <see cref="Wrap"/> to the embedding fallback (LRE … PDF + LRM) here, in one place. Never written into stored data.
/// </summary>
public static class BidiIsolation
{
    public const char LeftToRightIsolate = '⁦';
    public const char PopDirectionalIsolate = '⁩';

    public static string Wrap(string value) => LeftToRightIsolate + value + PopDirectionalIsolate;
}

/// <summary>A text argument that must render as an isolated LTR run (codes, receipt numbers, SKUs, reference ids).</summary>
public readonly record struct LtrText(string Value)
{
    public override string ToString() => Value;
}
