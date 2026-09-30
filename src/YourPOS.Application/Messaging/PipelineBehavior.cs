using YourPOS.Application.Common;

namespace YourPOS.Application.Messaging;

/// <summary>Invokes the next step of the pipeline (the next behavior, or finally the handler).</summary>
public delegate Task<Result<TResult>> PipelineNext<TResult>();

/// <summary>
/// One step of the dispatch pipeline (ARCHITECTURE §9.2). The order is fixed by the dispatcher, not by
/// registration order: commands run Correlation → Validation → Authorization → LicensePolicy → Transaction → Handler,
/// queries run Correlation → Validation → Authorization → Handler.
/// </summary>
public interface IPipelineBehavior<in TRequest, TResult>
    where TRequest : notnull
{
    Task<Result<TResult>> HandleAsync(TRequest request, PipelineNext<TResult> next, CancellationToken ct);
}
