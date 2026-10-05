using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// Raw, parameterized SQL on the scoped context's own connection and current transaction (SECURITY.md §11: raw SQL only
/// in Infrastructure, always with bound parameters). Keeps EF's connection bookkeeping balanced.
/// </summary>
internal static class DatabaseCommands
{
    public static bool HasTransaction(this DatabaseFacade database) => database.CurrentTransaction is not null;

    /// <summary>Throws when no command transaction is active: locks and counter increments are meaningless outside one.</summary>
    public static void RequireTransaction(this DatabaseFacade database, string operation)
    {
        if (database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                $"{operation} must run inside the command transaction ([Transactional] command, IUnitOfWork.BeginTransactionAsync).");
        }
    }

    public static async Task<T> ExecuteAsync<T>(
        this DatabaseFacade database,
        string sql,
        Action<NpgsqlParameterCollection>? bind,
        Func<NpgsqlCommand, CancellationToken, Task<T>> execute,
        CancellationToken ct)
    {
        await database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var command = (NpgsqlCommand)database.GetDbConnection().CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = sql;
                command.Transaction = (NpgsqlTransaction?)database.CurrentTransaction?.GetDbTransaction();
                bind?.Invoke(command.Parameters);
                return await execute(command, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            await database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    public static Task<T?> ScalarAsync<T>(this DatabaseFacade database, string sql, Action<NpgsqlParameterCollection>? bind, CancellationToken ct)
        => database.ExecuteAsync(sql, bind, async (command, token) =>
        {
            var value = await command.ExecuteScalarAsync(token).ConfigureAwait(false);
            return value is null or DBNull ? default : (T)value;
        }, ct);

    public static Task<List<T>> ReadAsync<T>(
        this DatabaseFacade database, string sql, Action<NpgsqlParameterCollection>? bind, Func<DbDataReader, T> map, CancellationToken ct)
        => database.ExecuteAsync(sql, bind, async (command, token) =>
        {
            var rows = new List<T>();
            var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    rows.Add(map(reader));
                }
            }

            return rows;
        }, ct);
}
