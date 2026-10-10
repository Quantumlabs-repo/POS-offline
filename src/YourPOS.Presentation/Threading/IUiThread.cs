namespace YourPOS.Presentation.Threading;

/// <summary>
/// Marshals work onto the UI thread (P3-D2). ViewModels that receive events from other threads
/// (<c>ILicenseState.Changed</c>, <c>IHardwareProfile.Changed</c>, timers) call <see cref="Post"/> before touching
/// bound state. Desktop implements it over the WPF dispatcher; tests use an immediate fake.
/// </summary>
public interface IUiThread
{
    /// <summary>True when the caller is already on the UI thread.</summary>
    bool CheckAccess();

    /// <summary>Runs <paramref name="action"/> on the UI thread, asynchronously (inline when already on it is allowed).</summary>
    void Post(Action action);
}
