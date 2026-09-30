using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Pipeline;

/// <summary>
/// Wraps [Transactional] commands in one database transaction (ARCHITECTURE §8, §9.2): begin → handler →
/// SaveChanges (flushes staged audit) → commit. A failure Result or an exception rolls back; exceptions are rethrown
/// for CorrelationBehavior. Writes made through <c>ISecurityCounterWriter</c> by [CommitsOnFailure] commands use their
/// own connection and transaction, so rolling back the business transaction never undoes them (R4).
/// Non-transactional commands pass straight through and never touch <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class TransactionBehavior<TCommand, TResult>(IServiceProvider services, ILoggerFactory loggerFactory)
    : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private static readonly string CommandName = typeof(TCommand).Name;
    private static readonly bool IsTransactional = typeof(TCommand).IsDefined(typeof(TransactionalAttribute), inherit: false);

    private readonly IServiceProvider _services = services;
    private readonly ILoggerFactory _loggerFactory = loggerFactory;

    public async Task<Result<TResult>> HandleAsync(TCommand request, PipelineNext<TResult> next, CancellationToken ct)
    {
        if (!IsTransactional)
        {
            return await next().ConfigureAwait(false);
        }

        // Resolved lazily so non-transactional commands never require a unit of work.
        var unitOfWork = _services.GetRequiredService<IUnitOfWork>();
        var transaction = await unitOfWork.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            Result<TResult> result;
            try
            {
                result = await next().ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

                    // Once the changes are flushed the commit is not cancellable: a cancellation racing the COMMIT
                    // could report "cancelled" for a transaction the server already committed (e.g. a completed sale).
                    await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
                    return result;
                }
            }
            catch
            {
                await TryRollbackAsync(transaction).ConfigureAwait(false);
                throw;
            }

            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            return result;
        }
    }

    private async Task TryRollbackAsync(IUnitOfWorkTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Keep the original exception; the rollback failure is logged.
        catch (Exception rollbackFailure)
#pragma warning restore CA1031
        {
            PipelineLog.RollbackFailed(_loggerFactory.CreateLogger(PipelineLog.Category), rollbackFailure, CommandName);
        }
    }
}
