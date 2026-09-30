using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Validation;

namespace YourPOS.Application.Pipeline;

/// <summary>Runs every <see cref="IValidator{T}"/> of the request; any error short-circuits with one Validation error.</summary>
internal sealed class ValidationBehavior<TRequest, TResult>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResult>
    where TRequest : notnull
{
    private readonly IValidator<TRequest>[] _validators = validators.ToArray();

    public Task<Result<TResult>> HandleAsync(TRequest request, PipelineNext<TResult> next, CancellationToken ct)
    {
        if (_validators.Length == 0)
        {
            return next();
        }

        var errors = new ValidationErrors();
        foreach (var validator in _validators)
        {
            validator.Validate(request, errors);
        }

        return errors.IsEmpty
            ? next()
            : Task.FromResult(Result<TResult>.Failure(Error.Validation(errors.ToDictionary())));
    }
}
