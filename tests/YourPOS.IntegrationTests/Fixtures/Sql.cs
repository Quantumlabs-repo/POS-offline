using Npgsql;
using YourPOS.Application.Common;
using YourPOS.Infrastructure.Errors;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>Raw-SQL helpers for setup and assertions (named parameters only, values never concatenated).</summary>
public static class Sql
{
    public static async Task<int> ExecAsync(this NpgsqlConnection connection, string sql, object? args = null)
    {
        await using var command = Command(connection, sql, args);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public static async Task<T> ScalarAsync<T>(this NpgsqlConnection connection, string sql, object? args = null)
    {
        await using var command = Command(connection, sql, args);
        var value = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return value is null or DBNull ? default! : (T)value;
    }

    public static async Task<List<T>> ListAsync<T>(this NpgsqlConnection connection, string sql, object? args = null)
    {
        await using var command = Command(connection, sql, args);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(reader.GetFieldValue<T>(0));
        }

        return rows;
    }

    public static async Task<List<(T1, T2)>> ListAsync<T1, T2>(this NpgsqlConnection connection, string sql, object? args = null)
    {
        await using var command = Command(connection, sql, args);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<(T1, T2)>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add((reader.GetFieldValue<T1>(0), reader.GetFieldValue<T2>(1)));
        }

        return rows;
    }

    /// <summary>Executes <paramref name="sql"/> and asserts it fails with <paramref name="sqlState"/> (and constraint).</summary>
    public static async Task<PostgresException> ShouldFailAsync(
        this NpgsqlConnection connection, string sql, string sqlState, string? constraint = null, object? args = null)
    {
        var exception = await Should.ThrowAsync<PostgresException>(() => connection.ExecAsync(sql, args));
        exception.SqlState.ShouldBe(sqlState, exception.MessageText);
        if (constraint is not null)
        {
            exception.ConstraintName.ShouldBe(constraint, exception.MessageText);
        }

        return exception;
    }

    public static Task<PostgresException> ShouldViolateCheckAsync(this NpgsqlConnection connection, string sql, string constraint, object? args = null)
        => connection.ShouldFailAsync(sql, PostgresErrorCodes.CheckViolation, constraint, args);

    public static Task<PostgresException> ShouldViolateUniqueAsync(this NpgsqlConnection connection, string sql, string constraint, object? args = null)
        => connection.ShouldFailAsync(sql, PostgresErrorCodes.UniqueViolation, constraint, args);

    public static Task<PostgresException> ShouldBeDeniedAsync(this NpgsqlConnection connection, string sql, object? args = null)
        => connection.ShouldFailAsync(sql, PostgresErrorCodes.InsufficientPrivilege, null, args);

    /// <summary>The production translator (ARCHITECTURE §13.2) applied to <paramref name="exception"/>.</summary>
    public static Error Translate(Exception exception)
    {
        new NpgsqlExceptionTranslator(UniqueConstraintErrorMap.CreateDefault()).TryTranslate(exception, out var error).ShouldBeTrue(exception.ToString());
        return error!;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object? args)
    {
        var command = new NpgsqlCommand(sql, connection);
        if (args is not null)
        {
            foreach (var property in args.GetType().GetProperties())
            {
                command.Parameters.AddWithValue(property.Name, property.GetValue(args) ?? DBNull.Value);
            }
        }

        return command;
    }
}
