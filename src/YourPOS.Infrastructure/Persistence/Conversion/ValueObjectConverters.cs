using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Conversion;

/// <summary><see cref="Money"/> ⇄ <c>numeric(19,4)</c> (DATABASE.md §2.3). Never float.</summary>
public sealed class MoneyConverter() : ValueConverter<Money, decimal>(
    value => value.Amount,
    amount => new Money(amount));

/// <summary><see cref="Quantity"/> ⇄ <c>numeric(18,3)</c>.</summary>
public sealed class QuantityConverter() : ValueConverter<Quantity, decimal>(
    value => value.Value,
    amount => new Quantity(amount));

/// <summary><see cref="Percentage"/> ⇄ <c>numeric(7,4)</c>.</summary>
public sealed class PercentageConverter() : ValueConverter<Percentage, decimal>(
    value => value.Value,
    amount => new Percentage(amount));

/// <summary><see cref="Sku"/> ⇄ <c>text</c> (stored normalized, re-validated on read).</summary>
public sealed class SkuConverter() : ValueConverter<Sku, string>(
    value => value.Value,
    text => Sku.Parse(text));

/// <summary><see cref="BarcodeValue"/> ⇄ <c>text</c> (<c>barcodes.code</c>).</summary>
public sealed class BarcodeValueConverter() : ValueConverter<BarcodeValue, string>(
    value => value.Value,
    text => BarcodeValue.Parse(text));

/// <summary><see cref="Username"/> ⇄ <c>text</c>, stored as entered.</summary>
public sealed class UsernameConverter() : ValueConverter<Username, string>(
    value => value.Value,
    text => Username.Parse(text));

/// <summary>
/// Snapshot comparer for <see cref="Username"/>. <see cref="Username"/> equality is case-insensitive (login semantics),
/// but a case-only rename ("bob" → "Bob") must still be detected as a change and saved, so change tracking compares
/// ordinally.
/// </summary>
public sealed class UsernameOrdinalComparer() : ValueComparer<Username>(
    (left, right) => string.Equals(left.Value, right.Value, StringComparison.Ordinal),
    value => value.Value == null ? 0 : value.Value.GetHashCode(StringComparison.Ordinal),
    value => value);
