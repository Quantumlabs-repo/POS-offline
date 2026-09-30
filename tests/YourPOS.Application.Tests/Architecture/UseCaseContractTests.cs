using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// ARCHITECTURE §2.3 / §9.2 rules over every command and query in the src assemblies. With no use cases yet
/// (Phase 1) these pass vacuously; <see cref="UseCaseContractSelfTests"/> proves the checks catch violations.
/// </summary>
public sealed class UseCaseContractTests
{
    private static readonly IReadOnlyCollection<Type> SourceTypes = TypeCollections.From(SourceAssemblies.UseCaseAssemblies);

    [Fact]
    public void EveryCommandAndQuery_HasExactlyOneHandler()
        => UseCaseContracts.HandlerViolations(SourceTypes).ShouldBeEmpty();

    [Fact]
    public void EveryCommandAndQuery_HasExactlyOneAuthorizationDeclaration()
        => UseCaseContracts.AuthorizationViolations(SourceTypes).ShouldBeEmpty();

    [Fact]
    public void SystemOperation_IsOnlyUsedWithRequiresPermission()
        => UseCaseContracts.SystemOperationViolations(SourceTypes).ShouldBeEmpty();

    [Fact]
    public void CommitsOnFailure_IsOnlyUsedOnSecurityCounterCommands()
        => UseCaseContracts.CommitsOnFailureViolations(SourceTypes).ShouldBeEmpty();

    [Fact]
    public void FinancialAndStockCommands_AreTransactional()
        => UseCaseContracts.TransactionalViolations(SourceTypes).ShouldBeEmpty();
}
