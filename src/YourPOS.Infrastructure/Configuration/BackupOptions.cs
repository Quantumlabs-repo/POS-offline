using System.Globalization;
using Microsoft.Extensions.Options;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Machine-local backup settings (BACKUP-RESTORE.md §3, §4, §9). Phase 14 implements the engine; Phase 1 only binds and
/// validates the shape so the machine file can carry it.
/// </summary>
public sealed class BackupOptions
{
    public const string SectionName = "Backup";

    /// <summary>Primary folder. Null means <c>%ProgramData%\YourPOS\backups</c> (<see cref="YourPosPaths.BackupsDirectory"/>).</summary>
    public string? Folder { get; set; }

    /// <summary>Optional secondary copy: a local fixed/removable drive path or a UNC path (mapped drives are rejected at save, Phase 14).</summary>
    public string? SecondaryFolder { get; set; }

    /// <summary>Local time of the daily scheduled backup, <c>HH:mm</c>.</summary>
    public string DailyAt { get; set; } = "23:00";

    /// <summary>Back up automatically after a cash session is closed.</summary>
    public bool BackupOnSessionClose { get; set; } = true;

    /// <summary>Warn when the last validated backup is older than this.</summary>
    public int StaleWarningDays { get; set; } = 2;

    /// <summary>Remind the Owner when the last test restore is older than this.</summary>
    public int TestRestoreReminderDays { get; set; } = 30;

    public BackupRetentionOptions Retention { get; set; } = new();
}

/// <summary>Retention policy (BACKUP-RESTORE.md §4). Manual backups are never auto-deleted.</summary>
public sealed class BackupRetentionOptions
{
    public int KeepRecentAutomatic { get; set; } = 14;

    public int KeepMonthly { get; set; } = 12;

    public int KeepPreUpgrade { get; set; } = 5;

    public int KeepPreRestore { get; set; } = 5;
}

internal sealed class BackupOptionsValidator : IValidateOptions<BackupOptions>
{
    public ValidateOptionsResult Validate(string? name, BackupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        const string s = BackupOptions.SectionName;

        if (options.Folder is not null && !PathRules.IsAbsolute(options.Folder))
        {
            failures.Add(OptionsFailure.For($"{s}:Folder", "must be an absolute path."));
        }

        if (options.SecondaryFolder is not null && !PathRules.IsAbsolute(options.SecondaryFolder))
        {
            failures.Add(OptionsFailure.For($"{s}:SecondaryFolder", "must be an absolute local or UNC path."));
        }

        if (!TimeOnly.TryParseExact(options.DailyAt, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            failures.Add(OptionsFailure.For($"{s}:DailyAt", "must be a time in HH:mm format."));
        }

        if (options.StaleWarningDays is < 1 or > 365)
        {
            failures.Add(OptionsFailure.For($"{s}:StaleWarningDays", "must be between 1 and 365."));
        }

        if (options.TestRestoreReminderDays is < 1 or > 365)
        {
            failures.Add(OptionsFailure.For($"{s}:TestRestoreReminderDays", "must be between 1 and 365."));
        }

        var r = options.Retention;
        if (r is null)
        {
            failures.Add(OptionsFailure.For($"{s}:Retention", "is required."));
        }
        else
        {
            // The engine never leaves fewer than 3 valid backups (BACKUP-RESTORE.md §4), so the automatic count starts at 3.
            AddRange(failures, $"{s}:Retention:KeepRecentAutomatic", r.KeepRecentAutomatic, 3, 365);
            AddRange(failures, $"{s}:Retention:KeepMonthly", r.KeepMonthly, 0, 120);
            AddRange(failures, $"{s}:Retention:KeepPreUpgrade", r.KeepPreUpgrade, 1, 100);
            AddRange(failures, $"{s}:Retention:KeepPreRestore", r.KeepPreRestore, 1, 100);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void AddRange(List<string> failures, string key, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            failures.Add(OptionsFailure.For(key, $"must be between {min} and {max}."));
        }
    }
}
