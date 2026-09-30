using YourPOS.Application.Common;

namespace YourPOS.Application.Messaging;

/// <summary>A state-changing use case (ARCHITECTURE §9.1).</summary>
public interface ICommand<TResult>;

/// <summary>A read-only use case. Queries never pass the license gate (ARCHITECTURE §9.2).</summary>
public interface IQuery<TResult>;

public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>The only entry point from the UI into use cases. Creates one DI scope per call (ARCHITECTURE §9.1).</summary>
public interface IDispatcher
{
    Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default);

    Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default);
}
