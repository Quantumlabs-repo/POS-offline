using System.ComponentModel;
using System.Globalization;
using YourPOS.Application.Common;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Localization;

public sealed class LocalizationServiceTests
{
    private readonly DictionaryStringTable _strings = new DictionaryStringTable()
        .Add("Common.Save.Button", "Save", "حفظ")
        .Add("Checkout.Added", "Added {product}, {quantity} x", "تمت إضافة {product}، {quantity} x")
        .Add("Checkout.Items.one", "{count} item", "صنف واحد")
        .Add("Checkout.Items.other", "{count} items", "{count} صنف")
        .Add("Checkout.Items.zero", "no items", "لا أصناف")
        .Add("Checkout.Items.two", "two items", "صنفان")
        .Add("Checkout.Items.few", "{count} items (few)", "{count} أصناف")
        .Add("Checkout.Items.many", "{count} items (many)", "{count} صنفًا")
        .Add("Enum.ErrorCategory.Conflict", "Conflict", "تعارض")
        .Add("Error.Sale.PriceChanged", "Price of {product} changed", "تغيّر سعر {product}")
        .Add("Positional", "{0} of {1}");

    private readonly RecordingLogger<LocalizationService> _logger = new();

    [Fact]
    public void Indexer_LooksUpInCurrentLanguage()
    {
        var service = Create();

        service["Common.Save.Button"].ShouldBe("Save");
        service.SetLanguage("ar");
        service["Common.Save.Button"].ShouldBe("حفظ");
        _strings.Lookups.Last().Culture.ShouldBe("ar");
    }

