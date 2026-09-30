using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>Proves the <see cref="UseCaseContracts"/> checks detect violations, using test-local fake types only.</summary>
public sealed class UseCaseContractSelfTests
{
    [Fact]
    public void HandlerViolations_CompliantTypes_ReportsNothing()
        => UseCaseContracts.HandlerViolations([typeof(HandledCommand), typeof(HandledCommandHandler), typeof(HandledQuery), typeof(HandledQueryHandler)])
            .ShouldBeEmpty();

    [Fact]
    public void HandlerViolations_MissingHandler_ReportsCommand()
        => UseCaseContracts.HandlerViolations([typeof(HandledCommand)])
            .ShouldHaveSingleItem().ShouldContain(nameof(HandledCommand));

    [Fact]
    public void HandlerViolations_TwoHandlers_ReportsCommand()
        => UseCaseContracts.HandlerViolations([typeof(HandledCommand), typeof(HandledCommandHandler), typeof(SecondHandledCommandHandler)])
            .ShouldHaveSingleItem().ShouldContain("2 handlers");

    [Fact]
    public void AuthorizationViolations_ExactlyOneDeclaration_ReportsNothing()
        => UseCaseContracts.AuthorizationViolations([typeof(HandledCommand), typeof(HandledQuery)]).ShouldBeEmpty();

    [Fact]
    public void AuthorizationViolations_NoDeclaration_ReportsMessage()
        => UseCaseContracts.AuthorizationViolations([typeof(UndeclaredCommand)])
            .ShouldHaveSingleItem().ShouldContain("0 authorization declarations");

    [Fact]
    public void AuthorizationViolations_TwoDeclarations_ReportsMessage()
        => UseCaseContracts.AuthorizationViolations([typeof(DoubleDeclaredQuery)])
            .ShouldHaveSingleItem().ShouldContain("2 authorization declarations");

    [Fact]
    public void SystemOperationViolations_WithoutRequiresPermission_Reported()
    {
        UseCaseContracts.SystemOperationViolations([typeof(SystemWithoutPermissionCommand)]).ShouldHaveSingleItem();
        UseCaseContracts.SystemOperationViolations([typeof(SystemWithPermissionCommand)]).ShouldBeEmpty();
    }

    [Fact]
    public void CommitsOnFailureViolations_OnlyAllowedNames_Accepted()
    {
        UseCaseContracts.CommitsOnFailureViolations([typeof(LoginCommand)]).ShouldBeEmpty();
        UseCaseContracts.CommitsOnFailureViolations([typeof(CreateProductCommand)]).ShouldHaveSingleItem();
    }

    [Fact]
    public void TransactionalViolations_FinancialCommandWithoutAttribute_Reported()
    {
        UseCaseContracts.TransactionalViolations([typeof(CompleteSaleCommand)]).ShouldHaveSingleItem();
        UseCaseContracts.TransactionalViolations([typeof(AdjustStockCommand)]).ShouldBeEmpty();
        UseCaseContracts.TransactionalViolations([typeof(HandledCommand)]).ShouldBeEmpty();
    }

    [RequiresAuthenticatedUser]
    private sealed record HandledCommand : ICommand<Unit>;

    private sealed class HandledCommandHandler : ICommandHandler<HandledCommand, Unit>
    {
        public Task<Result<Unit>> HandleAsync(HandledCommand command, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class SecondHandledCommandHandler : ICommandHandler<HandledCommand, Unit>
    {
        public Task<Result<Unit>> HandleAsync(HandledCommand command, CancellationToken ct) => throw new NotSupportedException();
    }

    [AllowAnonymous]
    private sealed record HandledQuery : IQuery<int>;

    private sealed class HandledQueryHandler : IQueryHandler<HandledQuery, int>
    {
        public Task<Result<int>> HandleAsync(HandledQuery query, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed record UndeclaredCommand : ICommand<Unit>;

    [AllowAnonymous]
    [RequiresPermission("reports.view")]
    private sealed record DoubleDeclaredQuery : IQuery<int>;

    [SystemOperation]
    [RequiresAuthenticatedUser]
    private sealed record SystemWithoutPermissionCommand : ICommand<Unit>;

    [SystemOperation]
    [RequiresPermission("backup.create")]
    private sealed record SystemWithPermissionCommand : ICommand<Unit>;

    [AllowAnonymous]
    [CommitsOnFailure]
    private sealed record LoginCommand : ICommand<Unit>;

    [RequiresPermission("products.manage")]
    [CommitsOnFailure]
    private sealed record CreateProductCommand : ICommand<Unit>;

    [RequiresPermission("sales.create")]
    private sealed record CompleteSaleCommand : ICommand<Unit>;

    [RequiresPermission("inventory.adjust")]
    [Transactional]
    private sealed record AdjustStockCommand : ICommand<Unit>;
}
