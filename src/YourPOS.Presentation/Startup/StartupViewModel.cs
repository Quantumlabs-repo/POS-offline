using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Startup;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Startup;

/// <summary>
/// The startup sequence as a state machine (ARCHITECTURE §11.1, DESIGN-SYSTEM §8.6): splash → database check →
/// (database unavailable: auto-retry every 5 s with a visible countdown / migrations pending / configuration problem:
/// blocking, never auto-migrate) → display settings (the store default language is applied unless the user already chose
/// a language this session) → license read (no blocking: the banner and Register handle restricted modes) → the
/// registered <see cref="IStartupGate"/>s in order (Phase 4: first-run wizard, login) → <see cref="Completed"/>.
/// Time (countdown, retry) comes from <see cref="TimeProvider"/>. Never shows connection strings or exception text:
/// only the error category and the time of the last attempt.
/// </summary>
public sealed partial class StartupViewModel : ObservableObject, IStartupGateHost, IDisposable
{
    /// <summary>Seconds between automatic database re-checks.</summary>
    public const int RetrySeconds = 5;

    private readonly IDispatcher _dispatcher;
    private readonly DisplaySettingsService _display;
    private readonly ILocalizationService _localization;
    private readonly ILicenseState _license;
    private readonly IReadOnlyList<IStartupGate> _gates;
    private readonly IMaintenanceLauncher? _maintenance;
    private readonly IAppLifetime _lifetime;
    private readonly IUiThread _ui;
    private readonly TimeProvider _time;
    private readonly ILogger<StartupViewModel> _logger;
    private TaskCompletionSource? _retryNow;
    private Task? _run;
    private bool _languageChosen;
    private bool _applyingDefaultLanguage;
    private GateViewModel? _activeGate;

    public StartupViewModel(
        IDispatcher dispatcher,
        DisplaySettingsService display,
        ILocalizationService localization,
        ILicenseState license,
        IEnumerable<IStartupGate> gates,
        IAppLifetime lifetime,
        IUiThread ui,
        TimeProvider time,
        ILogger<StartupViewModel> logger,
        IMaintenanceLauncher? maintenance = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(license);
        ArgumentNullException.ThrowIfNull(gates);
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _display = display;
        _localization = localization;
        _license = license;
        _gates = [.. gates.OrderBy(gate => gate.Order)];
        _lifetime = lifetime;
        _ui = ui;
        _time = time;
        _logger = logger;
        _maintenance = maintenance;
        _localization.LanguageChanged += OnLanguageChanged;
        _statusText = LocalizedText.Of("Startup.Status.Starting");
    }

