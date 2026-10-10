using Microsoft.Extensions.Time.Testing;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Status;

public sealed class StatusMessageServiceTests
{
    private readonly FakeTimeProvider _time = TestTime.Create();

    private static StatusMessage Message(string key, StatusSeverity severity, TimeSpan? duration = null)
        => new(LocalizedText.Of(key), severity, Duration: duration);

    [Theory]
    [InlineData(StatusSeverity.Info)]
    [InlineData(StatusSeverity.Success)]
    public void InfoAndSuccess_AutoClearAfterSixSeconds(StatusSeverity severity)
    {
        using var service = new StatusMessageService(_time);
        service.Post(Message("A", severity));

        _time.Advance(TimeSpan.FromSeconds(5.9));
        service.Current.ShouldNotBeNull();
        _time.Advance(TimeSpan.FromSeconds(0.2));
        service.Current.ShouldBeNull();
    }

    [Fact]
    public void AnUndoMessage_CanKeepItsOwnDuration()
    {
        using var service = new StatusMessageService(_time);
        service.Post(Message("Undo", StatusSeverity.Success, TimeSpan.FromSeconds(10)));

        _time.Advance(TimeSpan.FromSeconds(9));
        service.Current.ShouldNotBeNull();
        _time.Advance(TimeSpan.FromSeconds(2));
        service.Current.ShouldBeNull();
    }

    [Theory]
    [InlineData(StatusSeverity.Warning)]
    [InlineData(StatusSeverity.Error)]
    public void WarningAndError_PersistUntilDismissed(StatusSeverity severity)
    {
        using var service = new StatusMessageService(_time);
        service.Post(Message("W", severity));

        _time.Advance(TimeSpan.FromMinutes(10));
        service.Current.ShouldNotBeNull();
        service.Dismiss();
        service.Current.ShouldBeNull();
    }

    [Fact]
    public void ALowerSeverityMessage_DoesNotReplaceAPersistentOne_ButEqualOrHigherDoes()
    {
        using var service = new StatusMessageService(_time);
        service.Post(Message("Warn", StatusSeverity.Warning));

        service.Post(Message("Info", StatusSeverity.Info));
        service.Current!.Text.Key.ShouldBe("Warn");

        service.Post(Message("Warn2", StatusSeverity.Warning));
        service.Current!.Text.Key.ShouldBe("Warn2");
        service.Post(Message("Err", StatusSeverity.Error));
        service.Current!.Text.Key.ShouldBe("Err");
        service.IsAssertive.ShouldBeTrue();
    }

    [Fact]
    public void ANewerTransientMessage_ReplacesTheOlderAndRestartsTheTimer()
    {
        using var service = new StatusMessageService(_time);
        service.Post(Message("One", StatusSeverity.Info));
        _time.Advance(TimeSpan.FromSeconds(4));
        service.Post(Message("Two", StatusSeverity.Info));

        _time.Advance(TimeSpan.FromSeconds(4));

        service.Current!.Text.Key.ShouldBe("Two");
        service.IsAssertive.ShouldBeFalse();
    }

    [Fact]
    public void Conditions_ShowWhenNoTransientMessage_MostSevereFirst_AndFallBackAfterwards()
    {
        using var service = new StatusMessageService(_time);
        service.SetCondition("printer", Message("Printer", StatusSeverity.Warning));
        service.SetCondition("db", Message("Db", StatusSeverity.Error));
        service.Current!.Text.Key.ShouldBe("Db");

        service.Post(Message("Saved", StatusSeverity.Success));
        service.Current!.Text.Key.ShouldBe("Saved");
        _time.Advance(TimeSpan.FromSeconds(7));
        service.Current!.Text.Key.ShouldBe("Db");

        service.ClearCondition("db");
        service.Current!.Text.Key.ShouldBe("Printer");
        service.ClearCondition("printer");
        service.ClearCondition("printer");
        service.Current.ShouldBeNull();
    }

    [Fact]
    public void EqualSeverityConditions_ShowTheMostRecentlySet()
    {
        using var service = new StatusMessageService(_time);
        service.SetCondition("a", Message("A", StatusSeverity.Warning));
        service.SetCondition("b", Message("B", StatusSeverity.Warning));
        service.SetCondition("a", Message("A2", StatusSeverity.Warning));

        service.Current!.Text.Key.ShouldBe("A2");
    }

    [Fact]
    public void Changes_RaisePropertyChanged()
    {
        using var service = new StatusMessageService(_time);
        var names = new List<string?>();
        service.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        service.Post(Message("A", StatusSeverity.Info));

        names.ShouldContain(nameof(IStatusMessageService.Current));
        names.ShouldContain(nameof(IStatusMessageService.IsAssertive));
    }
}
