namespace YourPOS.Domain.Common;

/// <summary>Scale checks for fixed-precision values (numeric(19,4) money, numeric(18,3) quantities).</summary>
internal static class DecimalScale
{
    /// <summary>True when <paramref name="value"/> has no significant digits beyond <paramref name="decimals"/> places.</summary>
    public static bool FitsScale(decimal value, int decimals) => decimal.Round(value, decimals) == value;
}
