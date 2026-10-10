namespace YourPOS.Presentation.Startup;

/// <summary>Where the startup sequence is (ARCHITECTURE §11.1). The first three blocking stages are full-window states with no shell chrome.</summary>
public enum StartupStage
{
    /// <summary>Splash: app name and a thin indeterminate progress bar (the only spinner-like element, DESIGN-SYSTEM §11).</summary>
    Splash,

    CheckingDatabase,

    /// <summary>PostgreSQL does not answer: automatic retry every 5 s with a visible countdown (DESIGN-SYSTEM §8.6).</summary>
    DatabaseUnavailable,

    /// <summary>The database lacks migrations: blocking, no auto-migrate (D16).</summary>
    MigrationsPending,

    /// <summary>Reachable but unusable: invalid configuration, role, locale, or a newer schema than this app.</summary>
    ConfigurationProblem,

    LoadingSettings,

    CheckingLicense,

    /// <summary>A gate (first-run wizard, login) is showing its screen.</summary>
    Gate,

    Completed,
}
