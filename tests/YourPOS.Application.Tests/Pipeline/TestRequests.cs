using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Tests.Pipeline;

// Test-only commands and queries. Names that match LICENSING.md §6.2 (CompleteSaleCommand, CreateBackupCommand,
// LoginCommand) deliberately reuse the production classification of the real commands.

public enum Outcome
{
    Succeed,
    Fail,
    Throw,
}

public interface IProbe
{
    Outcome Outcome { get; }

    Exception? Exception { get; }
}

public static class ProbeErrors
{
    public static readonly Error HandlerFailed = Error.Create(ErrorCategory.BusinessRule, "Test.HandlerFailed");
}

public abstract class ProbeHandler<TRequest>(StepRecorder steps)
    where TRequest : IProbe
{
    public Task<Result<Unit>> HandleAsync(TRequest request, CancellationToken ct)
    {
        steps.Record("Handler");
        return request.Outcome switch
        {
            Outcome.Succeed => Task.FromResult(Result.Success(Unit.Value)),
            Outcome.Fail => Task.FromResult(Result.Failure<Unit>(ProbeErrors.HandlerFailed)),
            _ => Task.FromException<Result<Unit>>(request.Exception ?? new InvalidOperationException("probe")),
        };
    }
}

[RequiresPermission(PermissionCodes.SalesCreate)]
[Transactional]
public sealed record OrderedCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class OrderedCommandHandler(StepRecorder steps) : ProbeHandler<OrderedCommand>(steps), ICommandHandler<OrderedCommand, Unit>;

public sealed class OrderedCommandValidator(StepRecorder steps) : IValidator<OrderedCommand>
{
    public void Validate(OrderedCommand instance, ValidationErrors errors) => steps.Record("Validation");
}

[RequiresPermission(PermissionCodes.SalesView)]
public sealed record OrderedQuery(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : IQuery<Unit>, IProbe;

public sealed class OrderedQueryHandler(StepRecorder steps) : ProbeHandler<OrderedQuery>(steps), IQueryHandler<OrderedQuery, Unit>;

public sealed class OrderedQueryValidator(StepRecorder steps) : IValidator<OrderedQuery>
{
    public void Validate(OrderedQuery instance, ValidationErrors errors) => steps.Record("Validation");
}

[AllowAnonymous]
public sealed record ValidatedCommand(string Name, int Quantity) : ICommand<Unit>, IProbe
{
    public Outcome Outcome => Outcome.Succeed;

    public Exception? Exception => null;
}

public sealed class ValidatedCommandHandler(StepRecorder steps) : ProbeHandler<ValidatedCommand>(steps), ICommandHandler<ValidatedCommand, Unit>;

public sealed class ValidatedCommandNameValidator : IValidator<ValidatedCommand>
{
    public void Validate(ValidatedCommand instance, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(instance.Name))
        {
            errors.Add(nameof(ValidatedCommand.Name), "Validation.Required");
        }
    }
}

public sealed class ValidatedCommandQuantityValidator : IValidator<ValidatedCommand>
{
    public void Validate(ValidatedCommand instance, ValidationErrors errors)
    {
        if (instance.Quantity <= 0)
        {
            errors.Add(nameof(ValidatedCommand.Quantity), "Validation.MustBePositive");
        }
    }
}

[AllowAnonymous]
public sealed record AnonymousCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class AnonymousCommandHandler(StepRecorder steps) : ProbeHandler<AnonymousCommand>(steps), ICommandHandler<AnonymousCommand, Unit>;

[AllowAnonymous]
public sealed record AnonymousQuery(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : IQuery<Unit>, IProbe;

public sealed class AnonymousQueryHandler(StepRecorder steps) : ProbeHandler<AnonymousQuery>(steps), IQueryHandler<AnonymousQuery, Unit>;

[RequiresAuthenticatedUser]
public sealed record AuthenticatedCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class AuthenticatedCommandHandler(StepRecorder steps) : ProbeHandler<AuthenticatedCommand>(steps), ICommandHandler<AuthenticatedCommand, Unit>;

/// <summary>Override-eligible permission ("O" for Cashier).</summary>
[RequiresPermission(PermissionCodes.ReturnsCreate)]
public sealed record RefundProbeCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class RefundProbeCommandHandler(StepRecorder steps) : ProbeHandler<RefundProbeCommand>(steps), ICommandHandler<RefundProbeCommand, Unit>;

/// <summary>Owner-reserved, not override-eligible.</summary>
[RequiresPermission(PermissionCodes.InventoryReconcile)]
public sealed record ReconcileProbeCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class ReconcileProbeCommandHandler(StepRecorder steps) : ProbeHandler<ReconcileProbeCommand>(steps), ICommandHandler<ReconcileProbeCommand, Unit>;

/// <summary>Blocked in Restricted/Invalid (LICENSING.md §6.2).</summary>
[RequiresPermission(PermissionCodes.SalesCreate)]
[Transactional]
public sealed record CompleteSaleCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class CompleteSaleCommandHandler(StepRecorder steps) : ProbeHandler<CompleteSaleCommand>(steps), ICommandHandler<CompleteSaleCommand, Unit>;

/// <summary>Allowed in Restricted/Invalid; the only [SystemOperation] command in V1.</summary>
[RequiresPermission(PermissionCodes.BackupCreate)]
[SystemOperation]
public sealed record CreateBackupCommand(Outcome Outcome = Outcome.Succeed, Exception? Exception = null) : ICommand<Unit>, IProbe;

public sealed class CreateBackupCommandHandler(StepRecorder steps) : ProbeHandler<CreateBackupCommand>(steps), ICommandHandler<CreateBackupCommand, Unit>;

/// <summary>R4 probe: writes the lockout counter + failure audit through ISecurityCounterWriter, then fails.</summary>
[AllowAnonymous]
[CommitsOnFailure]
[Transactional]
public sealed record LoginCommand(string Username) : ICommand<Unit>;

public sealed class LoginCommandHandler(ISecurityCounterWriter counters, StepRecorder steps) : ICommandHandler<LoginCommand, Unit>
{
    public static readonly Error InvalidCredentials = Error.Create(ErrorCategory.BusinessRule, "Test.InvalidCredentials");

    public async Task<Result<Unit>> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        steps.Record("Handler");
        var failureAudit = new AuditEntry("user.login_failed", "user", null, new Dictionary<string, object?> { ["username"] = "unknown_user" });
        await counters.WriteAsync(new SecurityCounterWrite("failed_login", null, failureAudit), ct);
        return InvalidCredentials;
    }
}

/// <summary>Declares no authorization attribute: a programming error.</summary>
public sealed record UndeclaredProbeCommand : ICommand<Unit>;

public sealed class UndeclaredProbeCommandHandler : ICommandHandler<UndeclaredProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(UndeclaredProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}
