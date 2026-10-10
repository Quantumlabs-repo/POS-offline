using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

// Hook interfaces the shell reads. Phase 3 registers inert defaults (TryAdd); later phases replace them.

/// <summary>Shift indicator text for the top bar and Register header (Phase 8: "Shift open 08:02" / "No open shift"). Null hides it.</summary>
public interface IShiftStatusProvider
{
    LocalizedText? Current { get; }

    event EventHandler? Changed;
}

/// <summary>Last-backup indicator for the status bar end region (Phase 14). Null hides it.</summary>
public interface IBackupStatusProvider
{
    LocalizedText? Current { get; }

    event EventHandler? Changed;
}

/// <summary>
/// The Windows keyboard input language (Register header chip, DESIGN-SYSTEM §8.3). Desktop implements it over
/// <c>InputLanguageManager</c>; <see cref="Changed"/> may fire on any thread.
/// </summary>
public interface IInputLanguageMonitor
{
    /// <summary>Short tag for the chip ("EN", "AR"), or null when unknown.</summary>
    string? CurrentLanguageTag { get; }

    /// <summary>True when Windows has more than one input language installed (the chip is shown only then).</summary>
    bool HasMultipleLanguages { get; }

    event EventHandler? Changed;
}

/// <summary>Persists the signed-in user's language choice (Phase 4: <c>users.preferred_language</c>). The Phase 3 default does nothing.</summary>
public interface ILanguagePreferenceStore
{
    Task SaveAsync(string language, CancellationToken ct = default);
}

/// <summary>Ends the process (Desktop implements it over <c>Application.Shutdown</c>).</summary>
public interface IAppLifetime
{
    void Shutdown(int exitCode);
}

/// <summary>
/// Optional (Phase 18): relaunches the app in maintenance mode to apply pending migrations. When no implementation is
/// registered the migrations-pending screen offers no upgrade button.
/// </summary>
public interface IMaintenanceLauncher
{
    /// <summary>Starts the upgrade; returns false when it could not be started.</summary>
    Task<bool> LaunchDatabaseUpgradeAsync(CancellationToken ct = default);
}

internal sealed class NoShiftStatusProvider : IShiftStatusProvider
{
    public LocalizedText? Current => null;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}

internal sealed class NoBackupStatusProvider : IBackupStatusProvider
{
    public LocalizedText? Current => null;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}

internal sealed class NoLanguagePreferenceStore : ILanguagePreferenceStore
{
    public Task SaveAsync(string language, CancellationToken ct = default) => Task.CompletedTask;
}

internal sealed class NoInputLanguageMonitor : IInputLanguageMonitor
{
    public string? CurrentLanguageTag => null;

    public bool HasMultipleLanguages => false;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}
