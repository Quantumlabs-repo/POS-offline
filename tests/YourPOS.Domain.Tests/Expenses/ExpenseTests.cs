using YourPOS.Domain.Common;
using YourPOS.Domain.Expenses;

namespace YourPOS.Domain.Tests.Expenses;

public sealed class ExpenseTests
{
    private static readonly Guid CategoryId = Guid.CreateVersion7();

    [Fact]
    public void Create_DrawerPaidWithSession_Succeeds()
    {
        var sessionId = Guid.CreateVersion7();
        var expense = Expense.Create(CategoryId, new Money(12.5m), TestData.Today, PaymentSource.CashDrawer, sessionId, "  milk ", TestData.UserId, TestData.Now).Value;

        expense.CashSessionId.ShouldBe(sessionId);
        expense.Notes.ShouldBe("milk");
        expense.IsVoided.ShouldBeFalse();
    }

    [Theory]
    [InlineData(PaymentSource.CashDrawer, false)]
    [InlineData(PaymentSource.Other, true)]
    public void Create_DrawerSessionMismatch_ReturnsError(PaymentSource source, bool withSession)
        => Expense.Create(CategoryId, new Money(1m), TestData.Today, source, withSession ? Guid.CreateVersion7() : null, null, TestData.UserId, TestData.Now)
            .Error!.Code.ShouldBe(ExpensesErrors.DrawerSessionMismatch);

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Create_NonPositiveAmount_ReturnsError(decimal amount)
        => Expense.Create(CategoryId, new Money(amount), TestData.Today, PaymentSource.Other, null, null, TestData.UserId, TestData.Now)
            .Error!.Code.ShouldBe(ExpensesErrors.AmountNotPositive);

    [Fact]
    public void Create_NotesTooLong_ReturnsError()
        => Expense.Create(CategoryId, new Money(1m), TestData.Today, PaymentSource.Other, null, new string('n', 2001), TestData.UserId, TestData.Now)
            .Error!.Code.ShouldBe(ExpensesErrors.NotesTooLong);

    [Fact]
    public void Void_First_SetsAllVoidFields()
    {
        var expense = NewExpense();
        var voider = Guid.CreateVersion7();

        expense.Void("  typo ", voider, TestData.Now.AddHours(1)).IsSuccess.ShouldBeTrue();

        expense.IsVoided.ShouldBeTrue();
        expense.VoidedAt.ShouldBe(TestData.Now.AddHours(1));
        expense.VoidedByUserId.ShouldBe(voider);
        expense.VoidReason.ShouldBe("typo");
    }

    [Fact]
    public void Void_Second_ReturnsAlreadyVoidedAndKeepsFirst()
    {
        var expense = NewExpense();
        expense.Void("first", TestData.UserId, TestData.Now.AddHours(1));

        expense.Void("second", Guid.CreateVersion7(), TestData.Now.AddHours(2)).Error!.Code.ShouldBe(ExpensesErrors.AlreadyVoided);
        expense.VoidReason.ShouldBe("first");
        expense.VoidedAt.ShouldBe(TestData.Now.AddHours(1));
    }

    [Fact]
    public void Void_ReasonRules_Enforced()
    {
        var expense = NewExpense();
        expense.Void("  ", TestData.UserId, TestData.Now).Error!.Code.ShouldBe(ExpensesErrors.VoidReasonRequired);
        expense.Void(new string('r', 501), TestData.UserId, TestData.Now).Error!.Code.ShouldBe(ExpensesErrors.VoidReasonTooLong);
        expense.IsVoided.ShouldBeFalse();
    }

    [Fact]
    public void Category_CreateRenameDeactivate()
    {
        var category = ExpenseCategory.Create(" Rent ", TestData.Now);
        category.Name.ShouldBe("Rent");
        category.IsActive.ShouldBeTrue();
        category.Rename("Utilities", TestData.Now.AddDays(1));
        category.Deactivate(TestData.Now.AddDays(2));
        category.Name.ShouldBe("Utilities");
        category.IsActive.ShouldBeFalse();
        category.UpdatedAt.ShouldBe(TestData.Now.AddDays(2));
        Should.Throw<ArgumentException>(() => ExpenseCategory.Create(new string('x', 101), TestData.Now));
    }

    private static Expense NewExpense()
        => Expense.Create(CategoryId, new Money(5m), TestData.Today, PaymentSource.Other, null, null, TestData.UserId, TestData.Now).Value;
}
