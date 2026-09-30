using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Common;
using YourPOS.Application.Pipeline;

namespace YourPOS.Application.Messaging;

/// <summary>
/// In-house dispatcher (ARCHITECTURE §9.1, ADR-005). Every call gets a new DI scope; behaviors and the handler are
/// resolved inside it. The per-request-type invoker is built once by reflection and cached, so a dispatch costs
/// only dictionary lookups and statically typed service resolution.
/// </summary>
internal sealed class Dispatcher(IServiceScopeFactory scopeFactory) : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type Request, Type Result), object> Invokers = new();

    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;

    public async Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = (RequestInvoker<ICommand<TResult>, TResult>)Invokers.GetOrAdd(
            (command.GetType(), typeof(TResult)),
            static key => Activator.CreateInstance(typeof(CommandInvoker<,>).MakeGenericType(key.Request, key.Result))!);

        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await invoker.InvokeAsync(command, scope.ServiceProvider, ct).ConfigureAwait(false);
        }
    }

    public async Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = (RequestInvoker<IQuery<TResult>, TResult>)Invokers.GetOrAdd(
            (query.GetType(), typeof(TResult)),
            static key => Activator.CreateInstance(typeof(QueryInvoker<,>).MakeGenericType(key.Request, key.Result))!);

        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await invoker.InvokeAsync(query, scope.ServiceProvider, ct).ConfigureAwait(false);
        }
    }
}

internal abstract class RequestInvoker<TRequestBase, TResult>
{
    public abstract Task<Result<TResult>> InvokeAsync(TRequestBase request, IServiceProvider services, CancellationToken ct);

    protected static PipelineNext<TResult> Wrap<TRequest>(
        IPipelineBehavior<TRequest, TResult> behavior, TRequest request, PipelineNext<TResult> next, CancellationToken ct)
        where TRequest : notnull
        => () => behavior.HandleAsync(request, next, ct);
}

internal sealed class CommandInvoker<TCommand, TResult> : RequestInvoker<ICommand<TResult>, TResult>
    where TCommand : ICommand<TResult>
{
    public override Task<Result<TResult>> InvokeAsync(ICommand<TResult> request, IServiceProvider services, CancellationToken ct)
    {
        var command = (TCommand)request;

        // Handler resolution happens inside the pipeline so a missing registration surfaces through CorrelationBehavior.
        PipelineNext<TResult> next = () => services.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync(command, ct);
        next = Wrap(services.GetRequiredService<TransactionBehavior<TCommand, TResult>>(), command, next, ct);
        next = Wrap(services.GetRequiredService<LicensePolicyBehavior<TCommand, TResult>>(), command, next, ct);
        next = Wrap(services.GetRequiredService<AuthorizationBehavior<TCommand, TResult>>(), command, next, ct);
        next = Wrap(services.GetRequiredService<ValidationBehavior<TCommand, TResult>>(), command, next, ct);
        next = Wrap(services.GetRequiredService<CorrelationBehavior<TCommand, TResult>>(), command, next, ct);
        return next();
    }
}

internal sealed class QueryInvoker<TQuery, TResult> : RequestInvoker<IQuery<TResult>, TResult>
    where TQuery : IQuery<TResult>
{
    public override Task<Result<TResult>> InvokeAsync(IQuery<TResult> request, IServiceProvider services, CancellationToken ct)
    {
        var query = (TQuery)request;

        // No license gate and no transaction for queries (ARCHITECTURE §9.2, LICENSING.md §6.1).
        PipelineNext<TResult> next = () => services.GetRequiredService<IQueryHandler<TQuery, TResult>>().HandleAsync(query, ct);
        next = Wrap(services.GetRequiredService<AuthorizationBehavior<TQuery, TResult>>(), query, next, ct);
        next = Wrap(services.GetRequiredService<ValidationBehavior<TQuery, TResult>>(), query, next, ct);
        next = Wrap(services.GetRequiredService<CorrelationBehavior<TQuery, TResult>>(), query, next, ct);
        return next();
    }
}
