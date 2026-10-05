using YourPOS.Application.Abstractions.Audit;

namespace YourPOS.Infrastructure.Persistence.Placeholders;

/// <summary>
/// TEMPORARY placeholder until Phase 4 (login/lockout): security counters and their failure audit row are written in
/// their own committed transaction together with the counter columns (R4). Throws when used.
/// </summary>
public sealed class NotConfiguredSecurityCounterWriter : ISecurityCounterWriter
{
    public Task WriteAsync(SecurityCounterWrite write, CancellationToken ct)
        => throw new InvalidOperationException("Security counters are not configured: ISecurityCounterWriter arrives in Phase 4.");
}
