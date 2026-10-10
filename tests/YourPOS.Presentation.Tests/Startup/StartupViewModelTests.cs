using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Settings;
using YourPOS.Application.Startup;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Tests.Errors;
using YourPOS.Presentation.Tests.TestSupport;


namespace YourPOS.Presentation.Tests.Startup;

public sealed class StartupViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ShellHarness _h = new();
    private readonly FakeAppLifetime _lifetime = new();
    private DatabaseHealthReport _report = ErrorPresenterTests.Report(DatabaseHealthStatus.Healthy);
    private DisplaySettingsDto _settings = DisplaySettingsDto.Neutral;

    public StartupViewModelTests()
    {
        _h.Dispatcher.OnQuery<CheckDatabaseHealthQuery, DatabaseHealthReport>(_ => Result.Success(_report));
        _h.Dispatcher.OnQuery<GetDisplaySettingsQuery, DisplaySettingsDto>(_ => Result.Success(_settings));
    }

    private StartupViewModel Create(IMaintenanceLauncher? launcher = null, params IStartupGate[] gates)
        => new(_h.Dispatcher, _h.Display, _h.Localization, _h.License, gates, _lifetime, _h.Ui, _h.Time, TestLog.For<StartupViewModel>(), launcher);

    [Fact]
    public async Task Healthy_LoadsSettings_ThenCompletes()
    {
        _settings = new DisplaySettingsDto("Store", "en", CurrencyDisplayDto.Neutral);
        using var vm = Create();
        var completed = 0;
        vm.Completed += (_, _) => completed++;

        await vm.RunAsync(Ct);

        vm.Stage.ShouldBe(StartupStage.Completed);
        completed.ShouldBe(1);
        _h.Display.StoreName.ShouldBe("Store");
        _h.Dispatcher.Queries.Select(q => q.GetType()).ShouldBe([typeof(CheckDatabaseHealthQuery), typeof(GetDisplaySettingsQuery)]);
    }

    [Fact]
    public async Task StoreDefaultLanguage_IsAppliedBeforeTheShell()
    {
        _settings = new DisplaySettingsDto("Store", "ar", CurrencyDisplayDto.Neutral);
        using var vm = Create();

        await vm.RunAsync(Ct);

        _h.Localization.CurrentLanguage.ShouldBe("ar");
        _h.Localization.IsRightToLeft.ShouldBeTrue();
    }

    [Fact]
    public async Task ALanguageChosenDuringStartup_IsNotOverriddenByTheStoreDefault()
    {
        _settings = new DisplaySettingsDto("Store", "ar", CurrencyDisplayDto.Neutral);
        using var vm = Create();
        _h.Localization.SetLanguage("ar");
        _h.Localization.SetLanguage("en");

        await vm.RunAsync(Ct);

        _h.Localization.CurrentLanguage.ShouldBe("en");
    }

    [Fact]
    public async Task Gates_RunInOrder_AndTheirScreenIsShownInTheStartupRegion()
    {
        var order = new List<string>();
        var login = new RecordingGate(StartupGateOrder.Login, "login", order);
        var firstRun = new RecordingGate(StartupGateOrder.FirstRun, "first-run", order);
        using var vm = Create(null, login, firstRun);

        await vm.RunAsync(Ct);

        order.ShouldBe(["first-run:start", "first-run:screen", "login:start", "login:screen"]);
        vm.Stage.ShouldBe(StartupStage.Completed);
        vm.CurrentGate.ShouldBeNull();
    }

    [Fact]
    public async Task AGateScreen_IsCurrentWhileItWaits()
    {
        var gate = new BlockingGate();
        using var vm = Create(null, gate);

        var run = vm.RunAsync(Ct);
        await gate.Shown.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        vm.Stage.ShouldBe(StartupStage.Gate);
        vm.CurrentGate.ShouldBeSameAs(gate.Screen);
        gate.Screen.Finish();
        await run;
        vm.Stage.ShouldBe(StartupStage.Completed);
    }

    [Fact]
    public async Task DatabaseUnavailable_CountsDown_RetriesAutomatically_AndRecovers()
    {
        _report = ErrorPresenterTests.Report(DatabaseHealthStatus.Unavailable);
        using var vm = Create();

        var run = vm.RunAsync(Ct);
        vm.Stage.ShouldBe(StartupStage.DatabaseUnavailable);
        vm.IsBlocking.ShouldBeTrue();
        vm.CountdownSeconds.ShouldBe(5);
        vm.Title!.Key.ShouldBe("Startup.Database.Unavailable.Title");
        vm.LastAttemptText!.Key.ShouldBe("Startup.Database.LastAttempt");
        vm.CategoryText!.Key.ShouldBe("Enum.ErrorCategory.DatabaseUnavailable");
        vm.CountdownText!.PluralCount.ShouldBe(5);

        _h.Time.Advance(TimeSpan.FromSeconds(2));
        vm.CountdownSeconds.ShouldBe(3);
        _report = ErrorPresenterTests.Report(DatabaseHealthStatus.Healthy);
        _h.Time.Advance(TimeSpan.FromSeconds(3));
        await run.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        vm.Stage.ShouldBe(StartupStage.Completed);
        _h.Dispatcher.Queries.OfType<CheckDatabaseHealthQuery>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task RetryNow_ChecksAgainWithoutWaitingForTheCountdown()
    {
        _report = ErrorPresenterTests.Report(DatabaseHealthStatus.Unavailable);
        using var vm = Create();
        var run = vm.RunAsync(Ct);

        _report = ErrorPresenterTests.Report(DatabaseHealthStatus.Healthy);
        vm.RetryNowCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        vm.Stage.ShouldBe(StartupStage.Completed);
    }

    [Fact]
    public async Task QueryFailure_IsTreatedLikeAnUnreachableDatabase()
    {
        _h.Dispatcher.OnQuery<CheckDatabaseHealthQuery, DatabaseHealthReport>(_ => Result.Failure<DatabaseHealthReport>(Error.Create(ErrorCategory.Unexpected, "X")));
        using var vm = Create();

        var run = vm.RunAsync(Ct);

        vm.Stage.ShouldBe(StartupStage.DatabaseUnavailable);
        vm.CategoryText!.Key.ShouldBe("Enum.ErrorCategory.Unexpected");
        run.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task MigrationsPending_BlocksWithoutALauncher_AndOffersOnlyClose()
    {
        _report = new DatabaseHealthReport(DatabaseHealthStatus.MigrationsPending, [], ["20260101_X"], []);
        using var vm = Create();

        await vm.RunAsync(Ct);

        vm.Stage.ShouldBe(StartupStage.MigrationsPending);
        vm.CanUpgradeDatabase.ShouldBeFalse();
        vm.UpgradeDatabaseCommand.CanExecute(null).ShouldBeFalse();
        vm.Hint!.Key.ShouldBe("Startup.Migrations.NoLauncher");
        _h.Dispatcher.Queries.OfType<GetDisplaySettingsQuery>().ShouldBeEmpty();

        vm.CloseApplicationCommand.Execute(null);
        _lifetime.ShutdownCodes.ShouldBe([0]);
    }

    [Fact]
    public async Task MigrationsPending_WithALauncher_OffersTheUpgradeAndClosesWhenItStarts()
    {
        _report = new DatabaseHealthReport(DatabaseHealthStatus.MigrationsPending, [], ["20260101_X"], []);
        var launcher = new FakeLauncher();
        using var vm = Create(launcher);

        await vm.RunAsync(Ct);
        vm.CanUpgradeDatabase.ShouldBeTrue();
        vm.Hint.ShouldBeNull();
        await vm.UpgradeDatabaseCommand.ExecuteAsync(null);

        launcher.Launched.ShouldBe(1);
        _lifetime.ShutdownCodes.ShouldBe([0]);
    }

    [Theory]
    [InlineData(DatabaseHealthStatus.ConfigurationFailure)]
    [InlineData(DatabaseHealthStatus.UnknownMigrationsApplied)]
    public async Task ConfigurationProblems_BlockAndListOnlyTheFailingChecks(DatabaseHealthStatus status)
    {
        _report = ErrorPresenterTests.Report(
            status,
            new DatabaseHealthFinding(DatabaseHealthCheckKind.Collation, DatabaseHealthSeverity.Failure),
            new DatabaseHealthFinding(DatabaseHealthCheckKind.TrigramExtension, DatabaseHealthSeverity.Warning));
        using var vm = Create();

        await vm.RunAsync(Ct);

        vm.Stage.ShouldBe(StartupStage.ConfigurationProblem);
        vm.Findings.Select(f => f.Key).ShouldBe(["Enum.DatabaseHealthCheckKind.Collation"]);
        vm.CategoryText!.Key.ShouldBe("Enum.ErrorCategory.ConfigurationFailure");
        vm.ToggleDetailsCommand.Execute(null);
        vm.IsDetailsVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task RunAsync_CalledTwice_ReturnsTheSameRun()
    {
        using var vm = Create();

        var first = vm.RunAsync(Ct);
        var second = vm.RunAsync(Ct);

        second.ShouldBeSameAs(first);
        await first;
    }

    private sealed class RecordingGate(int order, string name, List<string> log) : IStartupGate
    {
        public int Order => order;

        public async Task RunAsync(IStartupGateHost host, CancellationToken ct)
        {
            log.Add(name + ":start");
            var screen = new Screen();
            screen.Finish();
            await host.ShowAsync(screen, ct);
            log.Add(name + ":screen");
        }
    }

    private sealed class BlockingGate : IStartupGate
    {
        public int Order => StartupGateOrder.Login;

        public Screen Screen { get; } = new();

        public TaskCompletionSource Shown { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunAsync(IStartupGateHost host, CancellationToken ct)
        {
            var show = host.ShowAsync(Screen, ct);
            Shown.TrySetResult();
            await show;
        }
    }

    private sealed class Screen : GateViewModel<bool>
    {
        public void Finish() => Complete(true);
    }

    private sealed class FakeLauncher : IMaintenanceLauncher
    {
        public int Launched { get; private set; }

        public Task<bool> LaunchDatabaseUpgradeAsync(CancellationToken ct = default)
        {
            Launched++;
            return Task.FromResult(true);
        }
    }
}
