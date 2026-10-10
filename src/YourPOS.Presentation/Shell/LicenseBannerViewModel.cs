using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Security;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>Banner colors (DESIGN-SYSTEM §5.2 license table).</summary>
public enum LicenseBannerSeverity
{
    /// <summary>Approaching expiry: subtle warning, dismissible once per local day.</summary>
    Warning,

    /// <summary>Expired, selling continues: warning fill, not dismissible.</summary>
    Grace,

    /// <summary>Restricted or invalid (including suspected clock rollback): restricted fill, not dismissible.</summary>
    Restricted,
}

/// <summary>
/// The shell license banner (DESIGN-SYSTEM §8.4). Full: none. Warning: subtle, dismissible per local day (in memory:
/// it returns on the next day and after a restart). Grace: warning fill. Restricted/Invalid: restricted fill with a
/// reason-specific plain-language sentence (ClockRollback gets the "system clock looks wrong" copy). The action
/// ("Renew license" or "Open license screen") appears only when a <c>license</c> destination is registered and permitted
/// (Phase 15); never more than one banner.
/// </summary>
public sealed partial class LicenseBannerViewModel : ObservableObject, IDisposable
{
    private readonly ILicenseState _license;
    private readonly INavigationService _navigation;
    private readonly UserSessionContext _session;
    private readonly IUiThread _ui;
    private readonly TimeProvider _time;
    private DateOnly? _dismissedOn;

    public LicenseBannerViewModel(
        ILicenseState license,
        INavigationService navigation,
        UserSessionContext session,
        IUiThread ui,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(license);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _license = license;
        _navigation = navigation;
        _session = session;
        _ui = ui;
        _time = time;
        _license.Changed += OnLicenseChanged;
        _session.SessionChanged += OnSessionChanged;
        Refresh(_license.Current);
    }

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private LicenseBannerSeverity _severity;

    [ObservableProperty]
    private LocalizedText? _message;

    /// <summary>The action button label, or null when no license page can be opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction))]
    private LocalizedText? _actionLabel;

    [ObservableProperty]
    private bool _isDismissible;

    public bool HasAction => ActionLabel is not null;

    public void Dispose()
    {
        _license.Changed -= OnLicenseChanged;
        _session.SessionChanged -= OnSessionChanged;
    }

    /// <summary>Hides a Warning banner for the rest of the local day. Other severities are not dismissible.</summary>
    [RelayCommand]
    private void Dismiss()
    {
        if (!IsDismissible)
        {
            return;
        }

        _dismissedOn = Today();
        IsVisible = false;
    }

    [RelayCommand(CanExecute = nameof(HasAction))]
    private async Task OpenLicenseAsync()
    {
        if (FindLicenseDestination() is { } destination)
        {
            await _navigation.NavigateToAsync(destination);
        }
    }

    /// <summary>Re-evaluates the banner for <paramref name="snapshot"/> (also called on session changes).</summary>
    public void Refresh(LicenseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var now = _time.GetUtcNow();
        IsDismissible = snapshot.Mode == LicenseMode.Warning;
        var hasLicensePage = FindLicenseDestination() is not null;

        switch (snapshot.Mode)
        {
            case LicenseMode.Warning:
                Severity = LicenseBannerSeverity.Warning;
                Message = new LocalizedText("License.Banner.Warning", Date(snapshot.ExpiresAt));
                ActionLabel = hasLicensePage ? LocalizedText.Of("License.Banner.Action.Renew") : null;
                IsVisible = _dismissedOn != Today();
                break;
            case LicenseMode.Grace:
                Severity = LicenseBannerSeverity.Grace;
                Message = LocalizedText.Plural("License.Banner.Grace", LicensePresentation.DaysLeftInGrace(snapshot, now), Date(snapshot.ExpiresAt));
                ActionLabel = hasLicensePage ? LocalizedText.Of("License.Banner.Action.Renew") : null;
                IsVisible = true;
                break;
            case LicenseMode.Restricted:
            case LicenseMode.Invalid:
                Severity = LicenseBannerSeverity.Restricted;
                Message = LocalizedText.Of(RestrictedMessageKey(snapshot.Reason));
                ActionLabel = hasLicensePage
                    ? LocalizedText.Of(snapshot.Mode == LicenseMode.Restricted && snapshot.Reason == LicenseReason.Expired
                        ? "License.Banner.Action.Renew"
                        : "License.Banner.Action.Open")
                    : null;
                IsVisible = true;
                break;
            default:
                IsVisible = false;
                Message = null;
                ActionLabel = null;
                break;
        }

        OpenLicenseCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The resource key of the restricted-banner sentence for a reason (every reason except None has one).</summary>
    public static string RestrictedMessageKey(LicenseReason reason)
        => reason == LicenseReason.None ? "License.Banner.Reason.Unknown" : $"License.Banner.Reason.{reason}";

    private Dictionary<string, object>? Date(DateTimeOffset? value)
        => value is { } date ? new Dictionary<string, object> { ["date"] = date.ToOffset(_time.GetLocalNow().Offset) } : null;

    private DateOnly Today() => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    private NavigationDestination? FindLicenseDestination()
        => _navigation.Destinations.FirstOrDefault(destination =>
            destination.Id == WellKnownDestinations.License
            && (destination.RequiredPermission is null || _session.Has(destination.RequiredPermission)));

    private void OnLicenseChanged(object? sender, LicenseSnapshot snapshot) => _ui.Post(() => Refresh(snapshot));

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(() => Refresh(_license.Current));
}
