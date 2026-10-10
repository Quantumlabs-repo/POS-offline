using Microsoft.Extensions.Logging.Abstractions;
using YourPOS.Application.Messaging;
using YourPOS.Application.Settings;
using YourPOS.Infrastructure.Settings;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Settings;

/// <summary>
/// <see cref="GetDisplaySettingsQuery"/> against real PostgreSQL as <c>yourpos_app</c>: the seeded neutral defaults, an
/// updated currency (the Lebanese pound example of DATABASE.md §11) and sections that hold valid JSON objects with
/// unusable fields (the column CHECK guarantees an object, so field-level fallback is what can actually happen).
/// </summary>
public sealed class DisplaySettingsQueryTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seeded_defaults_load_as_neutral_usd()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var scope = db.CreateServices().Scope();

        var result = await scope.Get<IQueryHandler<GetDisplaySettingsQuery, DisplaySettingsDto>>().HandleAsync(new GetDisplaySettingsQuery(), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.StoreName.ShouldBeEmpty();
        result.Value.DefaultUiLanguage.ShouldBe("en");
        result.Value.Currency.ShouldBe(new CurrencyDisplayDto("USD", "$", CurrencySymbolPlacement.Prefix, 2, ".", ","));
    }

    [Fact]
    public async Task An_updated_store_and_currency_row_is_loaded()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""UPDATE pos.application_settings SET value = '{"name":"سوبرماركت النور","defaultUiLanguage":"ar"}'::jsonb WHERE key = 'store'""");
            await owner.ExecAsync("""
                UPDATE pos.application_settings
                SET value = '{"code":"LBP","symbol":"ل.ل.","symbolPosition":"suffix","minorUnits":0,"decimalSeparator":".","groupSeparator":","}'::jsonb
                WHERE key = 'currency'
                """);
        }

        await using var scope = db.CreateServices().Scope();
        var result = await scope.Get<IQueryHandler<GetDisplaySettingsQuery, DisplaySettingsDto>>().HandleAsync(new GetDisplaySettingsQuery(), Ct);

        result.Value.StoreName.ShouldBe("سوبرماركت النور");
        result.Value.DefaultUiLanguage.ShouldBe("ar");
        result.Value.Currency.ShouldBe(new CurrencyDisplayDto("LBP", "ل.ل.", CurrencySymbolPlacement.Suffix, 0, ".", ","));
    }

    [Fact]
    public async Task Unusable_fields_and_missing_sections_fall_back_without_throwing()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""UPDATE pos.application_settings SET value = '{"name":42,"defaultUiLanguage":"fr"}'::jsonb WHERE key = 'store'""");
            await owner.ExecAsync("""UPDATE pos.application_settings SET value = '{"code":"EUR","symbolPosition":"middle","minorUnits":9,"decimalSeparator":""}'::jsonb WHERE key = 'currency'""");
        }

        var logger = new CapturingLogger();
        await using var scope = db.CreateServices().Scope();
        var handler = new GetDisplaySettingsQueryHandler(scope.Context, logger);
        var result = await handler.HandleAsync(new GetDisplaySettingsQuery(), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.StoreName.ShouldBeEmpty();
        result.Value.DefaultUiLanguage.ShouldBe("en");
        result.Value.Currency.Code.ShouldBe("EUR");
        result.Value.Currency.SymbolPlacement.ShouldBe(CurrencySymbolPlacement.Prefix);
        result.Value.Currency.MinorUnits.ShouldBe(2);
        result.Value.Currency.DecimalSeparator.ShouldBe(".");
        logger.Warnings.ShouldBeGreaterThanOrEqualTo(4);
        logger.Messages.ShouldAllBe(message => !message.Contains("42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Missing_rows_use_the_neutral_defaults()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("DELETE FROM pos.application_settings WHERE key IN ('store', 'currency')");
        }

        await using var scope = db.CreateServices().Scope();
        var result = await scope.Get<IQueryHandler<GetDisplaySettingsQuery, DisplaySettingsDto>>().HandleAsync(new GetDisplaySettingsQuery(), Ct);

        result.Value.ShouldBe(DisplaySettingsDto.Neutral);
    }

    private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger<GetDisplaySettingsQueryHandler>
    {
        public List<string> Messages { get; } = [];

        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => NullLogger.Instance.BeginScope(state);

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == Microsoft.Extensions.Logging.LogLevel.Warning)
            {
                Warnings++;
            }

            Messages.Add(formatter(state, exception));
        }
    }
}
