using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Tests.Catalog;

/// <summary>Category commands (ARCHITECTURE §3.1): case-insensitive unique names, case-only rename, audits.</summary>
public sealed class CategoryCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_TrimsTheName_AndAudits()
    {
        await using var harness = Signed();

        var result = await harness.Dispatcher.SendAsync(new CreateCategoryCommand("  Snacks "), Ct);

        result.IsSuccess.ShouldBeTrue();
        var category = harness.Categories.Added.Single();
        category.Id.ShouldBe(result.Value);
        category.Name.ShouldBe("Snacks");
        category.IsActive.ShouldBeTrue();
        harness.Categories.NameChecks.Single().ShouldBe(("Snacks", (Guid?)null));
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.CategoryCreated);
        audit.EntityType.ShouldBe(AuditEntityTypes.Category);
        audit.Metadata["name"].ShouldBe("Snacks");
    }

    [Fact]
    public async Task Create_DuplicateName_CaseInsensitive_IsConflict()
    {
        await using var harness = Signed();
        harness.SeedCategory("Drinks");

        var result = await harness.Dispatcher.SendAsync(new CreateCategoryCommand(" DRINKS"), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Conflict);
        result.Error.Code.ShouldBe(CatalogErrors.DuplicateCategoryName);
        harness.Categories.Added.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rename_CaseOnly_IsAllowed_AndAuditsOldAndNew()
    {
        await using var harness = Signed();
        var category = harness.SeedCategory("Drinks");

        var result = await harness.Dispatcher.SendAsync(new UpdateCategoryCommand(category.Id, "DRINKS"), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        category.Name.ShouldBe("DRINKS");
        harness.Categories.NameChecks.Single().ExcludingId.ShouldBe(category.Id);
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.CategoryUpdated);
        audit.Metadata["oldName"].ShouldBe("Drinks");
        audit.Metadata["newName"].ShouldBe("DRINKS");
    }

    [Fact]
    public async Task Rename_ToAnotherCategorysName_IsConflict()
    {
        await using var harness = Signed();
        harness.SeedCategory("Snacks");
        var category = harness.SeedCategory("Drinks");

        var result = await harness.Dispatcher.SendAsync(new UpdateCategoryCommand(category.Id, "snacks"), Ct);

        result.Error!.Code.ShouldBe(CatalogErrors.DuplicateCategoryName);
        category.Name.ShouldBe("Drinks");
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rename_ToTheSameTrimmedName_IsANoOp()
    {
        await using var harness = Signed();
        var category = harness.SeedCategory("Drinks");

        var result = await harness.Dispatcher.SendAsync(new UpdateCategoryCommand(category.Id, " Drinks "), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.Categories.NameChecks.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rename_MissingCategory_IsNotFound()
    {
        await using var harness = Signed();

        var result = await harness.Dispatcher.SendAsync(new UpdateCategoryCommand(Guid.CreateVersion7(), "X"), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.NotFound);
        result.Error.Code.ShouldBe(CatalogErrors.CategoryNotFound);
    }

    [Fact]
    public async Task SetActive_AuditsChanges_AndAlreadyInStateIsANoOp()
    {
        await using var harness = Signed();
        var category = harness.SeedCategory("Drinks");

        (await harness.Dispatcher.SendAsync(new SetCategoryActiveCommand(category.Id, true), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.SendAsync(new SetCategoryActiveCommand(category.Id, false), Ct)).IsSuccess.ShouldBeTrue();
        category.IsActive.ShouldBeFalse();
        (await harness.Dispatcher.SendAsync(new SetCategoryActiveCommand(category.Id, true), Ct)).IsSuccess.ShouldBeTrue();

        harness.AuditTrail.Entries.Select(entry => entry.EventType)
            .ShouldBe([StockAuditEvents.CategoryDeactivated, StockAuditEvents.CategoryActivated]);
        harness.AuditTrail.Entries.ShouldAllBe(entry => entry.EntityId == category.Id.ToString());
    }

    private static PipelineHarness Signed()
    {
        var harness = PipelineHarness.Create();
        harness.SignInAs(SystemRole.Manager);
        return harness;
    }
}
