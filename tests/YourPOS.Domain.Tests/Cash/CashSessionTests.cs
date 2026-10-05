using YourPOS.Domain.Cash;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Tests.Cash;

public sealed class CashSessionTests
{
    [Fact]
    public void Open_ValidFloat_CreatesOpenSession()
    {
        var session = CashSession.Open(TestData.UserId, new Money(100m), TestData.Now).Value;

        session.Status.ShouldBe(CashSessionStatus.Open);
        session.IsOpen.ShouldBeTrue();
        session.OpenedByUserId.ShouldBe(TestData.UserId);
        session.OpenedAt.ShouldBe(TestData.Now);
        session.OpeningAmount.ShouldBe(new Money(100m));
        session.ClosedAt.ShouldBeNull();
        session.ExpectedAmount.ShouldBeNull();
        session.Id.Version.ShouldBe(7);
    }

    [Fact]
    public void Open_NegativeFloat_ReturnsError()
        => CashSession.Open(TestData.UserId, new Money(-1m), TestData.Now).Error!.Code.ShouldBe(CashErrors.NegativeOpeningAmount);

    [Fact]
    public void Open_ZeroFloat_Allowed() => CashSession.Open(TestData.UserId, Money.Zero, TestData.Now).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData(CashMovementType.CashIn, 10, 10)]
    [InlineData(CashMovementType.CashOut, 10, -10)]
    public void Record_CashInOut_CreatesMovementWithSignedEffect(CashMovementType type, decimal amount, decimal effect)
    {
        var session = OpenSession();
        var movement = session.Record(type, new Money(amount), "  float top-up ", null, TestData.UserId, TestData.Now.AddMinutes(5)).Value;

        movement.CashSessionId.ShouldBe(session.Id);
        movement.MovementType.ShouldBe(type);
        movement.Amount.ShouldBe(new Money(amount));
        movement.Reason.ShouldBe("float top-up");
        movement.ExpenseId.ShouldBeNull();
        movement.DrawerEffect().ShouldBe(new Money(effect));
    }

    [Theory]
    [InlineData(CashMovementType.ExpensePayout, -5)]
    [InlineData(CashMovementType.ExpenseVoid, 5)]
    public void Record_ExpenseTypes_RequireExpenseLink(CashMovementType type, decimal effect)
    {
        var session = OpenSession();
        var expenseId = Guid.CreateVersion7();

        session.Record(type, new Money(5m), "expense", expenseId, TestData.UserId, TestData.Now).Value.DrawerEffect().ShouldBe(new Money(effect));
        Should.Throw<ArgumentException>(() => session.Record(type, new Money(5m), "expense", null, TestData.UserId, TestData.Now));
    }

    [Theory]
    [InlineData(CashMovementType.CashIn)]
    [InlineData(CashMovementType.CashOut)]
    public void Record_CashInOutWithExpense_Throws(CashMovementType type)
        => Should.Throw<ArgumentException>(() => OpenSession().Record(type, new Money(5m), "x", Guid.CreateVersion7(), TestData.UserId, TestData.Now));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Record_NonPositiveAmount_ReturnsError(decimal amount)
        => OpenSession().Record(CashMovementType.CashIn, new Money(amount), "x", null, TestData.UserId, TestData.Now)
            .Error!.Code.ShouldBe(CashErrors.AmountNotPositive);

    [Fact]
    public void Record_ReasonRules_Enforced()
    {
        var session = OpenSession();
        session.Record(CashMovementType.CashOut, new Money(1m), " ", null, TestData.UserId, TestData.Now).Error!.Code.ShouldBe(CashErrors.ReasonRequired);
        session.Record(CashMovementType.CashOut, new Money(1m), new string('r', 501), null, TestData.UserId, TestData.Now).Error!.Code.ShouldBe(CashErrors.ReasonTooLong);
        session.Record(CashMovementType.CashOut, new Money(1m), new string('r', 500), null, TestData.UserId, TestData.Now).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Close_Open_StoresSnapshotAndFreezes()
    {
        var session = OpenSession();
        var closer = Guid.CreateVersion7();

        session.Close(new Money(150m), new Money(148.5m), "  short  ", closer, TestData.Now.AddHours(8)).IsSuccess.ShouldBeTrue();

        session.Status.ShouldBe(CashSessionStatus.Closed);
        session.IsOpen.ShouldBeFalse();
        session.ClosedByUserId.ShouldBe(closer);
        session.ClosedAt.ShouldBe(TestData.Now.AddHours(8));
        session.ExpectedAmount.ShouldBe(new Money(150m));
        session.CountedAmount.ShouldBe(new Money(148.5m));
        session.DifferenceAmount.ShouldBe(new Money(-1.5m));
        session.ClosingNote.ShouldBe("short");
    }

    [Fact]
    public void Close_AlreadyClosed_ReturnsSessionClosed()
    {
        var session = OpenSession();
        session.Close(Money.Zero, Money.Zero, null, TestData.UserId, TestData.Now.AddHours(1));

        session.Close(new Money(5m), new Money(5m), null, TestData.UserId, TestData.Now.AddHours(2)).Error!.Code.ShouldBe(CashErrors.SessionClosed);
        session.ExpectedAmount.ShouldBe(Money.Zero);
    }

    [Fact]
    public void Record_AfterClose_ReturnsSessionClosed()
    {
        var session = OpenSession();
        session.Close(Money.Zero, Money.Zero, null, TestData.UserId, TestData.Now.AddHours(1));

        session.Record(CashMovementType.CashIn, new Money(1m), "late", null, TestData.UserId, TestData.Now.AddHours(2))
            .Error!.Code.ShouldBe(CashErrors.SessionClosed);
    }

    [Fact]
    public void Close_NegativeCounted_ReturnsError()
        => OpenSession().Close(Money.Zero, new Money(-0.01m), null, TestData.UserId, TestData.Now.AddHours(1))
            .Error!.Code.ShouldBe(CashErrors.NegativeCountedAmount);

    [Fact]
    public void Close_NegativeExpected_Allowed()
        => OpenSession().Close(new Money(-20m), Money.Zero, "refunds exceeded float", TestData.UserId, TestData.Now.AddHours(1))
            .IsSuccess.ShouldBeTrue();

    [Fact]
    public void Close_BeforeOpenedAt_ReturnsError()
    {
        var session = OpenSession();
        session.Close(Money.Zero, Money.Zero, null, TestData.UserId, TestData.Now.AddSeconds(-1)).Error!.Code.ShouldBe(CashErrors.ClosedBeforeOpened);
        session.IsOpen.ShouldBeTrue();
    }

    [Fact]
    public void Close_AtOpenedAt_Allowed()
        => OpenSession().Close(Money.Zero, Money.Zero, null, TestData.UserId, TestData.Now).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Close_NoteTooLong_ReturnsError()
        => OpenSession().Close(Money.Zero, Money.Zero, new string('n', 1001), TestData.UserId, TestData.Now.AddHours(1))
            .Error!.Code.ShouldBe(CashErrors.ClosingNoteTooLong);

    private static CashSession OpenSession() => CashSession.Open(TestData.UserId, new Money(100m), TestData.Now).Value;
}