    /// <summary>Raised once when every step passed and the shell should open.</summary>
    public event EventHandler? Completed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBlocking))]
    private StartupStage _stage = StartupStage.Splash;

    /// <summary>Seconds until the next automatic retry (database unavailable).</summary>
    [ObservableProperty]
    private int _countdownSeconds;

    /// <summary>True while a database check is in flight (the Retry button shows its busy state).</summary>
    [ObservableProperty]
    private bool _isChecking;

    /// <summary>When the last database check ran (local time), as a rendered line; null before the first attempt.</summary>
    [ObservableProperty]
    private LocalizedText? _lastAttemptText;

    /// <summary>The failure category text for "Show details" (category and time only, never connection details).</summary>
    [ObservableProperty]
    private LocalizedText? _categoryText;

    /// <summary>For configuration problems: the failing check kinds as display text.</summary>
    [ObservableProperty]
    private IReadOnlyList<LocalizedText> _findings = [];

    [ObservableProperty]
    private bool _isDetailsVisible;

    /// <summary>The gate screen to render while <see cref="Stage"/> is <see cref="StartupStage.Gate"/>.</summary>
    [ObservableProperty]
    private GateViewModel? _currentGate;

    /// <summary>Heading of a blocking stage (unavailable, migrations pending, configuration problem); null elsewhere.</summary>
    [ObservableProperty]
    private LocalizedText? _title;

    /// <summary>Explanation of a blocking stage; null elsewhere.</summary>
    [ObservableProperty]
    private LocalizedText? _message;

    /// <summary>Second line of a blocking stage ("Ask the store owner to upgrade the database."); null when none.</summary>
    [ObservableProperty]
    private LocalizedText? _hint;

    /// <summary>The one-line progress label of the non-blocking stages ("Checking the database..."); null elsewhere.</summary>
    [ObservableProperty]
    private LocalizedText? _statusText;

    /// <summary>"Trying again in N seconds." while the database is unavailable (plural-aware); null elsewhere.</summary>
    [ObservableProperty]
    private LocalizedText? _countdownText;

    partial void OnStageChanged(StartupStage value)
    {
        (Title, Message, Hint, StatusText) = value switch
        {
            StartupStage.Splash => (null, null, null, LocalizedText.Of("Startup.Status.Starting")),
            StartupStage.CheckingDatabase => (null, null, null, LocalizedText.Of("Startup.Status.CheckingDatabase")),
            StartupStage.LoadingSettings => (null, null, null, LocalizedText.Of("Startup.Status.LoadingSettings")),
            StartupStage.CheckingLicense => (null, null, null, LocalizedText.Of("Startup.Status.CheckingLicense")),
            StartupStage.DatabaseUnavailable => (LocalizedText.Of("Startup.Database.Unavailable.Title"), LocalizedText.Of("Startup.Database.Unavailable.Message"), null, (LocalizedText?)null),
            StartupStage.MigrationsPending => (
                LocalizedText.Of("Startup.Migrations.Title"),
                LocalizedText.Of("Startup.Migrations.Message"),
                _maintenance is null ? LocalizedText.Of("Startup.Migrations.NoLauncher") : null,
                (LocalizedText?)null),
            StartupStage.ConfigurationProblem => (LocalizedText.Of("Startup.Problem.Title"), LocalizedText.Of("Startup.Problem.Message"), null, (LocalizedText?)null),
            _ => (null, null, null, (LocalizedText?)null),
        };

        CountdownText = value == StartupStage.DatabaseUnavailable ? LocalizedText.Plural("Startup.Database.Retry.Countdown", CountdownSeconds) : null;
    }

    partial void OnCountdownSecondsChanged(int value)
    {
        if (Stage == StartupStage.DatabaseUnavailable)
        {
            CountdownText = LocalizedText.Plural("Startup.Database.Retry.Countdown", value);
        }
    }

    /// <summary>True for the stages that need the user (unavailable, migrations pending, configuration problem).</summary>
    public bool IsBlocking => Stage is StartupStage.DatabaseUnavailable or StartupStage.MigrationsPending or StartupStage.ConfigurationProblem;

    /// <summary>The "Upgrade database" button exists only when a maintenance launcher is registered (Phase 18).</summary>
    public bool CanUpgradeDatabase => _maintenance is not null;

    /// <summary>Runs the whole sequence. A second call while running returns the same task.</summary>
    public Task RunAsync(CancellationToken ct = default) => _run ??= RunCoreAsync(ct);

    /// <summary>
    /// Runs the gates with <c>Order</c> at or above <paramref name="minimumOrder"/> again (after a sign out or a switch of
    /// user), then raises <see cref="Completed"/> so the shell is entered once more.
    /// </summary>
    public async Task RunGatesAsync(int minimumOrder, CancellationToken ct = default)
    {
        try
        {
            foreach (var gate in _gates.Where(gate => gate.Order >= minimumOrder))
            {
                await gate.RunAsync(this, ct);
            }

            Stage = StartupStage.Completed;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Shutdown while signing in: nothing to report.
        }
    }

    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _activeGate?.CancelGate();
    }

    public async Task<TResult?> ShowAsync<TResult>(GateViewModel<TResult> gate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gate);
        _activeGate = gate;
        Stage = StartupStage.Gate;
        CurrentGate = gate;
        using var registration = ct.Register(gate.CancelGate);
        try
        {
            return await gate.Result;
        }
        finally
        {
            CurrentGate = null;
            _activeGate = null;
        }
    }

    [RelayCommand]
    private void RetryNow() => _retryNow?.TrySetResult();

    [RelayCommand]
    private void ToggleDetails() => IsDetailsVisible = !IsDetailsVisible;

    [RelayCommand]
    private void CloseApplication() => _lifetime.Shutdown(0);

    [RelayCommand(CanExecute = nameof(CanUpgradeDatabase))]
    private async Task UpgradeDatabaseAsync()
    {
        if (_maintenance is null)
        {
            return;
        }

        if (await _maintenance.LaunchDatabaseUpgradeAsync())
        {
            _lifetime.Shutdown(0);
        }
    }

    private async Task RunCoreAsync(CancellationToken ct)
    {
        try
        {
            if (!await WaitForUsableDatabaseAsync(ct))
            {
                return;
            }

            Stage = StartupStage.LoadingSettings;
            await LoadDisplaySettingsAsync(ct);

            Stage = StartupStage.CheckingLicense;
            LogLicense(_license.Current.Mode);

            foreach (var gate in _gates)
            {
                await gate.RunAsync(this, ct);
            }

            Stage = StartupStage.Completed;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Shutdown while starting: nothing to report.
        }
    }

    /// <summary>Loops until the database is healthy; returns false when startup must stop at a blocking state.</summary>
    private async Task<bool> WaitForUsableDatabaseAsync(CancellationToken ct)
    {
        while (true)
        {
            IsChecking = true;
            if (Stage is not StartupStage.DatabaseUnavailable)
            {
                Stage = StartupStage.CheckingDatabase;
            }

            DatabaseHealthReport? report = null;
            ErrorCategory? failure = null;
            try
            {
                var result = await _dispatcher.QueryAsync(new CheckDatabaseHealthQuery(), ct);
                if (result.IsSuccess)
                {
                    report = result.Value;
                }
                else
                {
                    failure = result.Error!.Category;
                }
            }
            finally
            {
                IsChecking = false;
            }

            var now = _time.GetLocalNow();
            LastAttemptText = new LocalizedText("Startup.Database.LastAttempt", new Dictionary<string, object> { ["time"] = now });

            if (report is { Status: DatabaseHealthStatus.Healthy })
            {
                Stage = StartupStage.CheckingLicense;
                return true;
            }

            switch (report?.Status)
            {
                case DatabaseHealthStatus.MigrationsPending:
                    CategoryText = null;
                    Findings = [];
                    Stage = StartupStage.MigrationsPending;
                    UpgradeDatabaseCommand.NotifyCanExecuteChanged();
                    return false;

                case DatabaseHealthStatus.ConfigurationFailure or DatabaseHealthStatus.UnknownMigrationsApplied:
                    CategoryText = LocalizedText.ForEnum(ErrorCategory.ConfigurationFailure);
                    Findings = [.. report.Findings
                        .Where(finding => finding.Severity == DatabaseHealthSeverity.Failure)
                        .Select(finding => LocalizedText.ForEnum(finding.Check))];
                    Stage = StartupStage.ConfigurationProblem;
                    return false;

                default:
                    // Unavailable, or the query itself failed (treated like an unreachable database: retry).
                    CategoryText = LocalizedText.ForEnum(failure ?? ErrorCategory.DatabaseUnavailable);
                    Findings = [];
                    Stage = StartupStage.DatabaseUnavailable;
                    await WaitForRetryAsync(ct);
                    break;
            }
        }
    }

    private async Task WaitForRetryAsync(CancellationToken ct)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _retryNow = tcs;
        var remaining = RetrySeconds;
        CountdownSeconds = remaining;
        using var timer = _time.CreateTimer(
            _ =>
            {
                var left = Interlocked.Decrement(ref remaining);
                _ui.Post(() => CountdownSeconds = Math.Max(left, 0));
                if (left <= 0)
                {
                    tcs.TrySetResult();
                }
            },
            null,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1));
        using var registration = ct.Register(() => tcs.TrySetCanceled(ct));
        try
        {
            await tcs.Task;
        }
        finally
        {
            _retryNow = null;
        }
    }

    private async Task LoadDisplaySettingsAsync(CancellationToken ct)
    {
        await _display.ReloadAsync(ct);

        var preferred = SupportedLanguages.Normalize(_display.DefaultUiLanguage);
        if (_languageChosen || preferred is null || string.Equals(preferred, _localization.CurrentLanguage, StringComparison.Ordinal))
        {
            return;
        }

        _applyingDefaultLanguage = true;
        try
        {
            _localization.SetLanguage(preferred);
        }
        finally
        {
            _applyingDefaultLanguage = false;
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (!_applyingDefaultLanguage)
        {
            _languageChosen = true;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Startup: license mode {Mode} read.")]
    private partial void LogLicense(LicenseMode mode);
}
