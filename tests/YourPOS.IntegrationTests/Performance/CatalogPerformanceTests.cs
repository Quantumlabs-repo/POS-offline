using System.Diagnostics;
using System.Globalization;
using NpgsqlTypes;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Domain.Search;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Performance;

/// <summary>
/// N2 / N3 at catalog scale (ROADMAP Phase 5 exit criteria): 50 000 products (half Arabic names with mixed alef / taa
/// marbuta / diacritic spellings, half Latin), 1–2 barcodes each, SKUs, categories and stock rows, bulk-loaded with
/// binary COPY (<c>search_name</c> computed by the Domain <see cref="SearchTextNormalizer"/>), then ANALYZE. Measured
/// through the full dispatcher pipeline (one DI scope per call, Manager session): barcode lookup p95 ≤ 20 ms, product
/// search p95 ≤ 200 ms. The numbers are written to the test output.
/// </summary>
public sealed class CatalogPerformanceTests(PostgresFixture postgres)
{
    private const int ProductCount = 50_000;
    private const int CategoryCount = 24;
    private const int WarmupCalls = 20;
    private const int MeasuredCalls = 300;
    private const double BarcodeP95LimitMs = 20;
    private const double SearchP95LimitMs = 200;

    private static readonly string[] ArabicItems =
    [
        "حليب كامل الدسم", "قهوة عربية", "شاي أخضر", "أرز بسمتي", "سكر أبيض", "زيت زيتون", "خبز عربي", "جبنة بيضاء", "لبنة",
        "عصير برتقال", "مياه معدنية", "معكرونة", "طحين", "عدس أحمر", "حمص حب", "فول مدمس", "تمر مجدول", "عسل طبيعي",
        "شوكولاتة بالحليب", "بسكويت", "صابون", "شامبو", "منظف أرضيات", "مناديل ورقية", "ماء ورد", "مربى مشمش", "حلاوة طحينية",
        "إسفنج", "آيس كريم", "قمر الدين", "مستكة", "معمول بالتمر", "كعك", "زعتر", "سماق", "بهارات مشكلة",
    ];

    private static readonly string[] ArabicBrands =
        ["الأصيل", "النخيل", "الإمارات", "البركة", "الريف", "الوادي", "آل سعيد", "الأرز", "إنعام", "الهدى", "المدينة", "الواحة"];

    private static readonly string[] ArabicSizes = ["٢٥٠ غرام", "٥٠٠ غرام", "١ كيلو", "١ لتر", "٢ لتر", "عبوة عائلية", "حجم صغير", "علبة"];

    private static readonly string[] LatinItems =
    [
        "Whole Milk", "Arabic Coffee", "Green Tea", "Basmati Rice", "White Sugar", "Olive Oil", "Pita Bread", "White Cheese",
        "Labneh", "Orange Juice", "Mineral Water", "Pasta", "Flour", "Red Lentils", "Chickpeas", "Fava Beans", "Medjool Dates",
        "Natural Honey", "Milk Chocolate", "Biscuits", "Hand Soap", "Shampoo", "Floor Cleaner", "Paper Tissues", "Rose Water",
        "Apricot Jam", "Tahini Halva", "Sponge", "Ice Cream", "Za'atar", "Sumac", "Mixed Spices",
    ];

    private static readonly string[] LatinBrands =
        ["Golden Valley", "Sunrise", "Alpine", "Royal", "Fresh Farm", "Blue Sky", "Green Leaf", "Cedar", "Oasis", "Harvest", "Prime", "Nova"];

    private static readonly string[] LatinSizes = ["250g", "500g", "1kg", "1L", "2L", "6x330ml", "Family Pack", "Mini"];

    /// <summary>Search terms: Latin words, Arabic words incl. variant spellings, SKU fragments and 2-character terms.</summary>
    private static readonly string[] SearchTerms =
    [
        "milk", "Coffee", "basmati", "olive oil", "honey", "golden valley", "CHOC", "tissues", "spices", "jam",
        "قهوة", "قهوه", "قَهْوَة", "ارز", "أرز", "إنعام", "انعام", "مستكة", "مستكه", "زيت زيتون", "حلاوه", "آيس", "ايس كريم", "الاصيل",
        "SKU-01234", "sku-4999", "U-0777", "SKU-12",
        "ro", "Al", "آل", "ان", "Gr", "Pr",
    ];

    [Fact]
    public async Task Barcode_lookup_and_search_meet_their_p95_targets_at_50k_products()
    {
        var output = TestContext.Current.TestOutputHelper;
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);

        var seedWatch = Stopwatch.StartNew();
        var barcodes = await SeedAsync(db);
        output?.WriteLine($"Seeded {ProductCount} products / {barcodes.Count} barcodes with COPY + ANALYZE in {seedWatch.ElapsedMilliseconds} ms.");