    [Fact]
    public void Indexer_MissingKey_ShowsMarkerAndLogsOnce()
    {
        var service = Create();

        service["Nope.Key"].ShouldBe("[Nope.Key]");
        service["Nope.Key"].ShouldBe("[Nope.Key]");

        _logger.Warnings.Count(message => message.Contains("Nope.Key", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public void Indexer_EmptyKey_ShowsQuestionMarker() => Create()[string.Empty].ShouldBe("[?]");

    [Fact]
    public void Initial_State_IsEnglishLeftToRight()
    {
        var service = Create();

        service.CurrentLanguage.ShouldBe(SupportedLanguages.English);
        service.IsRightToLeft.ShouldBeFalse();
        service.FormattingCulture.Calendar.ShouldBeOfType<GregorianCalendar>();
    }

    [Fact]
    public void SetLanguage_Arabic_RaisesNotificationsAndLanguageChanged()
    {
        var service = Create();
        var changed = new List<string?>();
        var languageChanged = 0;
        ((INotifyPropertyChanged)service).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        service.LanguageChanged += (_, _) => languageChanged++;

        service.SetLanguage("AR");

        service.CurrentLanguage.ShouldBe("ar");
        service.IsRightToLeft.ShouldBeTrue();
        service.FormattingCulture.DateTimeFormat.MonthNames[0].ShouldBe("كانون الثاني");
        changed.ShouldBe(
            [nameof(ILocalizationService.CurrentLanguage), nameof(ILocalizationService.IsRightToLeft), nameof(ILocalizationService.FormattingCulture), "Item[]"],
            ignoreOrder: true);
        languageChanged.ShouldBe(1);
        CultureInfo.CurrentUICulture.Name.ShouldBe("ar");
    }

    [Fact]
    public void SetLanguage_SameLanguage_IsANoOp()
    {
        var service = Create();
        var notifications = 0;
        ((INotifyPropertyChanged)service).PropertyChanged += (_, _) => notifications++;
        service.LanguageChanged += (_, _) => notifications++;

        service.SetLanguage("en");

        notifications.ShouldBe(0);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("")]
    [InlineData("qps-ploc")]
    public void SetLanguage_Unsupported_Throws(string language)
    {
        var service = Create();

        Should.Throw<ArgumentOutOfRangeException>(() => service.SetLanguage(language));
        service.CurrentLanguage.ShouldBe("en");
    }

    [Fact]
    public void SetLanguage_PseudoLocale_WhenAllowed_TransformsEnglishText()
    {
        var service = Create(allowPseudoLocales: true);

        service.SetLanguage(SupportedLanguages.PseudoLocale);

        service.CurrentLanguage.ShouldBe("qps-ploc");
        service.IsRightToLeft.ShouldBeFalse();
        service["Common.Save.Button"].ShouldStartWith("[Šåṽé");
        service["Common.Save.Button"].ShouldEndWith("]");
        _strings.Lookups.Last().Culture.ShouldBe("en");
    }

    [Fact]
    public void SetLanguage_MirroredPseudoLocale_IsRightToLeft_AndKeepsPlaceholdersWorking()
    {
        var service = Create(allowPseudoLocales: true);

        service.SetLanguage(SupportedLanguages.PseudoLocaleMirrored);

        service.IsRightToLeft.ShouldBeTrue();
        var text = service.Format(new LocalizedText("Checkout.Added", new Dictionary<string, object>
        {
            ["product"] = "Milk",
            ["quantity"] = 2,
        }));
        text.ShouldContain("Milk");
        text.ShouldContain(BidiIsolation.Wrap("2"));
        text.ShouldNotContain("{product}");
    }

    [Fact]
    public void SupportedLanguages_All_ExcludesPseudoLocales()
        => SupportedLanguages.All.ShouldBe(["en", "ar"]);

    [Fact]
    public void Format_NamedArguments_InEnglish_AreNotIsolated()
    {
        var text = Create().Format(new LocalizedText("Checkout.Added", new Dictionary<string, object>
        {
            ["product"] = "Milk",
            ["quantity"] = 1.5m,
        }));

        text.ShouldBe("Added Milk, 1.5 x");
    }

    [Fact]
    public void Format_Positional_UsesArguments() => Create().Format("Positional", 3, 7).ShouldBe("3 of 7");

    [Fact]
    public void Format_MissingPlaceholder_StaysVisibleAndIsLogged()
    {
        var text = Create().Format(new LocalizedText("Checkout.Added", new Dictionary<string, object> { ["product"] = "Milk" }));

        text.ShouldBe("Added Milk, {quantity} x");
        _logger.Warnings.ShouldContain(message => message.Contains("quantity", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", 1, "1 item")]
    [InlineData("en", 0, "0 items")]
    [InlineData("en", 2, "2 items")]
    [InlineData("ar", 0, "لا أصناف")]
    [InlineData("ar", 1, "صنف واحد")]
    [InlineData("ar", 2, "صنفان")]
    [InlineData("ar", 3, "⁦3⁩ أصناف")]
    [InlineData("ar", 11, "⁦11⁩ صنفًا")]
    [InlineData("ar", 100, "⁦100⁩ صنف")]
    public void Format_Plural_SelectsCategoryOfCurrentLanguage(string language, int count, string expected)
    {
        var service = Create();
        service.SetLanguage(language);

        service.Format(LocalizedText.Plural("Checkout.Items", count)).ShouldBe(expected);
    }

    [Fact]
    public void Format_Plural_ReselectsCategoryAfterLanguageSwitch()
    {
        var service = Create();
        var text = LocalizedText.Plural("Checkout.Items", 2);

        service.Format(text).ShouldBe("2 items");
        service.SetLanguage("ar");
        service.Format(text).ShouldBe("صنفان");
        service.SetLanguage("en");
        service.Format(text).ShouldBe("2 items");
    }

    [Fact]
    public void Format_Plural_MissingCategory_FallsBackToOther_AndLogs()
    {
        var strings = new DictionaryStringTable().Add("Cart.Lines.other", "{count} lines");
        var service = new LocalizationService(strings, _logger);
        service.SetLanguage("ar");

        service.Format(LocalizedText.Plural("Cart.Lines", 3)).ShouldBe("⁦3⁩ lines");
        _logger.Warnings.ShouldContain(message => message.Contains("Cart.Lines.few", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_HandlesEveryValueKind()
    {
        var service = Create();
        var error = Error.Create(ErrorCategory.Conflict, "Sale.PriceChanged", new Dictionary<string, object> { ["product"] = "Milk" });

        service.Render(null).ShouldBe(string.Empty);
        service.Render("Café au lait").ShouldBe("Café au lait");
        service.Render(LocalizedText.Of("Common.Save.Button")).ShouldBe("Save");
        service.Render(error).ShouldBe("Price of Milk changed");
        service.Render(ErrorCategory.Conflict).ShouldBe("Conflict");
        service.Render(12.5m).ShouldBe("12.5");
    }

    [Fact]
    public void Render_FollowsLanguageSwitch()
    {
        var service = Create();
        var text = LocalizedText.Of("Common.Save.Button");

        service.Render(text).ShouldBe("Save");
        service.SetLanguage("ar");
        service.Render(text).ShouldBe("حفظ");
        service.Render(ErrorCategory.Conflict).ShouldBe("تعارض");
    }

    private LocalizationService Create(bool allowPseudoLocales = false) => new(_strings, _logger, allowPseudoLocales);
}
