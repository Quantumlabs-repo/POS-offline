using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Authorization;
using YourPOS.Application.Security;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>One persistent indicator at the end of the status bar: a 16 px icon plus short text (DESIGN-SYSTEM §7.9).</summary>
public sealed record StatusIndicator(string Id, string IconKind, LocalizedText Text, BadgeTone Tone);

/// <summary>
/// The 28 DIP status bar (DESIGN-SYSTEM §7.9, §8.2): the message region (<see cref="Message"/>) at the start edge and
/// persistent indicators at the end edge. Indicators exist only when they carry information: database only when
/// unavailable; printer only when the receipt printer is enabled and Ready/Unavailable; the drawer never has an idle
/// indicator; backup age through <see cref="IBackupStatusProvider"/>. Devices that need attention also set a persistent
/// status <i>condition</i> with the <c>Hardware.Notice.*</c> text (U15), carrying the "Settings → Hardware" action only
/// when the session holds <c>settings.device.manage</c> and a hardware-settings page is registered, or the line "Ask a
/// manager to check Settings → Hardware." for a user without that permission.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject, IDisposable
{
    internal const string HardwareConditionPrefix = "hardware.";

    private readonly IStatusMessageService _status;
    private readonly IHardwareProfile _hardware;
    private readonly IDatabaseStatus _database;
    private readonly IBackupStatusProvider _backup;
    private readonly UserSessionContext _session;
    private readonly INavigationService _navigation;
    private readonly IUiThread _ui;

    public StatusBarViewModel(
        IStatusMessageService status,
        IHardwareProfile hardware,
        IDatabaseStatus database,
        IBackupStatusProvider backup,
        UserSessionContext session,
        INavigationService navigation,
        IUiThread ui)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(hardware);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(ui);
        _status = status;
        _hardware = hardware;
        _database = database;
        _backup = backup;
        _session = session;
        _navigation = navigation;
        _ui = ui;

        _status.PropertyChanged += OnStatusChanged;
        _hardware.Changed += OnHardwareChanged;
        _database.Changed += OnDatabaseChanged;
        _backup.Changed += OnBackupChanged;
        _session.SessionChanged += OnSessionChanged;
        RefreshHardware();
        RefreshMessage();
        RefreshIndicators();
    }

    /// <summary>The message to show, or null when the region is empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage), nameof(HasAction), nameof(HasKeyHint))]
    private StatusMessage? _message;

    /// <summary>True when the live region must interrupt (an error), otherwise polite.</summary>
    [ObservableProperty]
    private bool _isAssertive;

    public bool HasMessage => Message is not null;

    public bool HasAction => Message?.Action is not null;

    public bool HasKeyHint => !string.IsNullOrEmpty(Message?.KeyHint);

    /// <summary>Indicators in display order (start to end): backup, printer, database.</summary>
    [ObservableProperty]
    private IReadOnlyList<StatusIndicator> _indicators = [];

    public void Dispose()
    {
        _status.PropertyChanged -= OnStatusChanged;
        _hardware.Changed -= OnHardwareChanged;
        _database.Changed -= OnDatabaseChanged;
        _backup.Changed -= OnBackupChanged;
        _session.SessionChanged -= OnSessionChanged;
    }

    /// <summary>Runs the message's action (for example "Retry print"), then leaves the message to its own lifetime rules.</summary>
    [RelayCommand(CanExecute = nameof(HasAction))]
    private async Task RunActionAsync()
    {
        if (Message?.Action is { } action)
        {
            await action.Execute();
        }
    }

    /// <summary>Dismisses a transient message (a persistent condition stays until its cause is resolved).</summary>
    [RelayCommand]
    private void DismissMessage() => _status.Dismiss();

    private void RefreshMessage()
    {
        Message = _status.Current;
        IsAssertive = _status.IsAssertive;
        RunActionCommand.NotifyCanExecuteChanged();
    }

    private void RefreshIndicators()
    {
        var list = new List<StatusIndicator>(3);
        if (_backup.Current is { } backup)
        {
            list.Add(new StatusIndicator("backup", "Save", backup, BadgeTone.Neutral));
        }

        switch (_hardware.ReceiptPrinter.State)
        {
            case HardwareCapabilityState.Ready:
                list.Add(new StatusIndicator("printer", "Printer", LocalizedText.Of("Status.Printer.Ready"), BadgeTone.Neutral));
                break;
            case HardwareCapabilityState.Unavailable:
                list.Add(new StatusIndicator("printer", "Printer", LocalizedText.Of("Status.Printer.Offline"), BadgeTone.Warning));
                break;
            default:
                // Disabled: no trace (U10). ConfigurationError: the persistent warning message carries it, no indicator.
                break;
        }

        if (!_database.IsAvailable)
        {
            list.Add(new StatusIndicator("database", "Database", LocalizedText.Of("Status.Database.Unavailable"), BadgeTone.Danger));
        }

        Indicators = list;
    }

    /// <summary>Sets or clears the persistent condition of each optional device from its effective state (U15).</summary>
    private void RefreshHardware()
    {
        var manager = _session.Has(PermissionCodes.SettingsDeviceManage);
        var settingsPage = _navigation.Destinations.FirstOrDefault(destination => destination.Id == WellKnownDestinations.HardwareSettings);
        foreach (var (device, capability) in new[]
        {
            (HardwareDevice.ReceiptPrinter, _hardware.ReceiptPrinter),
            (HardwareDevice.CashDrawer, _hardware.CashDrawer),
        })
        {
            var key = HardwareConditionPrefix + device;
            if (!capability.NeedsAttention)
            {
                _status.ClearCondition(key);
                continue;
            }

            var notice = LocalizedText.Of(HardwareNotices.KeyFor(device, capability.Issue));
            if (manager && settingsPage is not null && _navigation.IsPermitted(settingsPage))
            {
                _status.SetCondition(key, new StatusMessage(
                    notice,
                    StatusSeverity.Warning,
                    new StatusAction(LocalizedText.Of("Hardware.Notice.Action.OpenSettings"), () => _navigation.NavigateToAsync(settingsPage))));
            }
            else if (manager)
            {
                _status.SetCondition(key, new StatusMessage(notice, StatusSeverity.Warning));
            }
            else if (NoticeNamesHardwareSettings(device, capability.Issue))
            {
                // The notice already says "corrected in Settings → Hardware": do not repeat it.
                _status.SetCondition(key, new StatusMessage(notice, StatusSeverity.Warning));
            }
            else
            {
                _status.SetCondition(key, new StatusMessage(
                    new LocalizedText("Hardware.Notice.AskManager", new Dictionary<string, object> { ["notice"] = notice }),
                    StatusSeverity.Warning));
            }
        }
    }

    /// <summary>Notices whose own text already points at Settings → Hardware (kept in step with Strings.resx by a test).</summary>
    internal static bool NoticeNamesHardwareSettings(HardwareDevice device, HardwareIssue issue)
        => (device, issue) is (HardwareDevice.ReceiptPrinter, HardwareIssue.InvalidSettings)
            or (HardwareDevice.ReceiptPrinter, HardwareIssue.SettingsFileUnreadable)
            or (HardwareDevice.CashDrawer, HardwareIssue.SettingsFileUnreadable);

    private void OnStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => _ui.Post(RefreshMessage);

    private void OnHardwareChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        RefreshHardware();
        RefreshIndicators();
    });

    private void OnDatabaseChanged(object? sender, EventArgs e) => _ui.Post(RefreshIndicators);

    private void OnBackupChanged(object? sender, EventArgs e) => _ui.Post(RefreshIndicators);

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(RefreshHardware);
}
