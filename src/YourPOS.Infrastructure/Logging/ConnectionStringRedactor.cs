using Npgsql;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// The only way a connection string may reach a log (ARCHITECTURE §14, SECURITY.md §12): parsed with
/// <see cref="NpgsqlConnectionStringBuilder"/> and the password removed. Unparseable input is masked entirely.
/// </summary>
public static class ConnectionStringRedactor
{
    public static string Redact(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return string.Empty;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            builder.Remove("Password");
            builder.Remove("Passfile");
            builder.Remove("SSL Password");
            return builder.ConnectionString;
        }
        catch (ArgumentException)
        {
            return SensitivePropertyNames.Mask;
        }
        catch (FormatException)
        {
            return SensitivePropertyNames.Mask;
        }
    }
}
