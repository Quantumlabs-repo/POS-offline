namespace YourPOS.Application.Tests.Fakes;

/// <summary>Correlation ids observed by handlers (one per dispatch).</summary>
public sealed class CorrelationSightings
{
    public List<Guid> Ids { get; } = [];

    public List<string?> Names { get; } = [];

    /// <summary>Approver of the override consumed for each dispatch (null when none).</summary>
    public List<Guid?> Approvers { get; } = [];
}
