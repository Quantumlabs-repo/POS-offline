using CommunityToolkit.Mvvm.ComponentModel;

namespace YourPOS.Presentation.Startup;

/// <summary>
/// A step that must complete before the shell opens (ARCHITECTURE §11.1). Phase 4 registers the first-run wizard
/// (<see cref="Order"/> 100) and the login (<see cref="Order"/> 200); Phase 15 may add license activation. Gates run in
/// ascending <see cref="Order"/>; each may show a <see cref="GateViewModel"/> in the startup region through the host and
/// await it. Phase 3 registers none.
/// </summary>
public interface IStartupGate
{
    int Order { get; }

    Task RunAsync(IStartupGateHost host, CancellationToken ct);
}

/// <summary>Lets a gate show its screen in the startup region and await the user.</summary>
public interface IStartupGateHost
{
    /// <summary>Shows <paramref name="gate"/> full-window (no shell chrome) until it completes; returns its result.</summary>
    Task<TResult?> ShowAsync<TResult>(GateViewModel<TResult> gate, CancellationToken ct);
}

/// <summary>Well-known gate orders so phases interleave deterministically.</summary>
public static class StartupGateOrder
{
    public const int FirstRun = 100;
    public const int Login = 200;
}

/// <summary>Base of a gate screen's ViewModel; the view is an implicit DataTemplate in Desktop.</summary>
public abstract class GateViewModel : ObservableObject
{
    internal abstract void CancelGate();
}

/// <summary>A gate screen that produces a <typeparamref name="TResult"/> (default value when cancelled by shutdown).</summary>
public abstract class GateViewModel<TResult> : GateViewModel
{
    private readonly TaskCompletionSource<TResult?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<TResult?> Result => _result.Task;

    protected void Complete(TResult result) => _result.TrySetResult(result);

    internal override void CancelGate() => _result.TrySetResult(default);
}
