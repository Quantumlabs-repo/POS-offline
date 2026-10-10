using YourPOS.Application.Common;
using YourPOS.Application.Settings;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Formatting;

public sealed class DisplaySettingsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void BeforeLoading_IsNeutral_NoCurrencySymbol()
    {
        var service = new DisplaySettingsService(new FakeDispatcher(), TestLog.For<DisplaySettingsService>());

        service.StoreName.ShouldBeEmpty();
        service.Currency.ShouldBe(CurrencyFormat.Neutral);
        service.DefaultUiLanguage.ShouldBe("en");
    }

    [Fact]
    public async Task Reload_AppliesTheQueryResult_AndRaisesPropertyChanged()
    {
        var dispatcher = new FakeDispatcher();
        dispatcher.OnQuery<GetDisplaySettingsQuery, DisplaySettingsDto>(_ => Result.Success(new DisplaySettingsDto(
            "سوبرماركت النور", "ar", new CurrencyDisplayDto("LBP", "ل.ل.", CurrencySymbolPlacement.Suffix, 0, ".", ","))));
        var service = new DisplaySettingsService(dispatcher, TestLog.For<DisplaySettingsService>());
        var changed = new List<string?>();
        service.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (await service.ReloadAsync(Ct)).ShouldBeTrue();

        service.StoreName.ShouldBe("سوبرماركت النور");
        service.DefaultUiLanguage.ShouldBe("ar");
        service.Currency.Code.ShouldBe("LBP");
        service.Currency.SymbolPosition.ShouldBe(CurrencySymbolPosition.Suffix);
        service.Currency.MinorUnits.ShouldBe(0);
        changed.ShouldContain(nameof(IDisplaySettings.Currency));
        changed.ShouldContain(nameof(IDisplaySettings.StoreName));
    }

    [Fact]
    public async Task Reload_Failure_KeepsThePreviousValues()
    {
        var dispatcher = new FakeDispatcher();
        dispatcher.OnQuery<GetDisplaySettingsQuery, DisplaySettingsDto>(_ => Result.Failure<DisplaySettingsDto>(Error.Create(ErrorCategory.DatabaseUnavailable, "Database.Unavailable")));
        var service = new DisplaySettingsService(dispatcher, TestLog.For<DisplaySettingsService>()) { StoreName = "Keep" };

        (await service.ReloadAsync(Ct)).ShouldBeFalse();

        service.StoreName.ShouldBe("Keep");
    }
}
