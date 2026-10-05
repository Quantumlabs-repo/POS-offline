using System.Text.RegularExpressions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Common;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;
using YourPOS.Infrastructure.Errors;
using YourPOS.Infrastructure.Persistence.Records;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Constraints;

/// <summary>
/// The DATABASE.md §3 CHECK and unique constraints reject invalid rows written directly as yourpos_app (one test per
/// family). CHECK constraints are evaluated in name order, so each invalid row breaks exactly the rule under test.
/// </summary>
public sealed partial class ConstraintTests(PostgresFixture postgres)
{
    private const string InsertSale = """
        INSERT INTO pos.sales (id, sale_number, cash_session_id, cashier_user_id, customer_id, completed_at, business_date,
                               prices_include_tax, subtotal, discount_total, tax_total, total)
        VALUES (@id, @number, @session, @user, NULL, now(), current_date, @includeTax, @subtotal, @discount, @tax, @total)
        """;

    private const string InsertPayment = """
        INSERT INTO pos.payments (id, sale_id, method, amount, tendered_amount, reference)
        VALUES (gen_random_uuid(), @sale, @method, @amount, @tendered::numeric, @reference::text)
        """;

    private const string InsertMovement = """
        INSERT INTO pos.stock_movements (id, product_id, movement_type, quantity_change, quantity_after, unit_cost,
                                         sale_item_id, purchase_item_id, return_item_id, reason, user_id, occurred_at)
        VALUES (gen_random_uuid(), @product, @type, @change, 0, 0, @saleItem::uuid, NULL, NULL, @reason::text, @user, now())
        """;

    private const string InsertExpense = """
        INSERT INTO pos.expenses (id, expense_category_id, amount, expense_date, payment_source, cash_session_id, notes,
                                  created_by_user_id, created_at, voided_at, voided_by_user_id, void_reason)
        VALUES (@id, @category, 10, current_date, @source, @session::uuid, NULL, @user, now(), @voidedAt::timestamptz, @voidedBy::uuid, @voidReason::text)
        """;

    private const string InsertCashMovement = """
        INSERT INTO pos.cash_movements (id, cash_session_id, movement_type, amount, reason, expense_id, user_id, occurred_at)
        VALUES (gen_random_uuid(), @session, @type, 5, 'test', @expense::uuid, @user, now())
        """;

    private const string InsertCashSession = """
        INSERT INTO pos.cash_sessions (id, status, opened_by_user_id, opened_at, opening_amount, closed_by_user_id, closed_at,
                                       expected_amount, counted_amount, closing_note)
        VALUES (gen_random_uuid(), @status, @user, now(), 0, @closedBy::uuid, @closedAt::timestamptz, @expected::numeric, @counted::numeric, NULL)
        """;

    private const string InsertProduct = """
        INSERT INTO pos.products (id, name, search_name, sku, category_id, sale_unit, sale_price, average_cost, tax_rate_percent,
                                  min_stock, is_active, created_at, updated_at)
        VALUES (gen_random_uuid(), 'Raw', 'raw', @sku::text, NULL, @unit, 1, 0, 0, NULL, true, now(), now())
        """;

    private const string InsertPurchase = """
        INSERT INTO pos.purchases (id, purchase_number, supplier_id, supplier_invoice_ref, invoice_date, received_at, business_date,
                                   received_by_user_id, total_cost, notes)
        VALUES (gen_random_uuid(), @number, @supplier, @invoice::text, NULL, now(), current_date, @user, 0, NULL)
        """;

    private const string InsertAudit = """
        INSERT INTO pos.audit_logs (id, occurred_at, event_type, outcome, user_id, approver_user_id, session_id, entity_type,
                                    entity_id, metadata, correlation_id)
        VALUES (gen_random_uuid(), now(), @eventType, @outcome, NULL, NULL, NULL, NULL, NULL, NULL, NULL)
        """;

    [Fact]
    public async Task Sale_amount_rules()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var store = await db.CreateServices().SeedStoreAsync();
        await using var app = await db.OpenAppAsync();
        object Sale(long number, bool includeTax, decimal subtotal, decimal discount, decimal tax, decimal total) => new
        {
            id = Guid.CreateVersion7(), number, session = store.Session.Id, user = store.Owner.Id, includeTax, subtotal, discount, tax, total,
        };

