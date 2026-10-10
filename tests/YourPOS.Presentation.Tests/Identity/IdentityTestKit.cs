using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Identity;

/// <summary>Shared fixtures for the Phase 4 Presentation tests: real services over the shell harness and a scripted dispatcher.</summary>
internal sealed class IdentityHarness : IDisposable
{
    public IdentityHarness()
    {
        Shell = new ShellHarness();
        Errors = new ErrorPresenter(Shell.Dialogs, Shell.Status, Shell.Database, TestLog.For<ErrorPresenter>());
    }

    public ShellHarness Shell { get; }

    public FakeDispatcher Dispatcher => Shell.Dispatcher;

    public ErrorPresenter Errors { get; }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static SecretText Secret(string value) => new(value);

    public static LoginResult Login(
        string language = "en", bool mustChange = false, Guid? roleId = null, string username = "alice")
        => new(Guid.NewGuid(), Guid.NewGuid(), username, "Alice", roleId ?? SystemRoles.CashierId, new HashSet<string>(), language, mustChange, 10);

    public static Error Failure(string code, ErrorCategory category = ErrorCategory.BusinessRule) => Error.Create(category, code);

    public void Dispose() => Shell.Dispose();
}

/// <summary>A startup gate host that lets a test drive each gate screen, then returns the gate's result.</summary>
internal sealed class ScriptedGateHost : IStartupGateHost
{
    private readonly Queue<Func<GateViewModel, Task>> _script = new();

    public List<GateViewModel> Shown { get; } = [];

    public ScriptedGateHost Then(Func<GateViewModel, Task> step)
    {
        _script.Enqueue(step);
        return this;
    }

    public async Task<TResult?> ShowAsync<TResult>(GateViewModel<TResult> gate, CancellationToken ct)
    {
        Shown.Add(gate);
        await _script.Dequeue()(gate);
        return await gate.Result;
    }
}