        var random = new Random(20261006);
        for (var i = 0; i < WarmupCalls; i++)
        {
            await host.QueryOkAsync(new FindProductByBarcodeQuery(barcodes[random.Next(barcodes.Count)]));
            await host.QueryOkAsync(new SearchProductsQuery(SearchTerms[i % SearchTerms.Length]));
        }

        var barcodeTimes = new double[MeasuredCalls];
        for (var i = 0; i < MeasuredCalls; i++)
        {
            var code = barcodes[random.Next(barcodes.Count)];
            var watch = Stopwatch.StartNew();
            var found = await host.QueryAsync(new FindProductByBarcodeQuery(code));
            barcodeTimes[i] = watch.Elapsed.TotalMilliseconds;
            found.IsSuccess.ShouldBeTrue(found.Error?.ToString());
            found.Value.Barcode.ShouldBe(code);
        }

        var searchTimes = new double[MeasuredCalls];
        var totalRows = 0;
        for (var i = 0; i < MeasuredCalls; i++)
        {
            var term = SearchTerms[random.Next(SearchTerms.Length)];
            var watch = Stopwatch.StartNew();
            var found = await host.QueryAsync(new SearchProductsQuery(term));
            searchTimes[i] = watch.Elapsed.TotalMilliseconds;
            found.IsSuccess.ShouldBeTrue(found.Error?.ToString());
            found.Value.ShouldNotBeEmpty($"term '{term}' should match the seeded catalog");
            totalRows += found.Value.Count;
        }

        var barcode = Percentiles.Of(barcodeTimes);
        var search = Percentiles.Of(searchTimes);
        output?.WriteLine($"FindProductByBarcodeQuery x{MeasuredCalls}: {barcode}");
        output?.WriteLine($"SearchProductsQuery x{MeasuredCalls}: {search} (avg {totalRows / (double)MeasuredCalls:F1} rows)");

