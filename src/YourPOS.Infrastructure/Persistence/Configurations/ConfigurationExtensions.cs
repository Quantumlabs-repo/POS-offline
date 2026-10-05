using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Configurations;

/// <summary>Shared Fluent helpers for the DATABASE.md §2 conventions.</summary>
internal static class ConfigurationExtensions
{
    /// <summary>Shadow property name of the <c>xmin</c> concurrency token (DATABASE.md §2.7).</summary>
    public const string RowVersion = "xmin";

    /// <summary>
    /// Maps PostgreSQL's <c>xmin</c> system column as the optimistic concurrency token. It is not a real column: the
    /// migration creates nothing for it, and a conflicting update raises <c>DbUpdateConcurrencyException</c> (→ Conflict).
    /// </summary>
    public static EntityTypeBuilder<T> HasRowVersion<T>(this EntityTypeBuilder<T> builder)
        where T : class
    {
        builder.Property<uint>(RowVersion).HasColumnName(RowVersion).HasColumnType(ColumnTypes.RowVersion).IsRowVersion();
        return builder;
    }

    /// <summary>
    /// A column default that exists in the schema (DATABASE.md §3) while EF still always sends the value: without
    /// <c>ValueGeneratedNever</c>, EF would omit a CLR-default value (false, 0, the first enum member) on insert and the
    /// database default would silently win.
    /// </summary>
    public static PropertyBuilder<TProperty> HasSchemaDefault<TProperty>(this PropertyBuilder<TProperty> builder, TProperty value)
        => builder.HasDefaultValue(value).ValueGeneratedNever();
}

/// <summary>CHECK constraint SQL fragments.</summary>
internal static class CheckSql
{
    /// <summary><c>column IN ('A','B')</c> built from the enum's stable codes, so the CHECK and the converter cannot drift.</summary>
    public static string InCodes<TEnum>(string column)
        where TEnum : struct, Enum
        => In(column, EnumCode.AllCodes<TEnum>());

    public static string In(string column, IEnumerable<string> values)
        => $"{column} IN ({string.Join(", ", values.Select(value => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'"))})";

    public static string NonNegative(string column) => $"{column} >= 0";

    public static string Positive(string column) => $"{column} > 0";

    public static string PercentRange(string column) => $"{column} >= 0 AND {column} <= 100";
}