        (await app.ExecAsync(InsertSale, Sale(1, false, 10m, 2m, 1m, 9m))).ShouldBe(1);
        (await app.ExecAsync(InsertSale, Sale(2, true, 10m, 2m, 1m, 8m))).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertSale, "ck_sales_total_formula", Sale(3, true, 10m, 2m, 1m, 9m));
        await app.ShouldViolateCheckAsync(InsertSale, "ck_sales_total_formula", Sale(3, false, 10m, 2m, 1m, 8m));
        await app.ShouldViolateCheckAsync(InsertSale, "ck_sales_discount_le_subtotal", Sale(3, false, 5m, 6m, 1m, 0m));
        await app.ShouldViolateCheckAsync(InsertSale, "ck_sales_amounts_nonneg", Sale(3, true, 5m, 6m, 0m, -1m));
        var duplicate = await app.ShouldViolateUniqueAsync(InsertSale, "ux_sales_sale_number", Sale(1, true, 1m, 0m, 0m, 1m));
        Sql.Translate(duplicate).ShouldBe(Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict), "document numbers have no user-facing mapping");
    }

    [Fact]
    public async Task Payment_tendered_and_reference_rules()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await using var app = await db.OpenAppAsync();
        object Payment(string method, decimal amount, decimal? tendered = null, string? reference = null)
            => new { sale = sale.Id, method, amount, tendered = (object?)tendered ?? DBNull.Value, reference = (object?)reference ?? DBNull.Value };

        (await app.ExecAsync(InsertPayment, Payment("CASH", 5m, 10m))).ShouldBe(1);
        (await app.ExecAsync(InsertPayment, Payment("CARD", 5m, reference: "APPROVAL-123"))).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_tendered_cash_only", Payment("CARD", 5m, 10m));
        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_tendered_ge_amount", Payment("CASH", 5m, 4m));
        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_reference_card_only", Payment("CASH", 5m, reference: "X"));
        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_reference_length", Payment("CARD", 5m, reference: new string('9', 21)));
        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_amount_positive", Payment("CARD", 0m));
        await app.ShouldViolateCheckAsync(InsertPayment, "ck_payments_method", Payment("CHEQUE", 5m));
    }

    [Fact]
    public async Task Stock_movement_sign_source_and_reason_rules()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        var saleItemId = sale.Items.Single().Id;
        await using var app = await db.OpenAppAsync();
        object Movement(string type, decimal change, Guid? saleItem = null, string? reason = null)
            => new { product = store.ProductA.Id, type, change, saleItem = (object?)saleItem ?? DBNull.Value, reason = (object?)reason ?? DBNull.Value, user = store.Owner.Id };

        (await app.ExecAsync(InsertMovement, Movement("ADJUSTMENT", -1m, reason: "count"))).ShouldBe(1);
        (await app.ExecAsync(InsertMovement, Movement("DAMAGE", -1m, reason: "broken"))).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_sign", Movement("DAMAGE", 1m, reason: "broken"));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_sign", Movement("INITIAL_STOCK", -1m));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_quantity_change_nonzero", Movement("ADJUSTMENT", 0m, reason: "zero"));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_source", Movement("SALE", -1m));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_source", Movement("ADJUSTMENT", -1m, saleItemId, "count"));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_reason", Movement("ADJUSTMENT", 1m));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_reason", Movement("DAMAGE", -1m, reason: "   "));
        await app.ShouldViolateCheckAsync(InsertMovement, "ck_stock_movements_movement_type", Movement("TRANSFER", 1m));

        // One movement per source line (no double posting); unmapped constraint → generic conflict.
        var doublePost = await app.ShouldViolateUniqueAsync(InsertMovement, "ux_stock_movements_sale_item_id", Movement("SALE", -1m, saleItemId));
        Sql.Translate(doublePost).Code.ShouldBe(ErrorCodes.ConcurrencyConflict);
    }

    [Fact]
    public async Task Cash_session_state_and_single_open_session()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await using var app = await db.OpenAppAsync();
        object Session(string status, bool closedFields, DateTimeOffset? closedAt = null) => new
        {
            status, user = store.Owner.Id,
            closedBy = closedFields ? store.Owner.Id : (object)DBNull.Value,
            closedAt = closedFields ? closedAt ?? DateTimeOffset.UtcNow.AddMinutes(1) : (object)DBNull.Value,
            expected = closedFields ? 0m : (object)DBNull.Value,
            counted = closedFields ? 0m : (object)DBNull.Value,
        };

        (await app.ExecAsync(InsertCashSession, Session("CLOSED", closedFields: true))).ShouldBe(1);
        await app.ShouldViolateCheckAsync(InsertCashSession, "ck_cash_sessions_state", Session("CLOSED", closedFields: false));
        await app.ShouldViolateCheckAsync(InsertCashSession, "ck_cash_sessions_state", Session("CLOSED", closedFields: true, DateTimeOffset.UtcNow.AddDays(-1)));
        // ck_cash_sessions_state (evaluated before ck_cash_sessions_status) already rejects any status but OPEN/CLOSED.
        await app.ShouldViolateCheckAsync(InsertCashSession, "ck_cash_sessions_state", Session("PAUSED", closedFields: false));

        // A second OPEN session (the seeded store already has one) → Cash.SessionAlreadyOpen.
        var second = await app.ShouldViolateUniqueAsync(InsertCashSession, "ux_cash_sessions_single_open", Session("OPEN", closedFields: false));
        Sql.Translate(second).ShouldBe(Error.Create(ErrorCategory.Conflict, PersistenceConflictCodes.CashSessionAlreadyOpen));

        // Through EF as well: opening a second session surfaces as a translated DbUpdateException.
        var exception = await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => services.OpenSessionAsync(store.Owner.Id));
        Sql.Translate(exception).Code.ShouldBe(PersistenceConflictCodes.CashSessionAlreadyOpen);
    }

    [Fact]
    public async Task Expense_drawer_session_and_void_all_or_none()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var category = await services.AddExpenseCategoryAsync();
        await using var app = await db.OpenAppAsync();
        object Expense(string source, Guid? session, bool voidedAt = false, bool voidedBy = false, string? reason = null) => new
        {
            id = Guid.CreateVersion7(), category = category.Id, source, session = (object?)session ?? DBNull.Value, user = store.Owner.Id,
            voidedAt = voidedAt ? DateTimeOffset.UtcNow : (object)DBNull.Value,
            voidedBy = voidedBy ? store.Owner.Id : (object)DBNull.Value,
            voidReason = (object?)reason ?? DBNull.Value,
        };

        (await app.ExecAsync(InsertExpense, Expense("CASH_DRAWER", store.Session.Id))).ShouldBe(1);
        (await app.ExecAsync(InsertExpense, Expense("OTHER", null))).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_drawer_session", Expense("CASH_DRAWER", null));
        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_drawer_session", Expense("OTHER", store.Session.Id));
        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_payment_source", Expense("BANK", null));
        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_void_all_or_none", Expense("OTHER", null, voidedAt: true));
        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_void_all_or_none", Expense("OTHER", null, voidedAt: true, voidedBy: true));
        await app.ShouldViolateCheckAsync(InsertExpense, "ck_expenses_void_all_or_none", Expense("OTHER", null, voidedAt: true, voidedBy: true, reason: " "));
        (await app.ExecAsync(InsertExpense, Expense("OTHER", null, voidedAt: true, voidedBy: true, reason: "typo"))).ShouldBe(1);
    }

    [Fact]
    public async Task Cash_movement_expense_link_and_one_payout_per_expense()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var category = await services.AddExpenseCategoryAsync();
        var expenseId = Guid.CreateVersion7();
        await using var app = await db.OpenAppAsync();
        await app.ExecAsync(InsertExpense, new
        {
            id = expenseId, category = category.Id, source = "CASH_DRAWER", session = store.Session.Id, user = store.Owner.Id,
            voidedAt = DBNull.Value, voidedBy = DBNull.Value, voidReason = DBNull.Value,
        });
        object Movement(string type, Guid? expense) => new { session = store.Session.Id, type, expense = (object?)expense ?? DBNull.Value, user = store.Owner.Id };

        (await app.ExecAsync(InsertCashMovement, Movement("CASH_IN", null))).ShouldBe(1);
        (await app.ExecAsync(InsertCashMovement, Movement("EXPENSE_PAYOUT", expenseId))).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertCashMovement, "ck_cash_movements_expense_link", Movement("EXPENSE_PAYOUT", null));
        await app.ShouldViolateCheckAsync(InsertCashMovement, "ck_cash_movements_expense_link", Movement("CASH_OUT", expenseId));
        await app.ShouldViolateCheckAsync(InsertCashMovement, "ck_cash_movements_movement_type", Movement("REFUND", null));
        await app.ShouldViolateUniqueAsync(InsertCashMovement, "ux_cash_movements_expense_id_type", Movement("EXPENSE_PAYOUT", expenseId));
    }

    [Fact]
    public async Task Barcode_format_and_store_wide_uniqueness()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Scanned", 1m, null, "5901234123457");
        await using var app = await db.OpenAppAsync();
        const string insert = "INSERT INTO pos.barcodes (id, product_id, code, created_at) VALUES (gen_random_uuid(), @product, @code, now())";

        await app.ShouldViolateCheckAsync(insert, "ck_barcodes_code_format", new { product = product.Id, code = " 123" });
        await app.ShouldViolateCheckAsync(insert, "ck_barcodes_code_format", new { product = product.Id, code = "" });
        await app.ShouldViolateCheckAsync(insert, "ck_barcodes_code_format", new { product = product.Id, code = new string('1', 65) });

        // Review A5: control characters (a CR/TAB scanner suffix, a stray BEL) are rejected even inside the value,
        // which btrim (spaces only) would not catch.
        foreach (var code in new[] { "5901234123458\r", "59012\t34123458", "\u00075901234123458", "5901234\n123458" })
        {
            await app.ShouldViolateCheckAsync(insert, "ck_barcodes_code_format", new { product = product.Id, code });
        }

        (await app.ExecAsync(insert, new { product = product.Id, code = "ABC-123_x/7" })).ShouldBe(1);

        var duplicate = await app.ShouldViolateUniqueAsync(insert, "ux_barcodes_code", new { product = product.Id, code = "5901234123457" });
        Sql.Translate(duplicate).ShouldBe(Error.Create(ErrorCategory.Conflict, PersistenceConflictCodes.DuplicateBarcode));

        // Through EF: another product with the same code.
        var exception = await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(
            () => services.AddProductAsync("Other", 1m, null, "5901234123457"));
        Sql.Translate(exception).Code.ShouldBe(PersistenceConflictCodes.DuplicateBarcode);
    }

    [Fact]
    public async Task Sku_is_unique_case_insensitively_and_optional()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ExecAsync(InsertProduct, new { sku = "ABC-1", unit = "EACH" })).ShouldBe(1);
        (await app.ExecAsync(InsertProduct, new { sku = DBNull.Value, unit = "EACH" })).ShouldBe(1);
        (await app.ExecAsync(InsertProduct, new { sku = DBNull.Value, unit = "KG" })).ShouldBe(1);

        var duplicate = await app.ShouldViolateUniqueAsync(InsertProduct, "ux_products_sku_ci", new { sku = "abc-1", unit = "EACH" });
        Sql.Translate(duplicate).Code.ShouldBe(PersistenceConflictCodes.DuplicateSku);
        await app.ShouldViolateCheckAsync(InsertProduct, "ck_products_sku_length", new { sku = "", unit = "EACH" });
        await app.ShouldViolateCheckAsync(InsertProduct, "ck_products_sale_unit", new { sku = DBNull.Value, unit = "BOX" });
    }

    [Fact]
    public async Task Case_insensitive_names_are_unique()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await services.AddOwnerAsync("Admin");
        await services.AddCategoryAsync("Drinks");
        await services.AddSupplierAsync("ACME");
        await services.AddExpenseCategoryAsync("Rent");

        Sql.Translate(await Should.ThrowAsync<Exception>(() => services.AddCategoryAsync("DRINKS"))).Code.ShouldBe(PersistenceConflictCodes.DuplicateCategoryName);
        Sql.Translate(await Should.ThrowAsync<Exception>(() => services.AddSupplierAsync("acme"))).Code.ShouldBe(PersistenceConflictCodes.DuplicateSupplierName);
        Sql.Translate(await Should.ThrowAsync<Exception>(() => services.AddExpenseCategoryAsync("rent"))).Code.ShouldBe(PersistenceConflictCodes.DuplicateExpenseCategoryName);
        Sql.Translate(await Should.ThrowAsync<Exception>(() => services.AddOwnerAsync("admin"))).Code.ShouldBe(PersistenceConflictCodes.DuplicateUsername);

        await using var owner = await db.OpenOwnerAsync();
        var role = await owner.ShouldViolateUniqueAsync(
            "INSERT INTO pos.roles (id, name, is_system, created_at, updated_at) VALUES (gen_random_uuid(), 'OWNER', false, now(), now())",
            "ux_roles_name_ci");
        Sql.Translate(role).Code.ShouldBe(PersistenceConflictCodes.DuplicateRoleName);
    }

    [Fact]
    public async Task Supplier_invoice_reference_is_unique_per_supplier_case_insensitively()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        var acme = await services.AddSupplierAsync("ACME");
        var other = await services.AddSupplierAsync("Other");
        await using var app = await db.OpenAppAsync();
        object Purchase(long number, Guid supplier, string? invoice) => new { number, supplier, invoice = (object?)invoice ?? DBNull.Value, user = owner.Id };

        (await app.ExecAsync(InsertPurchase, Purchase(1, acme.Id, "INV-1"))).ShouldBe(1);
        (await app.ExecAsync(InsertPurchase, Purchase(2, other.Id, "inv-1"))).ShouldBe(1);
        (await app.ExecAsync(InsertPurchase, Purchase(3, acme.Id, null))).ShouldBe(1);
        (await app.ExecAsync(InsertPurchase, Purchase(4, acme.Id, null))).ShouldBe(1);

        var duplicate = await app.ShouldViolateUniqueAsync(InsertPurchase, "ux_purchases_supplier_id_invoice_ref", Purchase(5, acme.Id, "inv-1"));
        Sql.Translate(duplicate).Code.ShouldBe(PersistenceConflictCodes.DuplicateSupplierInvoice);
        await app.ShouldViolateUniqueAsync(InsertPurchase, "ux_purchases_purchase_number", Purchase(1, acme.Id, "INV-2"));
    }

    [Fact]
    public async Task Document_counter_must_stay_positive()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        await app.ShouldViolateCheckAsync("UPDATE pos.document_counters SET next_number = 0 WHERE document_type = 'SALE'", "ck_document_counters_next_number_positive");

        await using var owner = await db.OpenOwnerAsync();
        await owner.ShouldViolateCheckAsync("INSERT INTO pos.document_counters (document_type, prefix, next_number) VALUES ('INVOICE', 'I', 1)", "ck_document_counters_document_type");
        await owner.ShouldViolateCheckAsync(
            "INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at) VALUES (gen_random_uuid(), 'SALE', 5, 4, 'RESTORE', now())",
            "ck_document_number_retirements_range");
        await owner.ShouldViolateCheckAsync(
            "INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at) VALUES (gen_random_uuid(), 'SALE', 1, 4, 'MANUAL', now())",
            "ck_document_number_retirements_reason");
    }

    [Fact]
    public async Task Audit_event_type_format_and_outcome()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ExecAsync(InsertAudit, new { eventType = "sale.receipt_reprinted", outcome = "SUCCESS" })).ShouldBe(1);
        (await app.ExecAsync(InsertAudit, new { eventType = "cash_drawer.opened", outcome = "DENIED" })).ShouldBe(1);
        foreach (var invalid in new[] { "Sale.Completed", "sale", "sale.completed.twice", "sale.", "sale-x.completed", "sale..completed" })
        {
            await app.ShouldViolateCheckAsync(InsertAudit, "ck_audit_logs_event_type_format", new { eventType = invalid, outcome = "SUCCESS" });
        }

        await app.ShouldViolateCheckAsync(InsertAudit, "ck_audit_logs_outcome", new { eventType = "sale.completed", outcome = "MAYBE" });
    }

    [Fact]
    public async Task Json_columns_must_hold_objects_and_single_row_tables_stay_single()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        await using var app = await db.OpenAppAsync();

        await app.ShouldViolateCheckAsync("UPDATE pos.application_settings SET value = '[1]'::jsonb WHERE key = 'store'", "ck_application_settings_value_object");
        await app.ShouldViolateCheckAsync(
            "INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, cash_session_id, payload, payload_version, updated_at) VALUES ('main', gen_random_uuid(), @user, NULL, '\"x\"'::jsonb, 1, now())",
            "ck_checkout_drafts_payload_object", new { user = owner.Id });
        await app.ShouldViolateCheckAsync(
            "INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, cash_session_id, payload, payload_version, updated_at) VALUES ('pos2', gen_random_uuid(), @user, NULL, '{}'::jsonb, 1, now())",
            "ck_checkout_drafts_terminal_id", new { user = owner.Id });
        await app.ShouldViolateCheckAsync(
            "INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, cash_session_id, payload, payload_version, updated_at) VALUES ('main', gen_random_uuid(), @user, NULL, '{}'::jsonb, 0, now())",
            "ck_checkout_drafts_payload_version_positive", new { user = owner.Id });
        await app.ShouldViolateCheckAsync(
            "INSERT INTO pos.owner_recovery (id, code_hash, failed_attempt_count, locked_until, created_at) VALUES (false, 'h', 0, NULL, now())",
            "ck_owner_recovery_single_row");
        await app.ShouldViolateCheckAsync(
            "INSERT INTO pos.license_information (id, license_id, licensee_name, business_name, edition, valid_from, expires_at, allowed_checkout_count, last_refreshed_at) VALUES (false, 'L', 'N', 'B', 'E', now(), now(), 1, now())",
            "ck_license_information_single_row");
    }

    /// <summary>Every enum CHECK lists exactly the Domain's UPPER_SNAKE codes (DATABASE.md §2.4).</summary>
    [Fact]
    public async Task Enum_checks_list_exactly_the_domain_codes()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();
        (string Constraint, IReadOnlyList<string> Codes)[] expectations =
        [
            ("ck_products_sale_unit", EnumCode.AllCodes<SaleUnit>()),
            ("ck_sale_items_sale_unit", EnumCode.AllCodes<SaleUnit>()),
            ("ck_stock_movements_movement_type", EnumCode.AllCodes<StockMovementType>()),
            ("ck_payments_method", EnumCode.AllCodes<PaymentMethod>()),
            ("ck_returns_refund_method", EnumCode.AllCodes<RefundMethod>()),
            ("ck_expenses_payment_source", EnumCode.AllCodes<PaymentSource>()),
            ("ck_cash_sessions_status", EnumCode.AllCodes<CashSessionStatus>()),
            ("ck_cash_movements_movement_type", EnumCode.AllCodes<CashMovementType>()),
            ("ck_document_counters_document_type", EnumCode.AllCodes<DocumentKind>()),
            ("ck_audit_logs_outcome", EnumCode.AllCodes<AuditOutcome>()),
            ("ck_document_number_retirements_reason", EnumCode.AllCodes<DocumentNumberRetirementReason>()),
        ];

        foreach (var (constraint, codes) in expectations)
        {
            var definition = await owner.ScalarAsync<string>(
                "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = @constraint AND connamespace = 'pos'::regnamespace",
                new { constraint });
            definition.ShouldNotBeNull(constraint);
            QuotedCode().Matches(definition).Select(match => match.Groups[1].Value).ShouldBe(codes, ignoreOrder: true, constraint);
        }
    }

    [GeneratedRegex("'([A-Z_]+)'")]
    private static partial Regex QuotedCode();
}