        barcode.P95.ShouldBeLessThanOrEqualTo(BarcodeP95LimitMs, $"N2 barcode lookup p95 ({barcode})");
        search.P95.ShouldBeLessThanOrEqualTo(SearchP95LimitMs, $"N3 product search p95 ({search})");
    }

    /// <summary>Bulk-loads the catalog on the owner connection; returns every barcode.</summary>
    private static async Task<List<string>> SeedAsync(TestDatabase db)
    {
        var ct = TestContext.Current.CancellationToken;
        var random = new Random(42);
        var now = FakeClock.Start;
        var categoryIds = Enumerable.Range(0, CategoryCount).Select(_ => Guid.CreateVersion7()).ToArray();
        var productIds = Enumerable.Range(0, ProductCount).Select(_ => Guid.CreateVersion7()).ToArray();
        var barcodes = new List<string>(ProductCount * 3 / 2);

        await using var owner = await db.OpenOwnerAsync();
        await using (var writer = await owner.BeginBinaryImportAsync(
            "COPY pos.categories (id, name, is_active, created_at, updated_at) FROM STDIN (FORMAT BINARY)", ct))
        {
            for (var i = 0; i < CategoryCount; i++)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(categoryIds[i], NpgsqlDbType.Uuid, ct);
                await writer.WriteAsync(i % 2 == 0 ? $"Category {i}" : $"قسم {i}", NpgsqlDbType.Text, ct);
                await writer.WriteAsync(true, NpgsqlDbType.Boolean, ct);
                await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
                await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
            }

            await writer.CompleteAsync(ct);
        }

        await using (var writer = await owner.BeginBinaryImportAsync("""
            COPY pos.products (id, name, search_name, sku, category_id, sale_unit, sale_price, average_cost, tax_rate_percent,
                               min_stock, is_active, created_at, updated_at) FROM STDIN (FORMAT BINARY)
            """, ct))
        {
            for (var i = 0; i < ProductCount; i++)
            {
                var name = i % 2 == 0 ? ArabicName(random) : LatinName(random);
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(productIds[i], NpgsqlDbType.Uuid, ct);
                await writer.WriteAsync(name, NpgsqlDbType.Text, ct);
                await writer.WriteAsync(SearchTextNormalizer.Normalize(name), NpgsqlDbType.Text, ct);
                await writer.WriteAsync($"SKU-{i:D5}", NpgsqlDbType.Text, ct);
                await writer.WriteAsync(categoryIds[random.Next(CategoryCount)], NpgsqlDbType.Uuid, ct);
                await writer.WriteAsync("EACH", NpgsqlDbType.Text, ct);
                await writer.WriteAsync(Math.Round((decimal)(random.NextDouble() * 50) + 0.25m, 2), NpgsqlDbType.Numeric, ct);
                await writer.WriteAsync(Math.Round((decimal)(random.NextDouble() * 30), 4), NpgsqlDbType.Numeric, ct);
                await writer.WriteAsync(0m, NpgsqlDbType.Numeric, ct);
                if (i % 7 == 0)
                {
                    await writer.WriteAsync((decimal)random.Next(1, 20), NpgsqlDbType.Numeric, ct);
                }
                else
                {
                    await writer.WriteNullAsync(ct);
                }

                await writer.WriteAsync(i % 50 != 0, NpgsqlDbType.Boolean, ct);
                await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
                await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
            }

            await writer.CompleteAsync(ct);
        }

        await using (var writer = await owner.BeginBinaryImportAsync(
            "COPY pos.barcodes (id, product_id, code, created_at) FROM STDIN (FORMAT BINARY)", ct))
        {
            for (var i = 0; i < ProductCount; i++)
            {
                var codes = i % 2 == 0
                    ? new[] { Ean13("200", i) }
                    : [Ean13("200", i), Ean13("300", i)];
                foreach (var code in codes)
                {
                    await writer.StartRowAsync(ct);
                    await writer.WriteAsync(Guid.CreateVersion7(), NpgsqlDbType.Uuid, ct);
                    await writer.WriteAsync(productIds[i], NpgsqlDbType.Uuid, ct);
                    await writer.WriteAsync(code, NpgsqlDbType.Text, ct);
                    await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
                    barcodes.Add(code);
                }
            }

            await writer.CompleteAsync(ct);
        }

        await using (var writer = await owner.BeginBinaryImportAsync(
            "COPY pos.inventory_items (product_id, quantity_on_hand, updated_at) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var productId in productIds)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(productId, NpgsqlDbType.Uuid, ct);
                await writer.WriteAsync((decimal)random.Next(0, 120), NpgsqlDbType.Numeric, ct);
                await writer.WriteAsync(now, NpgsqlDbType.TimestampTz, ct);
            }

            await writer.CompleteAsync(ct);
        }

        await owner.ExecAsync("ANALYZE pos.categories; ANALYZE pos.products; ANALYZE pos.barcodes; ANALYZE pos.inventory_items;");
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pos.products")).ShouldBe(ProductCount);
        return barcodes;
    }

    /// <summary>"brand item size" with random but equivalent spellings (alef forms, taa marbuta / heh, tatweel, harakat).</summary>
    private static string ArabicName(Random random)
    {
        var name = $"{ArabicBrands[random.Next(ArabicBrands.Length)]} {ArabicItems[random.Next(ArabicItems.Length)]} {ArabicSizes[random.Next(ArabicSizes.Length)]}";
        var builder = new System.Text.StringBuilder(name.Length + 4);
        foreach (var c in name)
        {
            var roll = random.Next(100);
            builder.Append(c switch
            {
                'أ' or 'إ' or 'آ' when roll < 30 => 'ا',
                'ا' when roll < 10 => 'أ',
                'ة' when roll < 40 => 'ه',
                'ى' when roll < 40 => 'ي',
                _ => c,
            });
            if (c is >= 'ب' and <= 'ي' && roll is >= 97)
            {
                builder.Append(roll == 99 ? 'ـ' : 'َ'); // an occasional tatweel or fatha
            }
        }

        return builder.ToString();
    }

    private static string LatinName(Random random)
    {
        var name = $"{LatinBrands[random.Next(LatinBrands.Length)]} {LatinItems[random.Next(LatinItems.Length)]} {LatinSizes[random.Next(LatinSizes.Length)]}";
        return random.Next(10) == 0 ? name.ToUpperInvariant() : name;
    }

    /// <summary>A valid EAN-13: <paramref name="prefix"/> + zero-padded index + check digit.</summary>
    private static string Ean13(string prefix, int index)
    {
        var body = prefix + index.ToString("D9", CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (body[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return body + ((10 - (sum % 10)) % 10).ToString(CultureInfo.InvariantCulture);
    }

    private sealed record Percentiles(double P50, double P95, double P99, double Max)
    {
        public static Percentiles Of(double[] samples)
        {
            var sorted = samples.Order().ToArray();
            return new Percentiles(At(sorted, 0.50), At(sorted, 0.95), At(sorted, 0.99), sorted[^1]);
        }

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"p50 {P50:F2} ms, p95 {P95:F2} ms, p99 {P99:F2} ms, max {Max:F2} ms");

        // Nearest-rank percentile.
        private static double At(double[] sorted, double fraction)
            => sorted[Math.Clamp((int)Math.Ceiling(fraction * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}
