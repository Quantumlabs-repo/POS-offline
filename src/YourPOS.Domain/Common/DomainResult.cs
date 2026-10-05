using System.Diagnostics.CodeAnalysis;

namespace YourPOS.Domain.Common;

/// <summary>Outcome of a domain operation without a value: success, or a <see cref="DomainError"/>.</summary>
public class DomainResult
{
    private static readonly DomainResult SuccessResult = new(null);

    protected DomainResult(DomainError? error) => Error = error;

    public DomainError? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsFailure => Error is not null;

    public static DomainResult Success() => SuccessResult;

    public static DomainResult Failure(DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new DomainResult(error);
    }

    public static DomainResult Failure(string code) => Failure(DomainError.Create(code));

    public static implicit operator DomainResult(DomainError error) => Failure(error);
}

/// <summary>Outcome of a domain operation that produces a value on success.</summary>
public sealed class DomainResult<T> : DomainResult
{
    private readonly T? _value;

    private DomainResult(T? value, DomainError? error)
        : base(error) => _value = value;

    /// <summary>The value; throws when the result is a failure (a programming error).</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot read the value of a failed result ({Error.Code}).");

    public static DomainResult<T> Success(T value) => new(value, null);

    public static new DomainResult<T> Failure(DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new DomainResult<T>(default, error);
    }

    public static new DomainResult<T> Failure(string code) => Failure(DomainError.Create(code));

    public static implicit operator DomainResult<T>(DomainError error) => Failure(error);
}
