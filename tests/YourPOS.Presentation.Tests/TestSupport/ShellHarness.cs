using Microsoft.Extensions.Time.Testing;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.Shell;

namespace YourPOS.Presentation.Tests.TestSupport;

/// <summary>A stateful page used to prove the language switch and navigation keep ViewModel state.</summary>
internal sealed class CounterPage(List<string> log) : INavigationAware, IDisposable, IHasBreadcrumb
{
    public int Count { get; set; }

    public bool Veto { get; set; }

    public object? Parameter { get; private set; }

    public string? BreadcrumbDetail => "Detail";

    public Task<bool> OnNavigatingFromAsync(CancellationToken ct)
    {
        log.Add("Counter.NavigatingFrom");
        return Task.FromResult(!Veto);
    }

    public void OnNavigatedFrom() => log.Add("Counter.NavigatedFrom");

    public Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        Parameter = parameter;
        log.Add("Counter.NavigatedTo");
        return Task.CompletedTask;
    }

    public void Dispose() => log.Add("Counter.Disposed");
}

internal sealed class OtherPage(List<string> log) : INavigationAware
{
    public Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        log.Add("Other.NavigatedTo");
        return Task.CompletedTask;
    }
}

internal sealed class RegisterPage;

internal sealed class AdminPage;

internal sealed class DashboardPage;

internal sealed class DebugPage;

/// <summary>Real Presentation services wired by hand over fakes, so shell tests exercise the actual collaboration.</summary>
internal sealed class ShellHarness : IDisposable
{
    public ShellHarness(params NavigationDestination[] destinations)
    {
        Time = TestTime.Create();
        Hardware = new StubProfile(HardwareCapability.Disabled, HardwareCapability.Disabled);
        License = new FakeLicenseState(FakeLicenseState.Snapshot(LicenseMode.Full));
        Localization = new LocalizationService(Strings, TestLog.For<LocalizationService>());
        Destinations = destinations.Length > 0 ? [.. destinations] : DefaultDestinations();

        Provider
            .Add(() => new CounterPage(Log))
            .Add(() => new OtherPage(Log))
            .Add(() => new RegisterPage())
            .Add(() => new AdminPage())
            .Add(() => new DashboardPage())
            .Add(() => new DebugPage());

        Navigation = new NavigationService(Provider, Destinations, Session, TestLog.For<NavigationService>());
        Status = new StatusMessageService(Time);
        DialogHost = new DialogHostViewModel();
        Dialogs = new DialogService(DialogHost);
        Database = new DatabaseStatusMonitor(Dispatcher, Time, Status, TestLog.For<DatabaseStatusMonitor>());
        Display = new YourPOS.Presentation.Formatting.DisplaySettingsService(Dispatcher, TestLog.For<YourPOS.Presentation.Formatting.DisplaySettingsService>());
        Languages = new LanguageSwitcher(Localization, DialogHost, Preferences, TestLog.For<LanguageSwitcher>());
    }

    public List<string> Log { get; } = [];

    public FakeTimeProvider Time { get; }

    public DictionaryStringTable Strings { get; } = new DictionaryStringTable()
        .Add("Status.Hello", "Hello", "مرحبًا")
        .Add("Hardware.Notice.ReceiptPrinter.DeviceNotResponding", "Printer not responding", "الطابعة لا تستجيب")
        .Add("Hardware.Notice.CashDrawer.DrawerRequiresPrinter", "Drawer needs printer", "الدرج يحتاج طابعة")
        .Add("Hardware.Notice.ReceiptPrinter.InvalidSettings", "Printer config invalid, fix in Settings → Hardware", "إعدادات الطابعة غير صالحة");

    public ImmediateUiThread Ui { get; } = new();

    public UserSessionContext Session { get; } = new();

    public TestServiceProvider Provider { get; } = new();

    public FakeDispatcher Dispatcher { get; } = new();

    public StubProfile Hardware { get; }

    public FakeLicenseState License { get; }

    public LocalizationService Localization { get; }

    public IReadOnlyList<NavigationDestination> Destinations { get; }

    public NavigationService Navigation { get; }

    public StatusMessageService Status { get; }

    public DialogHostViewModel DialogHost { get; }

    public DialogService Dialogs { get; }

    public DatabaseStatusMonitor Database { get; }

    public YourPOS.Presentation.Formatting.DisplaySettingsService Display { get; }

    public RecordingPreferenceStore Preferences { get; } = new();

    public LanguageSwitcher Languages { get; }

    public static NavigationDestination Dest<T>(
        string id,
        string? permission = null,
        NavigationGroup group = NavigationGroup.Operations,
        int order = 0,
        ShellMode mode = ShellMode.BackOffice,
        bool debugOnly = false)
        where T : class
        => new(id, "Nav." + id, "Box", permission, group, order, typeof(T), mode, debugOnly);

    public static NavigationDestination[] DefaultDestinations() =>
    [
        Dest<CounterPage>("counter", null, NavigationGroup.Operations, 10),
        Dest<OtherPage>("other", PermissionCodes.ProductsView, NavigationGroup.Operations, 20),
        Dest<AdminPage>("admin", PermissionCodes.SettingsDeviceManage, NavigationGroup.Administration, 10),
    ];

    public void SignIn(params string[] permissions)
    {
        if (Session.Session is not null)
        {
            Session.EndSession();
        }

        Session.BeginSession(Guid.CreateVersion7(), Guid.CreateVersion7(), "cashier", permissions);
    }

    public NavigationRailViewModel CreateRail() => new(Navigation, Session, Ui, Nop<NavigationRailViewModel>());

    public ShellViewModel CreateShell()
    {
        var shortcuts = new ShortcutCatalog(ShortcutCatalog.GlobalEntries, Hardware);
        var rail = CreateRail();
        var topBar = new TopBarViewModel(Display, Navigation, License, new NoShift(), Session, Localization, Languages, DialogHost, Ui, Time);
        var header = new RegisterHeaderViewModel(Display, License, new NoShift(), Session, new FakeInputLanguage(), Localization, Languages, DialogHost, Ui, Time);
        var banner = new LicenseBannerViewModel(License, Navigation, Session, Ui, Time);
        var statusBar = new StatusBarViewModel(Status, Hardware, Database, new NoBackup(), Session, Navigation, Ui);
        return new ShellViewModel(Navigation, Session, rail, topBar, header, banner, statusBar, DialogHost, Dialogs, shortcuts, Languages, Ui, Nop<ShellViewModel>());
    }

    public void Dispose()
    {
        Navigation.Dispose();
        Status.Dispose();
        Database.Dispose();
    }

    private static Microsoft.Extensions.Logging.Abstractions.NullLogger<T> Nop<T>() => Microsoft.Extensions.Logging.Abstractions.NullLogger<T>.Instance;

    internal sealed class RecordingPreferenceStore : ILanguagePreferenceStore
    {
        public List<string> Saved { get; } = [];

        public Task SaveAsync(string language, CancellationToken ct = default)
        {
            Saved.Add(language);
            return Task.CompletedTask;
        }
    }

    internal sealed class NoShift : IShiftStatusProvider
    {
        public LocalizedText? Current => null;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    internal sealed class NoBackup : IBackupStatusProvider
    {
        public LocalizedText? Current => null;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    internal sealed class FakeInputLanguage : IInputLanguageMonitor
    {
        public string? CurrentLanguageTag => "EN";

        public bool HasMultipleLanguages => true;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }
}
