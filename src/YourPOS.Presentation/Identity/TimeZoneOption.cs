namespace YourPOS.Presentation.Identity;

/// <summary>A selectable store time zone: the IANA id that is stored (DATABASE.md §11) and the system's display name.</summary>
public sealed record TimeZoneOption(string Id, string DisplayName)
{
    /// <summary>
    /// The system time zones as IANA ids. On Windows the system ids are converted with
    /// <see cref="TimeZoneInfo.TryConvertWindowsIdToIanaId(string, out string?)"/>; zones that cannot be converted are skipped.
    /// </summary>
    public static IReadOnlyList<TimeZoneOption> LoadSystem()
    {
        var options = new Dictionary<string, TimeZoneOption>(StringComparer.Ordinal);
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
        {
            var id = ToIana(zone.Id);
            if (id is not null)
            {
                options.TryAdd(id, new TimeZoneOption(id, zone.DisplayName));
            }
        }

        return [.. options.Values.OrderBy(option => option.DisplayName, StringComparer.CurrentCulture)];
    }

    /// <summary>The IANA id of the PC's current time zone, or <see langword="null"/> when it has none.</summary>
    public static string? LocalIanaId() => ToIana(TimeZoneInfo.Local.Id);

    private static string? ToIana(string systemId)
    {
        if (systemId.Contains('/', StringComparison.Ordinal) || systemId is "UTC")
        {
            return systemId;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(systemId, out var iana) ? iana : null;
    }
}
