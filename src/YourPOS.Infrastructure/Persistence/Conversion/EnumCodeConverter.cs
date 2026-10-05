using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Conversion;

/// <summary>
/// Stores an enum as its stable UPPER_SNAKE code (<c>StockMovementType.InitialStock</c> ⇄ <c>INITIAL_STOCK</c>) in a
/// <c>text</c> column guarded by a <c>CHECK (… IN (…))</c> (DATABASE.md §2.4). Unknown stored codes fail loudly.
/// </summary>
public sealed class EnumCodeConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => EnumCode.ToCode(value),
    code => EnumCode.Parse<TEnum>(code))
    where TEnum : struct, Enum;
