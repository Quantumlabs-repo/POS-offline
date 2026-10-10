using System.Globalization;
using System.Resources;
using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// <see cref="IStringTable"/> over <c>Resources/Strings.resx</c> (neutral English) and <c>Strings.ar.resx</c> (satellite
/// assembly), read through a <see cref="ResourceManager"/> with an explicit culture so lookups never depend on the
/// calling thread's culture (P3-D1). A missing resource set is treated as a missing key; the localization service
/// shows the <c>[Key]</c> marker and logs it once.
/// </summary>
public sealed class ResxStringTable : IStringTable
{
    private const string ResourceBaseName = "YourPOS.Desktop.Resources.Strings";

    private static readonly ResourceManager _resources = new(ResourceBaseName, typeof(ResxStringTable).Assembly);

    public string? Find(string key, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        try
        {
            return _resources.GetString(key, culture);
        }
        catch (MissingManifestResourceException)
        {
            return null;
        }
    }
}
