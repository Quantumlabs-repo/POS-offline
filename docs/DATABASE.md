# YourPOS — Database Model (Phase 0)

Status: Phase 0 design, implemented by the Phase 2 initial migration (§15a). Phase 0 decisions D1–D17, review fixes R1–R22 and owner decisions U1–U14 (2026-09-30) applied; U10–U14 here: machine-local hardware settings (§11), audited cart cancel/void (§9), draft ownership (§3.4), Owner-only average-cost correction (§3.1, §7.5, §9).
Owner: Database agent. Governing spec: `CLAUDE.md` (§2, §8, §30–32, §42). Must stay consistent with the Phase 0 shared baseline.
Related: `ARCHITECTURE.md` (modules, pipeline, transaction boundaries), `SECURITY.md` (credentials, role passwords, PostgreSQL binding, permission matrix), `LICENSING.md` (authoritative license and anti-rollback state), `BACKUP-RESTORE.md`, `DEPLOYMENT.md` (provisioning, upgrade flow).

---

## 1. Scope and principles

- One local PostgreSQL (17+) database named `yourpos`, reached through Npgsql + EF Core (`Npgsql.EntityFrameworkCore.PostgreSQL`) with `EFCore.NamingConventions` (snake_case).
- V1 has a single checkout. The schema is still transactionally correct under concurrency (row locks, atomic increments, unique constraints) so that future LAN multi-terminal use (§42) needs additions, not redesign.
- Fields exist only when a V1 requirement uses them (§8). Every column below has a V1 consumer: a screen, receipt, report, rule, or audit.
- Financial and inventory history is immutable. Corrections are new rows (returns, adjustment movements, voids), never edits (§31, §32).
- The database enforces what it can cheaply and unambiguously enforce: keys, FKs, uniqueness, CHECKs, privileges. The application enforces rules that need settings or cross-row logic. Integration tests cover both layers.

---

## 2. Conventions

### 2.1 Naming

| Object | Convention | Example |
|---|---|---|
| Schema | `pos` (dedicated, owned by `yourpos_owner`) | `pos.sales` |
| Tables | plural snake_case | `sale_items`, `stock_movements` |
| Columns | snake_case. FK = `<entity>_id`. Timestamps end in `_at`. Calendar dates end in `_date`. Booleans start with `is_`/`must_` or are a clear state word (`restocked`). | `cashier_user_id`, `completed_at`, `business_date` |
| Primary key | `pk_<table>` | `pk_sales` |
| Foreign key | `fk_<table>_<referenced>_<column>` | `fk_sale_items_sales_sale_id` |
| Unique | `ux_<table>_<cols>` | `ux_barcodes_code` |
| Index | `ix_<table>_<cols>` | `ix_sales_business_date` |
| Check | `ck_<table>_<rule>` | `ck_sale_items_quantity_positive` |
| Sequence | none named in V1: identity columns only (`stock_movements.seq`); document numbers use the `document_counters` table (§6, U2) | — |

Why a dedicated `pos` schema rather than `public`: ownership and grants are explicit, the dump and restore scope is unambiguous, and `search_path` is fixed per role (`pos`).

**Extensions live in a separate schema `ext` (R2).** The initial migration runs `CREATE SCHEMA ext; CREATE EXTENSION pg_trgm SCHEMA ext;` as `yourpos_owner` (`pg_trgm` is a trusted extension, so the database owner may create it without superuser). Keeping extension objects out of `pos` means a `--schema=pos` dump contains no extension objects, and restore can reject any `CREATE EXTENSION` in a dump (`SECURITY.md` §14.4). Every reference to a `pg_trgm` object is **schema-qualified** (`ext.gin_trgm_ops` in index definitions; `ext.similarity(…)` / `OPERATOR(ext.%)` if a query ever uses them), so neither the schema, the dump nor the queries depend on `search_path`. `yourpos_app` has `USAGE` on `ext` (§13.1).

### 2.2 Key types

- **Primary keys:** `uuid`, UUIDv7, generated in the application with `Guid.CreateVersion7()` before insert. There are no DB defaults for PKs. UUIDv7 is time-ordered, so B-tree insert locality stays good, and IDs are safe to generate on several terminals later.
- **Documented exceptions:**
  - `permissions.code` (`text`) is the PK. Permissions are seeded reference data with stable string identifiers that code references directly, so a surrogate UUID adds nothing.
  - `license_information.id` and `owner_recovery.id` are single-row tables keyed by `boolean` (`CHECK (id)`).
  - `application_settings.key` (`text`) is the PK (§11).
  - `inventory_items.product_id` is the PK (shared-key 1:1 with `products`, and itself a UUIDv7).
- **Seeded rows** (system roles) use fixed, hard-coded UUID constants so that migrations and code agree.
- **Document numbers** (sale, purchase, return) are `bigint` values from the gapless, row-locked `document_counters` table (§6, U2), never from sequences. The app formats them for display (`S-000123`, `P-000045`, `R-000009`) with Western digits.

### 2.3 Value types

| Kind | PostgreSQL | C# | Notes |
|---|---|---|---|
| Money | `numeric(19,4)` | `decimal` | Never `float`/`double`/`money`. Persisted values are already rounded to the currency's minor units (0–3). The extra scale holds unit costs. |
| Quantity | `numeric(18,3)` | `decimal` | Supports weighed goods. `EACH` products require integral quantities (application rule). |
| Percentage | `numeric(7,4)` | `decimal` | Tax rates, e.g. `11.0000`. `CHECK (x >= 0 AND x <= 100)`. |
| Timestamp | `timestamptz` | `DateTimeOffset` (UTC) | Always UTC. The value comes from the injected `IClock`. There are **no `DEFAULT now()`** on business timestamps, because one time source (the app clock that licensing also watches) avoids two clocks disagreeing. Columns are `NOT NULL` where required. |
| Business date | `date` | `DateOnly` | Store-local calendar date, derived from the UTC instant and the configured store time zone **at write time**, then stored. Reports group by it, and a later time-zone change does not reshuffle history. |
| Text | `text` | `string` | Length limits are enforced by application validators, plus `CHECK (char_length(x) <= n)` on user-entered identifiers (username, SKU, barcode). |
| Structured config/metadata | `jsonb` | typed records | Only `application_settings.value`, `audit_logs.metadata` and `checkout_drafts.payload` (U4). |
| Normalized search text | `text` | `string` | `search_name` columns, written by the application from `SearchTextNormalizer` (§3.1, U1). |

**Rounding** follows the baseline. Each line amount is rounded to the currency minor units with `MidpointRounding.AwayFromZero`. Document totals are the sum of the rounded lines. The DB stores the rounded values. It does not re-round, and it does not CHECK rounding, because that would need the minor-units setting.

### 2.4 Enumerations: `text` + `CHECK`, not PostgreSQL `ENUM`

Every enumerated column is `text` with a `CHECK (col IN (...))` constraint. EF maps it to C# enums through a string value converter that writes UPPER_SNAKE values such as `SALE` and `CASH`.

Why this is more migration-friendly:
- **Removing or renaming a value:** PostgreSQL enums cannot drop a value. That takes a type rebuild plus a rewrite of every dependent column. With a CHECK, the migration is drop constraint, `UPDATE`, add constraint, all transactional.
- **Adding a value:** `ALTER TYPE ... ADD VALUE` cannot be used inside the same transaction that adds it, which complicates EF's per-migration transactions. Adding a value to a CHECK is fully transactional.
- **Dumps and support:** values are self-describing in dumps, ad-hoc queries, and reports. The storage cost of `text` is irrelevant at single-store volume.
- **EF:** there is no need for `MapEnum` or type-mapping registration on the Npgsql data source, and no need to reload types after a migration.

### 2.5 Master data: deactivate, never delete

Master data (`products`, `categories`, `customers`, `suppliers`, `expense_categories`, `users`) has `is_active boolean NOT NULL`. Deactivated rows are hidden from pickers and the checkout, but they stay referenced by history. The app role has **no DELETE privilege** on these tables (§13).

Rows that may be deleted are ones that no history references: `barcodes` (unassigning a barcode) and `role_permissions` (editing a role).

### 2.6 Foreign keys

- The default is `ON DELETE RESTRICT` (EF `DeleteBehavior.Restrict`), set explicitly on every FK. Financial and inventory history must never cascade-delete.
- The only exception is `role_permissions.role_id` → `roles`, with `ON DELETE CASCADE`. V1 never deletes roles (only the three system roles exist); the cascade only matters if custom roles are introduced later. Permission links are configuration data, not history.
- Every FK column is indexed. PostgreSQL does not index FKs automatically, and RESTRICT checks and joins need them.

### 2.7 Optimistic concurrency

The baseline's mutable aggregates map PostgreSQL's `xmin` system column as the concurrency token (EF: `builder.Property<uint>("xmin").HasColumnType("xid").IsRowVersion()`). There is no extra column.
- `products`, `inventory_items`, `cash_sessions`, and `application_settings` follow the baseline.
- The same mapping is also applied to `users`, `roles`, `categories`, `customers`, `suppliers`, and `expense_categories`, because they are edited through forms. This is consistent with the baseline, which lists the minimum set.

The inventory hot path does not rely on `xmin` for correctness: `inventory_items` rows are loaded `FOR UPDATE` before they are changed (§7.2). `xmin` stays mapped on `inventory_items` and is harmless under the row lock.

### 2.8 Audit columns

- Mutable master-data tables have `created_at` and `updated_at` (`timestamptz NOT NULL`, set by the app). These support troubleshooting and export.
- Append-only tables have only their event timestamp (`completed_at`, `occurred_at`, ...) and the acting user FK.
- The full "who changed what" record lives in `audit_logs`, written in the same transaction.

---

## 3. Entity/table catalogue

Notation: **N** = nullable. Every column not marked N is `NOT NULL`. There are no DB defaults unless stated.

### 3.1 Catalog

#### `categories` (Category)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK, UUIDv7 |
| name | text | | | `CHECK (char_length(btrim(name)) BETWEEN 1 AND 100)` |
| is_active | boolean | | `true` | |
| created_at / updated_at | timestamptz | | | |

- Unique: `ux_categories_name_ci` on `lower(name)`.
- Flat list. V1 has no hierarchy requirement.

#### `products` (Product)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| name | text | | | 1–200 chars, any script (U1) |
| search_name | text | | | `SearchTextNormalizer.Normalize(name)`, set by the application whenever `name` is set (see *Arabic-aware search* below) |
| sku | text | N | | Optional internal code, ≤ 64 chars |
| category_id | uuid | N | | FK → categories, RESTRICT |
| sale_unit | text | | `'EACH'` | `CHECK IN ('EACH','KG','L','M')`. For `EACH`, quantities must be integral (app rule). |
| sale_price | numeric(19,4) | | | `CHECK (sale_price >= 0)`. Tax-inclusive or exclusive per the `tax` setting. |
| average_cost | numeric(19,4) | | `0` | `CHECK (average_cost >= 0)`. **Moving weighted-average cost** (§7.5, U7), 4 decimal places. System-maintained: changed by costed stock postings (`INITIAL_STOCK`, `PURCHASE`, restocked `RETURN`), audited as `product.cost_changed`, and also by the audited Owner-only correction `CorrectAverageCostCommand` (U14, §7.5), audited as `product.cost_corrected`; no other command edits it. (Replaces the earlier `cost_price` = last purchase cost.) |
| tax_rate_percent | numeric(7,4) | | `0` | `CHECK 0..100`. Prefilled from `tax.default_rate_percent` on creation. |
| min_stock | numeric(18,3) | N | | Low-stock threshold (D11). Null means use the store default (`inventory.defaultMinStock` setting, §11). `CHECK (min_stock >= 0)`. Kept here rather than on `inventory_items`, so editing it never conflicts with stock updates. |
| is_active | boolean | | `true` | |
| created_at / updated_at | timestamptz | | | |
| xmin | xid | | system | concurrency token |

- Unique: `ux_products_sku_ci` on `lower(sku)` `WHERE sku IS NOT NULL`.
- Indexes:
  - `ix_products_category_id`.
  - `ix_products_search_name_trgm`: GIN `(search_name ext.gin_trgm_ops)`, for checkout and product-list search with `LIKE '%' || @normalizedTerm || '%'`, fast at 10k–100k rows, Arabic- and case-insensitive through the normalization.
  - `ix_products_sku_trgm`: GIN `(sku ext.gin_trgm_ops)`, for partial SKU search.
- Exact SKU lookup uses `ux_products_sku_ci`.

**Arabic-aware search (U1).** Names are stored exactly as entered, in any script. Search uses a second column, `search_name`, holding the normalized form produced by the Domain function `SearchTextNormalizer.Normalize` (`ARCHITECTURE.md` §11.6):

| Step | Rule |
|---|---|
| 1 | Unicode NFC; trim; collapse internal whitespace to one space |
| 2 | Lower-case (invariant), so Latin search is case-insensitive |
| 3 | Alef variants `أ` `إ` `آ` `ٱ` → `ا` |
| 4 | Taa marbuta `ة` → `ه`; alef maqsura `ى` → `ي` |
| 5 | Remove tatweel `ـ` (U+0640), Arabic diacritics (U+064B–U+065F) and superscript alef (U+0670) |

Implementation order (Phase 2): the removals of step 5 run before the trim and whitespace collapse of step 1, so the result is idempotent (`" ـ abc"` → `"abc"`).

The query normalizes the user's term with the same function and matches `search_name LIKE '%' || @term || '%'` (the trigram index serves `LIKE` as well as `ILIKE`). The same `search_name` column and rule apply to `customers` and `suppliers`.

*Decision: an application-maintained normalized column, not a SQL function.* A generated column or expression index would need an `IMMUTABLE` SQL function in schema `pos`, but `routines.sql` drops and re-creates every function in `pos` after each migration and restore (§13.2), and restore omits every function from the dump's TOC (R14); a column or index depending on such a function would be dropped by `routines.sql` or would fail to restore. Keeping the normalizer in Domain avoids that dependency, keeps the rule unit-testable in one place, and keeps dumps function-free. The trade-off: a row written directly with `yourpos_app` credentials (`SECURITY.md` §4.2) could carry a stale `search_name`; that affects search only. If the normalization rule ever changes, the release that changes it re-normalizes all rows through the application as an explicit, reviewed upgrade step.

#### `barcodes` (Barcode)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| product_id | uuid | | | FK → products, RESTRICT |
| code | text | | | Exactly as scanned (trimmed). `CHECK (char_length(code) BETWEEN 1 AND 64 AND code = btrim(code) AND code !~ '[[:cntrl:]]')` (no CR/LF/TAB or other control characters a scanner may append) |
| created_at | timestamptz | | | |

- Unique: `ux_barcodes_code` on `(code)`. This is the checkout scan path: one B-tree equality lookup returning exactly one product.
- Index: `ix_barcodes_product_id`.
- A product may have many barcodes. Deleting a barcode row is allowed (no history references it, and `sale_items` snapshot what matters).

### 3.2 Inventory

#### `inventory_items` (InventoryItem): the maintained stock cache
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| product_id | uuid | | | PK and FK → products, RESTRICT (shared-key 1:1) |
| quantity_on_hand | numeric(18,3) | | `0` | Cache, maintained in the same transaction as movements (§7). No `>= 0` CHECK (negative stock policy, §7.3). |
| updated_at | timestamptz | | | |
| xmin | xid | | system | |

- Created in the same transaction as its product.
- For future multi-location support, the PK would become `(product_id, location_id)` in an expand/contract migration. Not in V1.

#### `stock_movements` (StockMovement): authoritative, append-only
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| seq | bigint | | identity | `GENERATED ALWAYS AS IDENTITY`, unique (`ux_stock_movements_seq`). Strict insertion order; the tie-breaker that `occurred_at` (app clock) and UUIDv7 cannot guarantee. Running-balance and reconciliation queries order by it (R13). |
| product_id | uuid | | | FK → products |
| movement_type | text | | | `CHECK IN ('PURCHASE','SALE','RETURN','ADJUSTMENT','DAMAGE','INITIAL_STOCK')` |
| quantity_change | numeric(18,3) | | | Signed. `CHECK (quantity_change <> 0)` |
| quantity_after | numeric(18,3) | | | `quantity_on_hand` immediately after this movement (running balance for the history screen and reconciliation) |
| unit_cost | numeric(19,4) | | | **Cost basis of the movement** (U7, §7.5): PURCHASE = received unit cost; RETURN = the original `sale_items.unit_cost`; INITIAL_STOCK = the unit cost the user entered; SALE, DAMAGE and ADJUSTMENT = the product's average cost at the time. `CHECK (unit_cost >= 0)` |
| sale_item_id | uuid | N | | FK → sale_items |
| purchase_item_id | uuid | N | | FK → purchase_items |
| return_item_id | uuid | N | | FK → return_items |
| reason | text | N | | Required for ADJUSTMENT/DAMAGE. ≤ 500 chars |
| user_id | uuid | | | FK → users (actor) |
| occurred_at | timestamptz | | | |

CHECK constraints:
- `ck_stock_movements_sign`:
  - `SALE` and `DAMAGE` → `< 0`
  - `PURCHASE`, `RETURN`, and `INITIAL_STOCK` → `> 0`
  - `ADJUSTMENT` → any non-zero
- `ck_stock_movements_source`, exactly the right source per type:
  - `SALE` → `sale_item_id IS NOT NULL`, and the other two source columns are null
  - `PURCHASE` → `purchase_item_id` only
  - `RETURN` → `return_item_id` only
  - `ADJUSTMENT`, `DAMAGE`, and `INITIAL_STOCK` → all three source columns null
- `ck_stock_movements_reason`: `movement_type NOT IN ('ADJUSTMENT','DAMAGE') OR (reason IS NOT NULL AND btrim(reason) <> '')`

Unique (one movement per source line, which prevents double-posting):
- `ux_stock_movements_sale_item_id` `WHERE sale_item_id IS NOT NULL`
- `ux_stock_movements_purchase_item_id` `WHERE purchase_item_id IS NOT NULL`
- `ux_stock_movements_return_item_id` `WHERE return_item_id IS NOT NULL`

These three indexes also serve as the FK indexes.

Indexes:
- `ix_stock_movements_product_id_seq` on `(product_id, seq DESC)`: per-product history (running balance) and reconciliation.
- `ix_stock_movements_occurred_at`: movement-history report by date range.
- `ix_stock_movements_user_id`.

`INITIAL_STOCK` is allowed only while a product has no movements (app rule, checked under the inventory row lock).

### 3.3 Partners

#### `customers` (Customer)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| name | text | | | 1–200, any script |
| search_name | text | | | Normalized `name` (§3.1, U1) |
| phone | text | N | | ≤ 32. Stored and displayed exactly as entered (trimmed). |
| phone_digits | text | N | | Digits-only normalisation of `phone` (P2-3), maintained by the Domain `PhoneDigitsNormalizer`: ASCII digits kept, Arabic-Indic (U+0660–0669) and Extended Arabic-Indic (U+06F0–06F9) digits converted to ASCII, everything else dropped; NULL when no digits. `ck_customers_phone_digits_format` (`phone_digits ~ '^[0-9]+$'`), `ck_customers_phone_digits_requires_phone` (`phone_digits IS NULL OR phone IS NOT NULL`) |
| email | text | N | | ≤ 254 |
| notes | text | N | | ≤ 2000 |
| is_active | boolean | | `true` | |
| created_at / updated_at | timestamptz | | | |

- Indexes:
  - `ix_customers_search_name_trgm`: GIN `(search_name ext.gin_trgm_ops)`
  - `ix_customers_phone_digits`: B-tree `(phone_digits text_pattern_ops)` — prefix search `phone_digits LIKE @digits || '%'` with the input normalised the same way, independent of collation (P2-3)
- Names are not unique (two customers can share a name).
- No loyalty or credit fields (§15, §41).

#### `suppliers` (Supplier)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| name | text | | | 1–200, any script |
| search_name | text | | | Normalized `name` (§3.1, U1). No index: the supplier list is small. |
| phone | text | N | | |
| email | text | N | | |
| notes | text | N | | |
| is_active | boolean | | `true` | |
| created_at / updated_at | timestamptz | | | |

- Unique: `ux_suppliers_name_ci` on `lower(name)`.

### 3.4 Sales

A sale row exists **only once it is completed**. Until `CompleteSale` commits, the cart is application state plus, at most, one crash-recovery row in `checkout_drafts` (below, U4), which is not a sale. That is why there is no `status` column: every row is a completed, immutable sale. Corrections go through Returns.

#### `sales` (Sale)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| sale_number | bigint | | | From the `SALE` row of `document_counters` (§6), allocated inside the completing transaction; gapless (U2) |
| cash_session_id | uuid | | | FK → cash_sessions. A sale requires an open session. |
| cashier_user_id | uuid | | | FK → users |
| customer_id | uuid | N | | FK → customers |
| completed_at | timestamptz | | | |
| business_date | date | | | Store-local date of `completed_at` |
| prices_include_tax | boolean | | | Snapshot of the tax setting at sale time |
| subtotal | numeric(19,4) | | | Σ `line_subtotal` |
| discount_total | numeric(19,4) | | | Σ line `discount_amount` |
| tax_total | numeric(19,4) | | | Σ line `tax_amount` |
| total | numeric(19,4) | | | Amount due |

CHECK constraints:
- `ck_sales_amounts_nonneg`: `subtotal >= 0 AND discount_total >= 0 AND tax_total >= 0 AND total >= 0`
- `ck_sales_discount_le_subtotal`: `discount_total <= subtotal`
- `ck_sales_total_formula`: `total = subtotal - discount_total + CASE WHEN prices_include_tax THEN 0 ELSE tax_total END`

Unique: `ux_sales_sale_number`.

Indexes:
- `ix_sales_business_date` (sales by day or range, dashboard)
- `ix_sales_completed_at` (recent-sales list, receipt lookup by time)
- `ix_sales_cash_session_id` (session summary, expected cash)
- `ix_sales_cashier_user_id_business_date` (sales by cashier)
- `ix_sales_customer_id` `WHERE customer_id IS NOT NULL` (customer purchase history)

**Discount model.** Discounts are stored **per line only**. A cart-level discount entered in the UI is allocated across lines in proportion to each line's amount after its line discount, using largest-remainder distribution in minor units (`ARCHITECTURE.md` §3.4, ADR-012). The allocation is deterministic and unit-tested, and the allocations add up exactly to the sale-level discount. This keeps returns simple, because each line carries its own net value, and keeps a single source of truth.

#### `sale_items` (SaleItem): snapshot of the product at sale time
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| sale_id | uuid | | | FK → sales |
| line_number | smallint | | | 1..n, `CHECK (line_number > 0)` |
| product_id | uuid | | | FK → products (link for reporting) |
| product_name | text | | | **Snapshot** (receipt reprint shows the historical name) |
| sale_unit | text | | | **Snapshot**, same CHECK as products |
| quantity | numeric(18,3) | | | `CHECK (quantity > 0)` |
| unit_price | numeric(19,4) | | | **Snapshot** of the price charged per unit, `>= 0` |
| line_subtotal | numeric(19,4) | | | round(quantity × unit_price), `>= 0` |
| discount_amount | numeric(19,4) | | `0` | `>= 0`, `CHECK (discount_amount <= line_subtotal)` |
| tax_rate_percent | numeric(7,4) | | | **Snapshot**, 0..100 |
| tax_amount | numeric(19,4) | | | `>= 0`. Extracted when prices include tax, otherwise added. |
| line_total | numeric(19,4) | | | Amount charged for the line, `>= 0` |
| unit_cost | numeric(19,4) | | | **Snapshot** of `products.average_cost` at sale time (U7), for gross profit and as the cost basis of a later restocked return. `>= 0` |

- Unique: `ux_sale_items_sale_id_line_number` on `(sale_id, line_number)`. This also serves as the `sale_id` FK index.
- Index: `ix_sale_items_product_id` (sales by product or category; joined to `sales` for the date filter).
- The line-total formula depends on the sale's `prices_include_tax`, so it is enforced in the domain and asserted in integration tests. It is not a CHECK.

#### `payments` (Payment)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| sale_id | uuid | | | FK → sales |
| method | text | | | `CHECK IN ('CASH','CARD')`. CARD is recorded only, with no terminal integration (§41). V1 tender types are Cash and Card (`ARCHITECTURE.md` F7, `DESIGN-SYSTEM.md` §9.4); adding a method later is a CHECK change (§2.4). |
| amount | numeric(19,4) | | | Amount **applied** to the sale (net of change), `CHECK (amount > 0)` |
| tendered_amount | numeric(19,4) | N | | Cash handed over. Cash only. |
| reference | text | N | | Card terminal approval code (optional, `DESIGN-SYSTEM.md` §9.4). Card only. `CHECK (char_length(reference) <= 20)`. Never a card number. |

CHECK constraints:
- `ck_payments_tendered_cash_only`: `method = 'CASH' OR tendered_amount IS NULL`
- `ck_payments_tendered_ge_amount`: `tendered_amount IS NULL OR tendered_amount >= amount`
- `ck_payments_reference_card_only`: `method = 'CARD' OR reference IS NULL`

Change given = `tendered_amount - amount`. It is derived, not stored.

Index: `ix_payments_sale_id`.

Split tender means several rows. The invariant Σ`payments.amount` = `sales.total` is enforced by the domain inside `CompleteSale`. It is verified by integration tests and by the reconciliation check (§7.6). A zero-total sale (100 % discount) has no payment rows.

#### `checkout_drafts` (crash-recovery draft of the active cart, U4)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| terminal_id | text | | `'main'` | PK. `CHECK (terminal_id = 'main')` in V1; the key keeps the table multi-terminal-ready (one draft per terminal) |
| cart_id | uuid | | | The client-generated UUIDv7 that becomes `sales.id` on completion. The upsert writes nothing when a sale with this `cart_id` exists (stale-save guard, evaluated inside the same statement); a stored draft whose `cart_id` is already a sale is never returned for recovery and never blocks the next save |
| user_id | uuid | | | FK → users, RESTRICT. The cashier who created and **owns** the draft (U13): only this user can save, restore, continue or clear it; `SaveCheckoutDraft` rejects a save over another user's draft (`ARCHITECTURE.md` §11.4) |
| cash_session_id | uuid | N | | FK → cash_sessions, RESTRICT. The session open when the cart was last saved (informational; `CompleteSale` always uses the currently open session) |
| payload | jsonb | | | `CHECK (jsonb_typeof(payload) = 'object')`. Lines (product id, quantity, entered line discount), sale-level discount, customer id. **No prices or totals as truth, no payments, no tendered amounts, no secrets** |
| payload_version | integer | | | Version of the payload shape (`CHECK (payload_version > 0)`), for in-code upgrades |
| updated_at | timestamptz | | | From `IClock` (no DB default) |

- Index: `ix_checkout_drafts_user_id`; `ix_checkout_drafts_cash_session_id` (FK indexes).
- **Not financial history.** The row is upserted (`INSERT … ON CONFLICT (terminal_id) DO UPDATE`) by `SaveCheckoutDraftCommand` and deleted by `CompleteSaleCommand` (same transaction as the sale), `ClearCartCommand` (owner; audited `cart.cancelled` when non-empty, U12), `VoidCartCommand` (owner; audited `cart.voided`) and `VoidCheckoutDraftCommand` (another user's draft; `sales.draft.void`, audited `cart.voided`, U13). It is therefore the one business table where `yourpos_app` holds `DELETE` (§5).
- **Ownership (U13):** other users can see that a draft exists (owner, line count, approximate total, `updated_at`) but cannot continue or modify it, and cannot sell until it is resolved. No ownership transfer in V1; `user_id` is never updated to another user.
- **Restore:** the restore routine truncates it before the swap (`BACKUP-RESTORE.md` §6); a restored draft from the past is meaningless.
- `updated_at` is not used by the licensing DB timestamp hint (`LICENSING.md` §7.7).

### 3.5 Purchasing

V1 records a purchase **at receipt** (`ReceivePurchase`: one transaction, no drafts, no purchase orders). Supplier payables and accounts payable are out of scope (§41).

#### `purchases` (Purchase)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| purchase_number | bigint | | | From the `PURCHASE` row of `document_counters` (§6); gapless |
| supplier_id | uuid | | | FK → suppliers |
| supplier_invoice_ref | text | N | | Supplier's invoice number, ≤ 64 |
| invoice_date | date | N | | Date printed on the supplier invoice |
| received_at | timestamptz | | | |
| business_date | date | | | |
| received_by_user_id | uuid | | | FK → users |
| total_cost | numeric(19,4) | | | Σ line_total, `>= 0` |
| notes | text | N | | ≤ 2000 |

- Unique:
  - `ux_purchases_purchase_number`
  - `ux_purchases_supplier_id_invoice_ref` on `(supplier_id, lower(supplier_invoice_ref)) WHERE supplier_invoice_ref IS NOT NULL`. This prevents entering the same invoice twice.
- Indexes:
  - `ix_purchases_business_date`
  - `ix_purchases_supplier_id_business_date` (purchase history per supplier)
  - `ix_purchases_received_by_user_id`

#### `purchase_items` (PurchaseItem)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| purchase_id | uuid | | | FK → purchases |
| line_number | smallint | | | `> 0` |
| product_id | uuid | | | FK → products |
| quantity | numeric(18,3) | | | `CHECK (quantity > 0)` |
| unit_cost | numeric(19,4) | | | `>= 0` |
| line_total | numeric(19,4) | | | round(quantity × unit_cost), `>= 0` |

- Unique: `(purchase_id, line_number)`.
- Index: `ix_purchase_items_product_id`.
- Purchase lines do not snapshot the product name. Purchase history is an internal view, and the current name is acceptable there. Sale lines snapshot the name because receipts are customer-facing documents.

### 3.6 Returns

#### `returns` (Return)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| return_number | bigint | | | From the `RETURN` row of `document_counters` (§6); gapless. The return's own reference; it links to the original invoice through `sale_id` (U2) |
| sale_id | uuid | | | FK → sales. **Required in V1** (D16, confirmed by the owner, U3). |
| cash_session_id | uuid | | | FK → cash_sessions. Every return requires an open session, whatever the refund method (same accountability rule as sales). Only CASH refunds affect expected cash (§8). |
| processed_by_user_id | uuid | | | FK → users |
| returned_at | timestamptz | | | |
| business_date | date | | | |
| reason | text | | | 1–500 chars |
| refund_method | text | | | `CHECK IN ('CASH','CARD')` |
| refund_total | numeric(19,4) | | | Σ return_items.refund_amount, `>= 0` |
| tax_total | numeric(19,4) | | | Σ return_items.tax_amount, `>= 0` (tax reporting) |

- Unique: `ux_returns_return_number`.
- Indexes:
  - `ix_returns_sale_id`
  - `ix_returns_business_date`
  - `ix_returns_cash_session_id`
  - `ix_returns_processed_by_user_id`

#### `return_items` (ReturnItem)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| return_id | uuid | | | FK → returns |
| line_number | smallint | | | `> 0` |
| sale_item_id | uuid | | | FK → sale_items (original line) |
| product_id | uuid | | | FK → products (denormalised from the sale item for reporting joins) |
| quantity | numeric(18,3) | | | `CHECK (quantity > 0)` |
| refund_amount | numeric(19,4) | | | Proportional share of the original `line_total`, rounded, `>= 0` |
| tax_amount | numeric(19,4) | | | Proportional share of the original `tax_amount`, `>= 0` |
| restocked | boolean | | | `true` creates a RETURN stock movement at the original sale-line cost, folded into the average cost (§7.5). `false` (damaged or unsellable) leaves stock and cost unchanged. |

- Unique: `(return_id, line_number)`.
- Indexes:
  - `ix_return_items_sale_item_id` (over-return check)
  - `ix_return_items_product_id`

**Over-return guard.** The rule is Σ returned quantity per `sale_item` ≤ sold quantity. `ProcessReturn` takes `pg_advisory_xact_lock(hashtextextended('sale:' || sale_id, 0))` (step 2 of the D2 lock order, §9), re-sums existing `return_items` for the sale, validates, and inserts. An advisory lock is used because the app role has no UPDATE on `sales`, and PostgreSQL requires UPDATE privilege for `SELECT ... FOR UPDATE/SHARE` (D2). The last return of a line refunds the exact remaining amount, so rounding residues never leak.

### 3.7 Expenses

#### `expense_categories` (ExpenseCategory)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| name | text | | | 1–100 |
| is_active | boolean | | `true` | |
| created_at / updated_at | timestamptz | | | |

- Unique: `lower(name)`.

#### `expenses` (Expense)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| expense_category_id | uuid | | | FK → expense_categories |
| amount | numeric(19,4) | | | `CHECK (amount > 0)` |
| expense_date | date | | | Business date the expense applies to (may be back-dated) |
| payment_source | text | | | `CHECK IN ('CASH_DRAWER','OTHER')` |
| cash_session_id | uuid | N | | FK → cash_sessions |
| notes | text | N | | ≤ 2000 |
| created_by_user_id | uuid | | | FK → users |
| created_at | timestamptz | | | |
| voided_at | timestamptz | N | | |
| voided_by_user_id | uuid | N | | FK → users |
| void_reason | text | N | | |

CHECK constraints:
- `ck_expenses_drawer_session`: `(payment_source = 'CASH_DRAWER') = (cash_session_id IS NOT NULL)`
- `ck_expenses_void_all_or_none`: the three `void*` columns are all null or all set, and `void_reason` is non-blank.

Indexes:
- `ix_expenses_expense_date`
- `ix_expenses_expense_category_id`
- `ix_expenses_cash_session_id` `WHERE cash_session_id IS NOT NULL`
- `ix_expenses_created_by_user_id`

Expenses are immutable except for a one-time **void** (D9): `VoidExpenseCommand`, permission `expenses.void` (Owner, Manager; blocked in Restricted license mode). Mistyped expenses are otherwise uncorrectable, and a negative expense would be worse. The void is enforced by column-level grants plus a trigger (§5). Voiding a drawer-paid expense writes an `EXPENSE_VOID` cash movement into the **currently open** session in the same transaction (so a drawer-paid expense can only be voided while a session is open). Voided expenses are excluded from expense reports but remain visible.

### 3.8 Identity

#### `users` (User)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| username | text | | | 3–32 chars (`SECURITY.md` §5.3). Login identifier. |
| display_name | text | | | Shown on receipts and in reports |
| password_hash | text | | | Encoded hash string. Algorithm and parameters per `SECURITY.md`. Never logged or audited. |
| role_id | uuid | | | FK → roles. **One role per user** (simpler authorization, matches Owner/Manager/Cashier). |
| preferred_language | text | N | | `CHECK (preferred_language IN ('en','ar'))`. UI language after login (U1); NULL = the store default (`store.defaultUiLanguage`, §11). Set by `ChangeOwnLanguageCommand` or `UpdateUserCommand` |
| must_change_password | boolean | | `false` | Set after an admin password reset |
| failed_login_count | integer | | `0` | `>= 0`. Lockout policy per `SECURITY.md` §5.4. |
| locked_until | timestamptz | N | | Temporary lockout end (`SECURITY.md` §5.4) |
| last_failed_login_at | timestamptz | N | | |
| is_active | boolean | | `true` | Users are never deleted, because history references them |
| created_at / updated_at | timestamptz | | | |

- Unique: `ux_users_username_ci` on `lower(username)`.
- Index: `ix_users_role_id`.
- Owner invariant trigger `trg_users_owner_invariant` (deferred constraint trigger, D10): after any change to `users.role_id` or `users.is_active`, at least one active user holding the Owner role must exist (§5).

#### `owner_recovery` (Owner recovery code, `SECURITY.md` §5.5)
| Column | Type | Null | Notes |
|---|---|---|---|
| id | boolean | | PK, `DEFAULT true`, `CHECK (id)`. Single row. |
| code_hash | text | | Hash of the current Owner recovery code, same format as `users.password_hash`. Never logged or audited. |
| failed_attempt_count | integer | | `>= 0`, global recovery lockout counter |
| locked_until | timestamptz | N | |
| created_at | timestamptz | | When the current code was generated |

Part of the Identity module (storage detail, not a new domain entity). Written by first-run setup and by "regenerate code" / "code used" flows only. Kept out of `application_settings` so a secret-derived value never passes through the settings screens or the `setting.changed` audit metadata.

#### `roles` (Role)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK. Fixed constants for seeded roles. |
| name | text | | | |
| is_system | boolean | | `false` | `true` for Owner, Manager, and Cashier. System roles cannot be deleted or renamed. The **Owner** role's permissions cannot be edited. |
| created_at / updated_at | timestamptz | | | |

- Unique: `lower(name)`.
- V1 has only the three seeded system roles; `roles.manage` edits the permission sets of Manager and Cashier only (`SECURITY.md` §7.3). There is no create/delete-role command in V1.

#### `permissions` (Permission)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| code | text | | | PK, e.g. `sales.create`. `CHECK (code ~ '^[a-z]+(\.[a-z]+)+$')` |
| description | text | | | Shown in the role editor |

Seeded only by migrations. The app role has SELECT only.

#### `role_permissions`
| Column | Type | Null | Notes |
|---|---|---|---|
| role_id | uuid | | FK → roles, **ON DELETE CASCADE** |
| permission_code | text | | FK → permissions, RESTRICT |

- PK: `(role_id, permission_code)`.
- Index: `ix_role_permissions_permission_code`.

### 3.9 Cash

#### `cash_sessions` (CashSession)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| status | text | | | `CHECK IN ('OPEN','CLOSED')` |
| opened_by_user_id | uuid | | | FK → users |
| opened_at | timestamptz | | | |
| opening_amount | numeric(19,4) | | | `>= 0` |
| closed_by_user_id | uuid | N | | FK → users |
| closed_at | timestamptz | N | | |
| expected_amount | numeric(19,4) | N | | Snapshot computed at close (§8) |
| counted_amount | numeric(19,4) | N | | `>= 0` |
| difference_amount | numeric(19,4) | N | generated | `GENERATED ALWAYS AS (counted_amount - expected_amount) STORED` |
| closing_note | text | N | | Explanation of a difference, ≤ 1000 |
| xmin | xid | | system | |

- `ck_cash_sessions_state`: either
  - `status='OPEN'` and `closed_by_user_id`, `closed_at`, `expected_amount`, and `counted_amount` are all NULL, or
  - `status='CLOSED'`, all four are NOT NULL, and `closed_at >= opened_at`.
- Unique: `ux_cash_sessions_single_open` on `((true)) WHERE status = 'OPEN'`. At most one open drawer, enforced by the database. For multi-terminal, this becomes `(terminal_id) WHERE status='OPEN'`.
- Index: `ix_cash_sessions_opened_at`, plus FK indexes.

#### `cash_movements` (CashMovement): append-only
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK |
| cash_session_id | uuid | | | FK → cash_sessions (must be OPEN, §8) |
| movement_type | text | | | `CHECK IN ('CASH_IN','CASH_OUT','EXPENSE_PAYOUT','EXPENSE_VOID')` |
| amount | numeric(19,4) | | | Always positive. Direction comes from the type. `CHECK (amount > 0)` |
| reason | text | | | 1–500 chars |
| expense_id | uuid | N | | FK → expenses |
| user_id | uuid | | | FK → users |
| occurred_at | timestamptz | | | |

- `ck_cash_movements_expense_link`: `(movement_type IN ('EXPENSE_PAYOUT','EXPENSE_VOID')) = (expense_id IS NOT NULL)`
- Unique: `ux_cash_movements_expense_id_type` on `(expense_id, movement_type) WHERE expense_id IS NOT NULL`. At most one payout and one void per expense.
- Index: `ix_cash_movements_cash_session_id`.
- Sales and refunds do **not** create cash movements. Their cash effect is read from `payments` and `returns` (§8), so it is never double-counted.

### 3.10 Audit

#### `audit_logs` (AuditLog): append-only
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | | | PK (UUIDv7, time-ordered) |
| occurred_at | timestamptz | | | |
| event_type | text | | | One convention: `<entity>.<past_tense_action>`, a singular lower-snake entity, exactly one dot, a lower-snake past-tense action. E.g. `sale.completed`, `sale.receipt_reprinted`, `product.price_changed`, `user.login_failed`, `user.locked_out`, `license.mode_changed`, `backup.restored`. Catalogue maintained in code; security events per `SECURITY.md` §13.1, licensing events per `LICENSING.md` §12, backup events per `BACKUP-RESTORE.md` §8. `CHECK (event_type ~ '^[a-z]+(_[a-z]+)*\.[a-z]+(_[a-z]+)*$')` |
| outcome | text | | | `CHECK IN ('SUCCESS','FAILURE','DENIED')` (`SECURITY.md` §13.2) |
| user_id | uuid | N | | FK → users. The actor. Null for system events (`SystemPrincipal`, `ARCHITECTURE.md` §9.2; `metadata.actor = "system"`) or an unknown username. |
| approver_user_id | uuid | N | | FK → users. Manager-override / step-up approver (`SECURITY.md` §6.5) |
| session_id | uuid | N | | In-memory login session id (`SECURITY.md` §6.1); not an FK |
| entity_type | text | N | | e.g. `Sale` |
| entity_id | uuid | N | | |
| metadata | jsonb | N | | Relevant before/after values. **Must never contain secrets** (passwords, hashes, keys, connection strings). Enforced by an allow-list serializer per event type. Language-neutral (codes and raw values, never display text); the audit viewer renders it in the viewer's language (U1). |
| correlation_id | uuid | N | | Links to structured log entries of the same command |

Indexes:
- `ix_audit_logs_occurred_at` on `(occurred_at DESC)`: audit viewer default sort and date filter
- `ix_audit_logs_entity` on `(entity_type, entity_id)`: "history of this product/sale"
- `ix_audit_logs_user_id_occurred_at`
- `ix_audit_logs_event_type_occurred_at`

### 3.11 Settings

#### `application_settings` (ApplicationSetting)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| key | text | | | PK, section key (see §11) |
| value | jsonb | | | Section document. `CHECK (jsonb_typeof(value) = 'object')` |
| schema_version | integer | | `1` | Version of the section's JSON shape, used for in-code upgrades |
| updated_at | timestamptz | | | |
| updated_by_user_id | uuid | N | | FK → users (null for migration-seeded defaults) |
| xmin | xid | | system | |

### 3.12 Licensing (display only)

#### `license_information` (LicenseInformation): **NON-AUTHORITATIVE**
| Column | Type | Null | Notes |
|---|---|---|---|
| id | boolean | | PK, `DEFAULT true`, `CHECK (id)`. Single row. |
| license_id | text | | |
| licensee_name | text | | Customer name |
| business_name | text | | |
| edition | text | | |
| valid_from | timestamptz | | |
| expires_at | timestamptz | | |
| allowed_checkout_count | integer | | |
| last_refreshed_at | timestamptz | | When the app last copied this from the verified license |

This table is a **display and reporting copy only**. Per §22 and `LICENSING.md`:
- The Licensing module **never reads** it to decide Full, Warning, Grace, Restricted, or Invalid mode.
- Its only writer is the Infrastructure license adapter (`LicenseStateAdapter`, D4), and it writes only after `YourPOS.Licensing` has verified the signed license file.
- The app overwrites it on every startup. After a restore of an old backup it self-corrects on the next start.
- Editing it by hand changes nothing about enforcement.
- It stores no device fingerprint, signature, or anti-rollback timestamps.

---

## 4. Relationship diagram

```mermaid
erDiagram
    categories ||--o{ products : "classifies"
    products ||--o{ barcodes : "has"
    products ||--|| inventory_items : "stock cache"
    products ||--o{ stock_movements : "history"

    cash_sessions ||--o{ sales : "during"
    users ||--o{ sales : "cashier"
    customers |o--o{ sales : "optional"
    sales ||--|{ sale_items : "lines"
    sales ||--o{ payments : "tender"
    products ||--o{ sale_items : "sold as"
    sale_items ||--o| stock_movements : "SALE"

    suppliers ||--o{ purchases : "from"
    purchases ||--|{ purchase_items : "lines"
    products ||--o{ purchase_items : "bought as"
    purchase_items ||--o| stock_movements : "PURCHASE"

    sales ||--o{ returns : "reversed by"
    cash_sessions ||--o{ returns : "refunded in"
    returns ||--|{ return_items : "lines"
    sale_items ||--o{ return_items : "returned from"
    return_items ||--o| stock_movements : "RETURN (if restocked)"

    expense_categories ||--o{ expenses : "classifies"
    cash_sessions |o--o{ expenses : "paid from drawer"
    expenses ||--o{ cash_movements : "payout / void"
    cash_sessions ||--o{ cash_movements : "cash in/out"

    roles ||--o{ users : "assigned"
    roles ||--o{ role_permissions : "grants"
    permissions ||--o{ role_permissions : "granted"

    users ||--o{ audit_logs : "actor / approver"
    users ||--o{ cash_sessions : "opens/closes"
    users |o--o{ application_settings : "last edited"
    users ||--o| checkout_drafts : "unfinished cart"
    cash_sessions |o--o{ checkout_drafts : "saved during"
```

`license_information`, `owner_recovery` and `document_counters` are intentionally unrelated to every other table.

---

## 5. Immutability enforcement

The approach is layered: the application rules are primary, and the database privileges are the backstop that holds even if application code is buggy.

| Table | Rule | Enforcement |
|---|---|---|
| `sales`, `sale_items`, `payments` | Insert-only | App role: `SELECT, INSERT` only |
| `returns`, `return_items` | Insert-only | `SELECT, INSERT` only |
| `purchases`, `purchase_items` | Insert-only | `SELECT, INSERT` only |
| `stock_movements`, `cash_movements`, `audit_logs` | Insert-only | `SELECT, INSERT` only |
| `expenses` | Insert, plus a one-time void | `SELECT, INSERT`, and **column-level** `UPDATE (voided_at, voided_by_user_id, void_reason)`. Trigger `trg_expenses_void_once` rejects any update where `OLD.voided_at IS NOT NULL`. |
| `cash_sessions` | Mutable while OPEN, then frozen | `SELECT, INSERT, UPDATE`. Trigger `trg_cash_sessions_guard` (BEFORE UPDATE OR DELETE) raises if `OLD.status = 'CLOSED'`, and permits only the OPEN→CLOSED transition. Opening fields (`opened_*`, `opening_amount`) can never change. |
| `users` | Mutable, never deleted; ≥ 1 active Owner | `SELECT, INSERT, UPDATE` (no DELETE). Deferred constraint trigger `trg_users_owner_invariant` (§3.8). |
| `permissions` | Migration-owned | `SELECT` only |
| `barcodes`, `role_permissions` | Configuration | `SELECT, INSERT, UPDATE, DELETE` |
| `checkout_drafts` | Transient crash-recovery state, not history (U4) | `SELECT, INSERT, UPDATE, DELETE` |
| `document_counters` | Migration-seeded; only `next_number` moves, one step at a time (U2) | `SELECT` plus **column-level** `UPDATE (next_number)`. No `INSERT`, no `DELETE`. The `CHECK (next_number > 0)` and the unique number constraints are the DB backstop |
| All other tables (incl. `owner_recovery`, `license_information`) | Mutable master or config data, never deleted | `SELECT, INSERT, UPDATE` (**no DELETE**) |

Additional layers:
- **Application layer:** an EF Core `SaveChanges` interceptor throws if an immutable entity type is in `Modified` or `Deleted` state. The entities themselves have no setters for their financial fields, so failures are caught in tests before the DB rejects them.
- **Why grants plus three triggers, instead of triggers everywhere (D10):** append-only enforcement is **primarily privileges** (`yourpos_app` has `SELECT, INSERT` only on append-only tables). Privileges cost nothing, cannot be bypassed by the app role, and are trivially verifiable by the CI grant-matrix test. Triggers are used **only** for state-dependent rules that grants cannot express: the closed-session freeze, the expense void-once rule, and the at-least-one-active-Owner invariant. There are no UPDATE/DELETE-rejecting triggers on append-only tables.
- **Owner role:** `yourpos_owner` (migrations) can still modify anything. That is inherent and acceptable: it is not used at runtime for business operations (§13).
- **TRUNCATE** is never granted to the app role.
- **Canonical source:** this matrix is realised by the versioned `grants.sql` artifact (§13.1); the three triggers by `routines.sql` (§13.2).
- **Privilege drift test:** an integration test runs the migrations plus `grants.sql` and `routines.sql`, reads `information_schema.role_table_grants`, `column_privileges` and `has_table_privilege(...)`, and asserts the exact matrix above. A new table added without the right grants fails CI.

---

## 6. Document numbers: gapless counters (U2)

The owner requires strictly sequential invoice numbers that are never reused. PostgreSQL sequences cannot give that, because `nextval()` is not rolled back with the transaction. V1 therefore uses **no document-number sequences**; numbers come from a transactionally locked counter row.

#### `document_counters`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| document_type | text | | | PK. `CHECK (document_type IN ('SALE','RETURN','PURCHASE'))` |
| prefix | text | | | Display prefix: `S`, `R`, `P` (display `S-000123`). Seeded; not editable in V1 |
| next_number | bigint | | | The number the next document of this type will get. `CHECK (next_number > 0)` |

- **Seeded by the initial migration** with one row per type (`('SALE','S',1)`, `('RETURN','R',1)`, `('PURCHASE','P',1)`). The app never inserts or deletes rows.
- **Allocation,** inside the business transaction, through `IDocumentNumberAllocator` (`ARCHITECTURE.md` §5):
  ```sql
  UPDATE pos.document_counters
     SET next_number = next_number + 1
   WHERE document_type = @type
  RETURNING next_number - 1;   -- the allocated number
  ```
  The `UPDATE` takes the row lock and holds it until `COMMIT` or `ROLLBACK`. A rollback undoes the increment, so the number is returned; a commit makes the number used forever. Documents are never deleted (the app role has no `DELETE` on them, §5), so a committed number is never reused.
- **Lock order:** the counter row is locked **last**, after the cash session, the advisory sale lock and the inventory rows (D2 extended, §9), so it is held for the shortest time (allocation → document insert → `SaveChanges` → `COMMIT`) and there is one global order.
- **Only completion allocates.** A cart, a checkout draft or a cancelled cart never gets a number; a printing failure never changes or cancels one (`ARCHITECTURE.md` §8.1, §15).
- **Unique constraints stay** on `sales.sale_number`, `returns.return_number` and `purchases.purchase_number` as the backstop.
- **Privileges:** `yourpos_app` has `SELECT` and column-level `UPDATE (next_number)` only (§5, `grants.sql`).
- **Retired number ranges (U2-R, P2-1).** The only legitimate gaps are ranges retired by a restore of an older backup (numbers issued after the backup point, whose documents were lost by the restore; they are never reissued) or by an Owner-assisted disaster numbering recovery after total machine loss (numbers that may have been issued; `BACKUP-RESTORE.md` §6a). They are recorded in:

  | Column | Type | Null | Notes |
  |---|---|---|---|
  | `id` | `uuid` | no | PK (UUIDv7) |
  | `document_type` | `text` | no | FK → `document_counters.document_type` |
  | `first_number` | `bigint` | no | CHECK `first_number > 0` |
  | `last_number` | `bigint` | no | CHECK `last_number >= first_number` |
  | `reason` | `text` | no | CHECK `reason IN ('RESTORE', 'DISASTER_RECOVERY')`: `RESTORE` = normal restore with the protected mark available; `DISASTER_RECOVERY` = protected mark unavailable, floor includes the Owner-entered last issued number |
  | `retired_at` | `timestamptz` | no | From `IClock` |

  Table `pos.document_number_retirements`; append-only; written only by the restore routine as `yourpos_owner` (`BACKUP-RESTORE.md` §6 step 7); `yourpos_app` has `SELECT` only (fail-closed default, `grants.sql`). No field is added for any other purpose.
- **Reconciliation check** (deep integrity check, §14; report, never auto-fix). For each type, every number in `1 … next_number − 1` must be used by exactly one document or lie in exactly one retired range:
  ```sql
  WITH c AS (SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'),
       used AS (SELECT COUNT(*) AS n, COALESCE(MAX(sale_number), 0) AS max_number FROM pos.sales),
       retired AS (SELECT COALESCE(SUM(last_number - first_number + 1), 0) AS n,
                          COALESCE(MAX(last_number), 0) AS max_number
                   FROM pos.document_number_retirements WHERE document_type = 'SALE')
  SELECT 'SALE' AS document_type, c.next_number, used.n AS documents, retired.n AS retired
  FROM c, used, retired
  WHERE c.next_number - 1 <> used.n + retired.n
     OR c.next_number - 1 < GREATEST(used.max_number, retired.max_number);
  -- same for RETURN (returns.return_number) and PURCHASE (purchases.purchase_number)
  -- plus: no sale_number may fall inside a retired range (overlap check).
  ```
  With the unique constraint and the overlap check, `documents + retired = next_number − 1` proves there is no unexplained gap, and the max check proves the counter is in step.
- **Backup and restore:** the counters are dumped and restored with the documents they numbered, but the restore routine then **carries each counter forward** to `GREATEST(restored, replaced)` and records the skipped range in `document_number_retirements` (`BACKUP-RESTORE.md` §6). Numbering therefore never moves backwards and a completed invoice number is never reused (U2).
  - **Resolved by owner ruling P2-1 (2026-10-05, `ROADMAP.md`):** external per-type high-water marks (protected storage + backup manifests), advanced before the commit that uses the number; recovery continues above the maximum known value and retires the skipped values. When the protected mark is unavailable (total machine loss), recovery is Owner-assisted: the floor also includes the Owner-entered last issued number, the gap is retired as `DISASTER_RECOVERY` and audited as `document_numbering.disaster_recovered` (owner ruling 2026-10-06, `BACKUP-RESTORE.md` §6a). *Original finding:* carry-forward needs the replaced database's `next_number`. If that database is unreadable (disk failure, reinstall), nothing outside PostgreSQL currently records the highest issued number, and a plain restored database looks fully consistent to the reconciliation check. Phase 2 provides the schema, privileges and reconciliation; the Phase 14 restore routine must take its high-water mark from `MAX(replaced DB, an out-of-database per-type high-water mark, the newest backup manifest)`. Where that out-of-database mark lives is an owner decision recorded in `ROADMAP.md`.
- **Fiscal tamper evidence:** the audit hash chain remains out of V1 (`SECURITY.md` §13.4) unless the accountant's review (`DEPLOYMENT.md` §13) finds the target market requires it.

## 7. Stock model

### 7.1 Authority
`stock_movements` is authoritative. `inventory_items.quantity_on_hand` is a cache that must always equal Σ`quantity_change` for the product. Stock changes only through the Domain method `InventoryItem.Apply(...)` on an EF-tracked, row-locked `InventoryItem` (`ARCHITECTURE.md` §3.2, R3); the only other writer of the cache is the audited `RebuildInventoryCacheCommand` (§7.4). There is no raw-SQL ledger service.

### 7.2 Update in the same transaction
Within the command transaction (`CompleteSale`, `ReceivePurchase`, `ProcessReturn`, `AdjustStock`), after any cash-session and sale locks (D2 lock order, §9):

```sql
-- step 3 of the D2 lock order: lock all affected rows, ordered by product_id
-- (issued by IInventoryRepository.GetForUpdateAsync via FromSql; rows are then EF-tracked)
SELECT * FROM pos.inventory_items
 WHERE product_id = ANY(@product_ids) ORDER BY product_id FOR UPDATE;
```

Then the handler loads the affected `products` rows (after the lock, so `average_cost` is current, §7.5) and, per line, calls `InventoryItem.Apply(type, delta, unitCost, source, userId, allowNegativeSale, now)`; for positive costed postings it first folds the line into the product's average cost using the locked balance before `Apply`. Domain computes `quantity_on_hand + delta`, applies the negative-stock rule (§7.3), sets `quantity_after` on the new movement and updates the tracked item. The command's single `SaveChanges` then issues the `UPDATE pos.inventory_items …` and the `INSERT INTO pos.stock_movements …` together, inside the transaction.

- The ordered `FOR UPDATE` takes all row locks up front (deadlock-safe across lines and future terminals), so the balance Domain reads cannot change before commit. `inventory_items` is mutable, so `yourpos_app` holds the UPDATE privilege that `FOR UPDATE` requires. The mapped `xmin` token is checked by EF on the update and is harmless under the lock.
- `AdjustStock` with a counted quantity uses the locked `quantity_on_hand`, computes `delta = counted - current`, and posts an `ADJUSTMENT` movement (zero delta means nothing is posted).
- If the transaction rolls back, neither the movement nor the cache change persists.

### 7.3 Negative stock
**Decision (D3):** a setting `inventory.allow_negative_stock` (JSON: `inventory.allowNegativeStock`, §11), **default `true`**, which allows negative stock with a visible warning. The setting governs **`SALE` movements only**. `ADJUSTMENT` and `DAMAGE` may **never** drive `quantity_on_hand` below zero, whatever the setting: a stock-reducing one is rejected if it ends below zero, while a positive `ADJUSTMENT` toward zero from a negative balance is allowed (Phase 2 ruling).

Justification for a small shop:
- At the till, the product is physically in the customer's hand. Blocking the sale because the books lag reality (a purchase not yet entered, a miscount) loses a real sale and pushes cashiers toward workarounds such as fake adjustments, which damage data more.
- Negative stock is a visible, auditable data-quality signal. The checkout shows a non-blocking warning. Negative items head the low-stock report and dashboard, and are fixed with a traceable ADJUSTMENT or a late purchase entry.

The rule lives in Domain: `InventoryItem.Apply` returns a failure when the resulting balance is `< 0` and (a) the movement is `ADJUSTMENT` or `DAMAGE`, or (b) the movement is `SALE` and `allowNegativeSale` (the setting, passed in by the handler) is `false`. The handler returns that failure and the transaction rolls back.

There is no `CHECK (quantity_on_hand >= 0)`, because the rule is configurable.

### 7.4 Reconciliation queries
The first query is run by the health check's deep mode (`RunIntegrityCheckCommand`), by a Manager "Verify inventory" action (the same command), and by integration tests after every scenario:

```sql
-- 1. Cache vs ledger
SELECT ii.product_id, ii.quantity_on_hand,
       COALESCE(SUM(sm.quantity_change), 0) AS ledger_qty
FROM pos.inventory_items ii
LEFT JOIN pos.stock_movements sm ON sm.product_id = ii.product_id
GROUP BY ii.product_id, ii.quantity_on_hand
HAVING ii.quantity_on_hand <> COALESCE(SUM(sm.quantity_change), 0);

-- 2. Running-balance continuity (latest movement's quantity_after equals cache)
SELECT DISTINCT ON (sm.product_id) sm.product_id, sm.quantity_after, ii.quantity_on_hand
FROM pos.stock_movements sm JOIN pos.inventory_items ii USING (product_id)
ORDER BY sm.product_id, sm.seq DESC;  -- filter rows where they differ (R13: seq, not occurred_at)
```

Any mismatch is a defect. It is reported, never silently "fixed". Repair is the explicit Owner action **`RebuildInventoryCacheCommand`** (permission `inventory.reconcile`, Owner only, blocked in Restricted mode; R12): under the D2 row lock it sets `quantity_on_hand := Σ quantity_change` for the affected products, writes no stock movement (the ledger is already authoritative), and is audited as `inventory.cache_rebuilt` with old and new values per product. Differences against a **physical count** are a separate matter and are corrected afterwards with `AdjustStockCommand` (a traceable `ADJUSTMENT` movement).

### 7.5 Cost: moving weighted average (U7)
`products.average_cost` (`numeric(19,4)`) is the **moving weighted-average cost**. It replaces the earlier "last purchase cost" (`cost_price`).

**Formula,** applied per positive costed posting, in line order, under the product's `inventory_items` row lock (D2 step 3), with `on_hand_before` = the locked `quantity_on_hand` before the movement:

```text
if on_hand_before <= 0:  new_avg = unit_cost
else:                    new_avg = (on_hand_before × avg + qty × unit_cost) / (on_hand_before + qty)
new_avg = round(new_avg, 4, MidpointRounding.AwayFromZero)
```

| Movement | `stock_movements.unit_cost` | Average |
|---|---|---|
| `PURCHASE` | line unit cost | folded in |
| `RETURN` (restocked) | original `sale_items.unit_cost` | folded in |
| `INITIAL_STOCK` | unit cost entered by the user (required) | folded in (stock is 0 before it, so `new_avg = unit_cost`) |
| `ADJUSTMENT` positive | current average | unchanged |
| `ADJUSTMENT` negative, `DAMAGE`, `SALE` | current average | unchanged |

- The computation lives in the Domain (`WeightedAverageCostPolicy`, `ARCHITECTURE.md` §3.2); the handler persists `products.average_cost` in the command's `SaveChanges` (`xmin` checked). Because every avg-changing posting holds the inventory row lock and reads the product after taking it, updates for one product are serialized.
- **Negative stock:** a sale into negative stock leaves the average unchanged; the next positive costed posting resets it to its own unit cost (`on_hand_before <= 0`).
- **Audit:** every actual change by a posting is audited as `product.cost_changed` (`{productId, oldCost, newCost, source: purchase|return|initial_stock, sourceId}`), one event per product per command.
- **Correction (U14):** `CorrectAverageCostCommand { ProductId, NewAverageCost, Reason }` (permission `inventory.cost.correct`, Owner only, not override-eligible, step-up; blocked in Restricted/Invalid) sets `products.average_cost` directly (`>= 0`, 4 dp, away from zero; `Reason` 3–200 characters) under the product's `inventory_items` row lock, audited `product.cost_corrected` (`{productId, oldAverageCost, newAverageCost, quantityOnHand, reason}`). It writes **no** stock movement and **never** changes `sale_items.unit_cost`, `stock_movements.unit_cost` or any completed document: historical cost and gross profit stay as recorded; only later postings and sales use the corrected value.
- **Snapshots:** `sale_items.unit_cost` snapshots `average_cost` at sale time. Gross profit estimate = Σ(`line_total` excluding tax) − Σ(`quantity × unit_cost`) over sale lines, minus the same for returned quantities; reports never read the current average for history.
- `RebuildInventoryCacheCommand` (§7.4) changes neither the ledger nor the average.
- Inventory valuation at a point in time = Σ over products of `quantity_on_hand × average_cost` (current), or from the ledger's `unit_cost` for historical reports.

## 8. Cash model

Expected cash for a session (D1: `payments`/`returns` are the source of truth for till cash; `cash_movements` hold only non-sale drawer effects):

```text
expected = opening_amount
         + Σ payments.amount        WHERE method='CASH'  AND sale.cash_session_id = S
         − Σ returns.refund_total   WHERE refund_method='CASH' AND cash_session_id = S
         + Σ cash_movements.amount  WHERE type IN ('CASH_IN','EXPENSE_VOID')      AND session = S
         − Σ cash_movements.amount  WHERE type IN ('CASH_OUT','EXPENSE_PAYOUT')   AND session = S
```

- `payments.amount` is already net of change, so cash sales contribute exactly what stays in the drawer.
- **Expenses paid from the drawer** appear only through their `EXPENSE_PAYOUT` movement, which `CreateExpense` creates in the same transaction. `expenses.amount` is never summed here, so nothing is double-counted.
- **Session rules:**
  - Every sale, return, cash movement, drawer-paid expense, and drawer-paid expense void references the session that was open at the time.
  - The command takes `SELECT ... FROM cash_sessions WHERE status='OPEN' FOR UPDATE` as the **first** lock of its transaction (D2), so posting to a closed session is impossible and postings serialise with the close. (`cash_sessions` is mutable while open, so `yourpos_app` holds the UPDATE privilege that `FOR UPDATE` requires.)
- **CloseCashSession:**
  - Takes `FOR UPDATE` on the session row, which waits for in-flight postings.
  - Computes `expected_amount` with the query above, then stores `counted_amount`, `closed_*`, and `closing_note`.
  - `difference_amount` is generated.
  - The session then freezes (§5).
- The session summary report re-derives each component with the same query, grouped by type. It is used for the close screen and the printed Z-style summary.

---

## 9. Transaction boundaries (DB view)

Each command below is one `READ COMMITTED` transaction. The locks named give correctness without SERIALIZABLE retries. The audit row is inserted in the same transaction.

**Lock order (D2, extended by U2), always in this sequence and only the steps a command needs:** (1) the open `cash_sessions` row `FOR UPDATE`; (2) `pg_advisory_xact_lock` keyed on the original sale id (returns only); (3) `inventory_items` rows `FOR UPDATE` ordered by `product_id`; (4) **last**, the `document_counters` row (number allocation, §6). The `checkout_drafts` row is outside the order: `CompleteSale` deletes it in its final `SaveChanges`, and its only other writers take no other lock. `yourpos_app` cannot `SELECT … FOR UPDATE` insert-only tables (no UPDATE privilege), hence the advisory lock for sales. Other mutable aggregates (`products`, `application_settings`, master data) use `xmin` optimistic concurrency.

**Session safety settings (Phase 2 review).** Every app connection starts with `lock_timeout` (default 5 s) and `idle_in_transaction_session_timeout` (default 60 s) through the Npgsql `Options` startup parameter (`Database:LockTimeoutSeconds`, `Database:IdleInTransactionTimeoutSeconds`). A lock wait beyond the timeout fails with SQLSTATE `55P03` and is reported as a `Conflict` (`Persistence.LockTimeout`, "busy, try again"), never as "database unavailable"; a leaked transaction is ended by the server (`25P03`, reported as database unavailable) and releases its locks. EF Core automatic savepoints are disabled inside command transactions, so a failed `SaveChanges` aborts the whole transaction (nothing after it can commit, and no allocated number can be committed without its document); `IUnitOfWork.CommitAsync` then throws instead of letting PostgreSQL silently turn the `COMMIT` into a rollback.

| Command | Locks / ordering |
|---|---|
| CompleteSale | session `FOR UPDATE` → `inventory_items FOR UPDATE` (product_id ascending) → read products (prices, `average_cost`) → validate → allocate `SALE` number (counter `UPDATE … RETURNING`, locked last) → sale, lines, payments → `InventoryItem.Apply` → delete `checkout_drafts` row → audit → one `SaveChanges` → `COMMIT` |
| ReceivePurchase | `inventory_items FOR UPDATE` (ascending) → read products → allocate `PURCHASE` number (last) → purchase and lines → fold into `products.average_cost` (`xmin`) + `InventoryItem.Apply` per line → audit (`purchase.received`, `product.cost_changed`) |
| ProcessReturn | session `FOR UPDATE` → advisory lock on sale → over-return check → `inventory_items FOR UPDATE` for restocked lines (ascending) → allocate `RETURN` number (last) → return and lines → fold into `average_cost` at the original line cost + `InventoryItem.Apply` → audit |
| AdjustStock | `inventory_items FOR UPDATE` → read product → (`INITIAL_STOCK`: fold into `average_cost`) → `InventoryItem.Apply` → audit |
| SaveCheckoutDraft | one atomic upsert of the `checkout_drafts` row (no other lock): writes nothing if `cart_id` is already a sale, if the stored draft belongs to another user (U13) or if the stored draft of the **same cart** is newer (`updated_at`; a new cart of the same owner is never refused because of clock skew); returns `DraftSaveOutcome` `Saved`/`CartAlreadyCompleted`/`OwnedByAnotherUser`/`Stale` |
| CorrectAverageCost (U14) | `inventory_items FOR UPDATE` (the one product) → read product (`xmin`) → update `products.average_cost` → audit `product.cost_corrected` (no stock movement) |
| ClearCart | (non-empty cart) delete the `checkout_drafts` row → audit `cart.cancelled` `{cartId, itemCount, quantityTotal, approxTotal, currency, reasonCode?}` (U12); an empty cart is a no-op with no audit row |
| VoidCart / VoidCheckoutDraft | delete the `checkout_drafts` row → audit `cart.voided` (same fields; VoidCheckoutDraft adds `draftOwnerId`, `approverId?`; U12/U13) |
| RebuildInventoryCache | `inventory_items FOR UPDATE` (ascending) → Σ ledger per product → `InventoryItem.RebuildCache` → audit (`inventory.cache_rebuilt`) |
| OpenCashSession | insert (the unique partial index rejects a second OPEN) → audit |
| RecordCashMovement | session `FOR UPDATE` → insert `CASH_IN`/`CASH_OUT` → audit |
| CloseCashSession | session `FOR UPDATE` → compute expected → update → audit |
| CreateExpense | (drawer: session `FOR UPDATE`) → insert expense → (drawer: `EXPENSE_PAYOUT` movement) → audit |
| VoidExpense | (drawer-paid: session `FOR UPDATE`) → update void columns (`trg_expenses_void_once`) → (drawer-paid: `EXPENSE_VOID` movement) → audit |

Receipt printing and the automatic cash-drawer open run after commit, only for enabled devices, as separate commands; they never share or undo the business transaction (`ARCHITECTURE.md` §8.1, §15; U10). Their only DB writes are audit rows (print retry, reprint, manual or test drawer open, `cash_drawer.opened`).

---

## 10. Permissions, roles, and the initial Owner

- **Seeding by migration.**
  - `permissions` rows (the baseline codes, final matrix per `SECURITY.md`) and the three system `roles` with fixed UUIDs are inserted by EF migrations as raw `migrationBuilder.Sql` `INSERT … ON CONFLICT DO NOTHING` only (never `InsertData`/`HasData`, which would later overwrite customer changes; §15a).
  - Default `role_permissions` follow the SECURITY.md matrix. Owner gets every permission.
- **Evolving permissions.** A later migration that introduces a permission:
  - inserts the permission,
  - grants it to Owner,
  - grants it to Manager/Cashier only if SECURITY.md says so, using `ON CONFLICT DO NOTHING`.

  Migrations never delete or rewrite role/permission links that a customer changed. Removing a permission is a reviewed contract step: code stops using it, then a later migration deletes its links and row.
- **Owner invariant:** at least one active user with the Owner role must always exist. The app handler rejects the change, and the deferred constraint trigger `trg_users_owner_invariant` is the DB backstop (D10, §5).
- **First-run setup (no default password):**
  1. The migrations create no users.
  2. On startup, if `users` is empty, the app shows the **First-Run Setup** wizard (`DEPLOYMENT.md` §7: license import first, then store details, then Owner). It collects the store name, currency, and time zone, plus the Owner username and password (policy per SECURITY.md).
  3. `CreateInitialOwnerCommand` runs in one transaction under `pg_advisory_xact_lock(<setup key>)` (Phase 4: `hashtextextended('setup:first_run', 0)`, reserved; Infrastructure `FirstRunSetupLock`). It re-checks that `users` is still empty, inserts the Owner, the `owner_recovery` row and the settings, and writes the `user.initial_owner_created` audit event (`SECURITY.md` §5.6). `InstallInitialLicenseCommand` (the wizard's first step) takes the same setup lock and rejects unless `users` is empty (`ARCHITECTURE.md` §9.2, R11).
  4. After that, the setup screen is unreachable.
- **Recovery** from a lost Owner password is defined in `SECURITY.md`. It is not a DB backdoor.

---

## 11. ApplicationSetting shape

**Decision:** key/value rows where the value is a **typed JSONB section document**. It is neither one row per scalar nor a wide single-row table with typed columns.

| key | example value (abridged) |
|---|---|
| `store` | `{"name":"…","address":"…","phone":"…","timeZone":"Asia/Beirut","defaultUiLanguage":"en"}`. `defaultUiLanguage` `en`\|`ar` (U1): the UI language before login and for users whose `preferred_language` is NULL. |
| `currency` | `{"code":"USD","symbol":"$","symbolPosition":"prefix","minorUnits":2,"decimalSeparator":".","groupSeparator":",","cashDenominations":[1,5,10,20,50,100]}`. `minorUnits` 0–3; `symbolPosition` `prefix`\|`suffix`; `cashDenominations` is an ascending list of positive decimals (notes and coins in the store currency) used for the checkout quick-tender buttons (`DESIGN-SYSTEM.md` §9.4). |
| `currency` (LBP example) | `{"code":"LBP","symbol":"ل.ل.","symbolPosition":"suffix","minorUnits":0,"decimalSeparator":".","groupSeparator":",",…}` formats 150000 as `150,000 ل.ل.` (Western digits, U1). Nothing LBP-specific is hard-coded; this is configuration only. |
| `tax` | `{"enabled":true,"pricesIncludeTax":true,"defaultRatePercent":11}` |
| `receipt` | `{"footer":"…","showCashier":true,"language":"en"}`. `language` `en`\|`ar` (U1): receipt language, independent of the UI language; Arabic receipts print as raster images (`ARCHITECTURE.md` §15). |
| `inventory` | `{"allowNegativeStock":true,"defaultMinStock":5}` (`allowNegativeStock` = `inventory.allow_negative_stock`, D3) |
| `sales` | `{"maxDiscountPercentWithoutOverride":10}` (the cashier discount ceiling, `SECURITY.md` §7.2) |
| `security` | `{"idleLockMinutes":10}` (1–60, `SECURITY.md` §6.2) |

All DB sections are **business settings**, changed with `settings.manage` (Owner, step-up). The Licensing and Owner-recovery data are not settings sections.

Justification:
- Each section maps to one strongly typed C# record with a validator. Unknown keys and invalid documents are rejected in the Application layer. The DB guarantees that the value is an object, and `xmin` guards concurrent edits of a section.
- A section is read and saved atomically, which matches the settings screens.
- Adding a field within a section needs no DDL. Defaults live in the C# record, and a `schema_version` bump plus in-code upgrader handles shape changes.
- New sections and their defaults are still seeded by migrations, so a fresh database is complete.
- A wide typed table would need a migration for every setting tweak. Per-scalar rows would lose atomicity and structure.

**Changing currency** is rejected by the app once any sale, purchase, return, or expense exists (D16). History has no per-row currency snapshot, because V1 is single-currency.

**Machine-local settings do NOT live in the database.** These are the `Hardware` section (U10: receipt printer and cash drawer enable flags, both disabled by default; printer name and width, receipt layout; drawer connection `ThroughReceiptPrinter`|`Direct`, pin, pulse timing, direct port), scanner timing, the backup location, schedule, and retention (changed with `settings.device.manage`, D12), and the database connection (installer-owned). They live in `%ProgramData%\YourPOS\config\` (`appsettings.machine.json` and `connection.json`; `ARCHITECTURE.md` §12, `SECURITY.md` §10), for two reasons:
- Backups must work when the DB is down.
- Restoring a backup must not change where backups go, which printer is used, or whether the printer and drawer are enabled (hardware settings are not in the backup and are not restored).

---

## 12. Migration policy

- **EF Core migrations are the only way the schema changes.** There are no manual DDL edits on any customer database, ever (§7 Phase 2).
- **Review.** Every migration is reviewed. The PR includes the generated SQL (`dotnet ef migrations script --idempotent`), the grants it adds, and its data-safety classification: rollback-safe, requires coordinated rollback, or irreversible.
- **Delivery.** Migrations are applied in process by `DatabaseSchemaDeployer` (Infrastructure, `Persistence/Schema/`): `MigrateAsync` as `yourpos_owner` → `routines.sql` → `grants.sql`. The installer, the upgrader (`--maintenance upgrade-db`), repair and restore call this deployer; a bare `efbundle.exe` is not used on its own because it would skip the routines and grants steps (Phase 18 decides the packaging, which must wrap the deployer).
  - No shipped path ever passes a target migration (`Down()` drops every business table; it exists for development only).
  - The installer or upgrader runs it as `yourpos_owner` (`DEPLOYMENT.md`).
  - Each migration runs in its own transaction. PostgreSQL DDL is transactional, so a failed migration leaves the previous schema intact.
  - Non-transactional operations (`CREATE INDEX CONCURRENTLY`, `ALTER TYPE ... ADD VALUE`) are not used.
- **Backup before migrate.**
  - The upgrader takes a validated `pg_dump` backup (kind `pre-upgrade`, see `BACKUP-RESTORE.md`) before applying pending migrations, and aborts the upgrade if the backup fails.
  - The app never auto-migrates on startup (D16).
  - If the app finds pending migrations, it blocks business use and shows a maintenance screen. An Owner-confirmed "Upgrade database" action relaunches the same executable in elevated maintenance mode (`YourPOS.exe --maintenance upgrade-db`, UAC; the elevated process re-authenticates the Owner, as for restore, D14), because only an elevated process can read the `yourpos_owner` credential (`SECURITY.md` §10). It runs the same backup-then-bundle path. Installer Repair (`DEPLOYMENT.md` §9) is the alternative route.
- **Version skew.** If the database contains migrations unknown to the app (DB newer than app, e.g. after a downgrade reinstall), the app refuses to run and shows a clear error. Schema downgrades are not supported. Recovery is reinstalling the matching version or restoring a matching backup.
- **Expand/contract** for every post-V1 change that affects existing data: add nullable or new structures → deploy code that writes both → backfill → switch reads → drop old structures in a later release. Destructive steps (dropping columns or tables, narrowing types) must be called out in review and never ride along with feature migrations.
- **Seed data** (permissions, system roles, default settings) lives only in migrations (§10).
- **Grants and routines.** Grants live only in the canonical `grants.sql` (§13.1) and the trigger functions/triggers only in `routines.sql` (§13.2), not in individual migrations. The PR that adds a table adds its line to `grants.sql` and its row to the §5 matrix. Every run of the migration bundle (installer, upgrade, `--maintenance upgrade-db`, repair, restore, dev bootstrap, test fixture) is followed by `routines.sql` and then `grants.sql`. The privilege-drift test guards this.

---

## 13. Database roles

Roles are created by the installer. Passwords are generated, and credential storage is per `SECURITY.md` (DPAPI-protected).

| Role | Attributes | Used by | Privileges |
|---|---|---|---|
| `postgres` (cluster superuser) | superuser | Installer and elevated maintenance only (provisioning, credential rotation, `reset-owner`) | Creates the three YourPOS roles and the database. Never used by the app at runtime, never used for restore (D8). |
| `yourpos_owner` | `LOGIN NOSUPERUSER CREATEDB NOCREATEROLE`, member of `pg_signal_backend` | Migration bundle, restore, validation scratch restores (elevated maintenance mode only) | Owns database `yourpos`, schemas `pos` and `ext` (`pg_trgm` is created in `ext`, §2.1), and all objects. DDL. Runs `routines.sql` and `grants.sql` (§13.1–13.2). `CREATEDB` is needed for restore-to-new-DB and test restores; `pg_signal_backend` lets restore terminate leftover app sessions (`BACKUP-RESTORE.md` §6). |
| `yourpos_app` | `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT`, `CONNECTION LIMIT 10` (coupled to the app's `Database:MaxPoolSize`, default 8, validated ≤ 9 so one connection stays free for the headless scheduled backup; change both together) | The running POS app (least-privilege DML), including the audit row of the headless scheduled backup | `CONNECT` on `yourpos`, `USAGE` on schemas `pos` and `ext` (no `CREATE`), DML per the §5 matrix (including column-level `UPDATE (next_number)` on `document_counters` and full DML on `checkout_drafts`), `USAGE, SELECT` on sequences (identity sequences only in V1), `SELECT` on `__EFMigrationsHistory` |
| `yourpos_backup` | `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE`, member of `pg_read_all_data` | `pg_dump` for every backup kind (manual, scheduled, session-close, pre-upgrade, pre-restore) (D8) | `CONNECT` on `yourpos`; read-only through `pg_read_all_data`; nothing else |

Setup rules (role-level, installer/bootstrap; per-database rules are in `grants.sql`, §13.1):
- `ALTER ROLE yourpos_app SET search_path = pos` (pg_trgm references are schema-qualified, §2.1)
- The default privileges **fail closed**: `ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos GRANT SELECT ON TABLES TO yourpos_app` (and `USAGE, SELECT ON SEQUENCES`) only. Write privileges are granted explicitly per table in `grants.sql`, so a forgotten grant leaves a table read-only, not writable.

### 13.1 Canonical grants artifact: `grants.sql` (R7)

A versioned, idempotent SQL file shipped with the app (`%ProgramFiles%\YourPOS\sql\grants.sql`, source in `src/YourPOS.Infrastructure/Persistence/Sql/`). It is **generated from and kept in sync with** the §5 matrix (the grant-matrix test fails on any difference). It is executed as `yourpos_owner` by Infrastructure over Npgsql (no `psql.exe` is shipped), against whatever database it is connected to (it uses `current_database()` in a `DO` block, so it works on `yourpos` and on the `yourpos_restore_<ts>` / `yourpos_verify_<ts>` scratch databases). Contents, in order:

1. `REVOKE ALL ON DATABASE <current> FROM PUBLIC`; `GRANT CONNECT ON DATABASE <current> TO yourpos_app, yourpos_backup`.
2. `REVOKE ALL ON SCHEMA public, pos, ext FROM PUBLIC`; `GRANT USAGE ON SCHEMA pos, ext TO yourpos_app` (no `CREATE`).
3. `REVOKE ALL ON ALL TABLES IN SCHEMA pos FROM yourpos_app`, then the per-table grants of the §5 matrix (including the column-level `UPDATE` on the three `expenses` void columns, the column-level `UPDATE (next_number)` on `document_counters`, `DELETE` on `checkout_drafts`, and `SELECT` on `__EFMigrationsHistory`).
4. `GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA pos TO yourpos_app`.
5. The fail-closed default privileges above (they are per database, so a scratch database needs them too).

`yourpos_backup` needs nothing beyond `CONNECT`, because `pg_read_all_data` covers reads. **When it runs:** after every migration bundle run, and after every restore or test restore, **before** the swap (`BACKUP-RESTORE.md` §6). Because every statement is a `REVOKE`/`GRANT`, re-running it is harmless.

### 13.2 Canonical routines artifact: `routines.sql` (R14)

The three state-dependent trigger functions and their triggers (`trg_cash_sessions_guard`, `trg_expenses_void_once`, `trg_users_owner_invariant`, §5) are defined **only** in `routines.sql`, shipped next to `grants.sql`. It first drops every function and trigger in schema `pos`, then re-creates the canonical set (`CREATE FUNCTION … SECURITY INVOKER SET search_path = pos`, `CREATE [CONSTRAINT] TRIGGER`). It runs after every migration bundle run and after every restore, before `grants.sql`. Migrations therefore never depend on the presence of a routine, and a restored dump can never bring its own function or trigger into the live database (restore also omits them from the dump's TOC, `BACKUP-RESTORE.md` §6). An integration test asserts that after migrations + `routines.sql` the set of functions/triggers in `pos` equals the canonical list.

PostgreSQL listens on `localhost` only, and `pg_hba.conf` allows only `host yourpos yourpos_app,yourpos_backup`, `host all yourpos_owner` (the owner must also reach the `yourpos_restore_*` / `yourpos_verify_*` scratch databases, `BACKUP-RESTORE.md`) and `host all postgres`, on `127.0.0.1/32` and `::1/128`, with `scram-sha-256`. The complete file is in `SECURITY.md` §9.2; provisioning in `DEPLOYMENT.md` §5.4.

---

## 14. Database health check

`IDatabaseHealthCheck` runs at startup, before login, and on demand from Settings. Each check produces a categorized result that the app maps to the §33 categories.

| Check | Failure category |
|---|---|
| Open a connection within 5 s (`SELECT 1`) | Database unavailable (with guidance: is the PostgreSQL service running?) |
| `server_version_num >= 170000`, encoding `UTF8` | Configuration failure |
| Collation (P2-2, kind `Collation`): `pg_database.datlocprovider = 'b'` (builtin), `datlocale = 'C.UTF-8'`, and `LC_CTYPE` not `C`/`POSIX` | Configuration failure |
| `current_user = 'yourpos_app'` and `NOT rolsuper` | Configuration failure. The app refuses to run as a privileged role. |
| Session `TimeZone` = `UTC` (Npgsql sets it and the check verifies) | Configuration failure |
| Migrations: applied == assembly migrations | Pending → maintenance/upgrade screen. Unknown applied migration → refuse to run. |
| Extension `pg_trgm` present in schema `ext` | Configuration failure |
| The three canonical triggers (`DATABASE.md` §13.2) exist and are enabled; `trg_users_owner_invariant` is `DEFERRABLE INITIALLY DEFERRED` (kind `SchemaRoutines`) | Configuration failure (deployment incomplete: re-run the deployer) |
| `USAGE` on `pos` and a representative sample of the §5 privilege matrix, both granted and withheld (e.g. `INSERT` but no `UPDATE` on `sales`, column `UPDATE (next_number)` on `document_counters`) (kind `Privileges`) | Configuration failure (re-run `grants.sql`) |
| `SELECT` on `__EFMigrationsHistory` (kind `MigrationHistoryAccess`) | Configuration failure |
| At most one `OPEN` cash session (sanity) | Warning, logged |
| **Deep mode** (on demand, never at startup): inventory reconciliation (§7.4), payment balance `Σpayments = sales.total` per sale, returns ≤ sold, document-number reconciliation (§6: `next_number = max + 1` and no unexplained gaps, per type; restore-retired ranges are explained, U2-R) | Reported as data-integrity warnings, logged, audited as `database.integrity_checked` (`RunIntegrityCheckCommand`) |

The startup checks are cheap (a few catalog queries).

---

## 15. Development and test workflow (developer machines and CI only)

Docker is **never** required on customer machines (§2).

- **Local development:** a Docker Compose file in the repo (added in Phase 2) runs `postgres:17` bound to `127.0.0.1:5432`, with a dev-only `.env`.
  - A dev bootstrap script creates `yourpos_owner`, `yourpos_app` and `yourpos_backup` exactly as the installer does, so privilege bugs surface in development.
  - The app's dev configuration points at it. Migrations are applied with `dotnet ef database update` as the owner role, followed by `routines.sql` and `grants.sql` (§13.1–13.2), exactly as in production.
  - A PostgreSQL installed natively on Windows works too, with the same bootstrap script.
- **Integration tests:** `Testcontainers` for .NET (`Testcontainers.PostgreSql`) starts a disposable `postgres:17` per test run.
  - The run applies all migrations through the same `MigrateAsync` path as the bundle, then `routines.sql` and `grants.sql`, then runs tests as `yourpos_app` so that grants are exercised.
  - Isolation: each test class uses its own database cloned from a migrated template (`CREATE DATABASE … TEMPLATE`), or Respawn-style cleanup. Append-only tables are cleared only by the owner-role fixture.
  - Required test suites: migrations from empty DB, the privilege matrix (§5), immutability triggers, each transaction boundary (§9) including rollback-on-failure, concurrency cases (two concurrent sales on the same product and the correct `quantity_after` sequence in `seq` order; closing a session while a sale posts; a second OPEN session is rejected), reconciliation queries, and the document counters (a rolled-back `CompleteSale`/`ProcessReturn`/`ReceivePurchase` consumes no number; concurrent completions get consecutive numbers; the reconciliation check passes after every scenario), the checkout draft (upsert, delete in the `CompleteSale` transaction, stale-save guard), and the weighted-average cost (§7.5).
- **Dev seed data:** a separate, opt-in `dev-seed` command populates sample products and sales. It is never part of migrations and never shipped.

---

## 15a. Phase 2 implementation record

The initial migration `20261004151532_InitialSchema` (`src/YourPOS.Infrastructure/Persistence/Migrations/`) implements this document. Deviations and additions, all reviewed by the Project Lead:

- **Data-safety class:** initial schema; rollback = drop the database (no customer data exists before go-live).
- **Preamble** uses `CREATE SCHEMA IF NOT EXISTS pos; CREATE SCHEMA IF NOT EXISTS ext; CREATE EXTENSION IF NOT EXISTS pg_trgm SCHEMA ext;` (§2.1 shows the bare forms), because the dev/test bootstrap (`database-bootstrap.sql`), the installer and the restore routine may create the schemas first. `Down()` drops the tables only and keeps `pos`, `ext` and `pg_trgm`.
- **Expression and partial unique indexes** EF cannot model are raw SQL at the end of `Up()`: `ux_categories_name_ci`, `ux_products_sku_ci`, `ux_suppliers_name_ci`, `ux_expense_categories_name_ci`, `ux_users_username_ci`, `ux_roles_name_ci`, `ux_purchases_supplier_id_invoice_ref`, `ux_cash_sessions_single_open`.
- **Additional names** not spelled out in §3: line-number uniques `ux_purchase_items_purchase_id_line_number`, `ux_return_items_return_id_line_number`; FK indexes required by §2.6 `ix_application_settings_updated_by_user_id`, `ix_audit_logs_approver_user_id`, `ix_cash_movements_user_id`, `ix_cash_sessions_opened_by_user_id`, `ix_cash_sessions_closed_by_user_id`, `ix_expenses_voided_by_user_id`, `ix_document_number_retirements_document_type`. Every CHECK has an explicit `ck_<table>_<rule>` name.
- **`fk_barcodes_products_product_id`** is `RESTRICT` in the database; the EF model maps it as client-side cascade so that `Product.RemoveBarcode` deletes the orphaned barcode row in the same `SaveChanges`.
- **Seed data** (§10, §11) is a literal `INSERT … ON CONFLICT DO NOTHING` script in the migration, generated once from `Persistence/Seed/InitialReferenceData` (never EF `HasData`, which would later overwrite customer changes): 42 permissions, the 3 system roles (Owner `01920000-0000-7000-8000-000000000001`, Manager `…0002`, Cashier `…0003`), default role links (Owner 42, Manager 36, Cashier 10; SECURITY.md §7.2 ✓ only), the three document counters at 1 and 7 settings sections. No users.
- **Trigger errors** (`routines.sql`): SQLSTATE `YP001` `cash_session_closed`, `YP002` `cash_session_invalid_change` (opening fields, invalid status change, deleting an open session), `YP003` `expense_already_voided`, `YP004` `expense_invalid_change` (any non-void column), `YP005` `owner_invariant` (checked at commit; serialized by the reserved advisory lock key `users:owner_invariant`). Infrastructure translates all five to `BusinessRule` errors with the `PersistenceConflictCodes` codes.
- **Deployment order** (dev/test now, installer in Phase 18): roles (superuser, `roles-bootstrap.sql`, passwords as bound parameters with statement logging off) → `CREATE DATABASE … OWNER yourpos_owner` → `database-bootstrap.sql` (superuser) → migrations as `yourpos_owner` → `routines.sql` → `grants.sql` (`DatabaseProvisioner`, `DatabaseSchemaDeployer`; `docs/DEVELOPMENT-DATABASE.md`).
- **Phase 2 review fixes (2026-10-05):** `ck_barcodes_code_format` also rejects control characters; every FK is `RESTRICT` except `fk_role_permissions_roles_role_id` (`CASCADE`), asserted by a schema test because the barcodes FK is mapped as client cascade in the EF model (a future migration touching that FK must re-state `Restrict`); the health check verifies triggers and privileges (§14); session `lock_timeout`/`idle_in_transaction_session_timeout` and no auto-savepoints (§9); SQLSTATE `55P03` → `Conflict` (`Persistence.LockTimeout`), `42501` → configuration failure with its own log event (privilege drift); locked rows (and unchanged tracked products of the same ids) are re-read after `FOR UPDATE` so an entity tracked earlier in the scope never keeps stale stock or `average_cost` values, and a locked inventory row with unsaved changes is refused (`ARCHITECTURE.md` §5); the health check skips privilege probes on columns a pending migration has not created yet (reported as pending migrations).
- **Database collation (P2-2, 2026-10-05):** every database is created with `CREATE DATABASE … TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8'` `LC_COLLATE 'C.UTF-8' LC_CTYPE 'C.UTF-8'` (`DatabaseProvisioner.CreateDatabaseStorageClause`). The builtin provider gives code-point ordering and stable Unicode `lower()`/`upper()` that no OS/ICU update can change, so the `lower()` unique indexes never need a collation-driven REINDEX, and a plain btree serves prefix `LIKE`. The libc `LC_CTYPE` must **not** be `C`/`POSIX`: pg_trgm classifies characters through it, and under `C` every Arabic letter is a non-word character (no trigrams, Arabic search broken). Linux dev/test use `C.UTF-8`; the Windows installer (Phase 18) keeps the builtin part and passes a UTF-8 Windows locale such as `'en-US'` for `LC_COLLATE`/`LC_CTYPE`. `database-bootstrap.sql` refuses (SQLSTATE `22023`) a database that violates this, and the health check reports it (§14). Ordered text in reports is code-point order; user-facing sorting is culture-aware in the app.
- **Customer phone digits (P2-3, 2026-10-05):** `customers.phone_digits` + `ix_customers_phone_digits` replace `ix_customers_phone` (§3.3).
- **Negative stock (D3) clarification:** a stock-*reducing* `ADJUSTMENT`/`DAMAGE` may never end below zero; a positive `ADJUSTMENT` that moves an already negative balance toward zero is allowed.

## 16. Open Questions / Objections for Project Lead

0. **Resolved by the owner on 2026-10-05 (`ROADMAP.md` P2-1…P2-3); original findings:** (a) out-of-database document-number high-water mark for disaster restore (§6); (b) database locale/collation pinning (`LOCALE_PROVIDER builtin LOCALE 'C.UTF-8'` recommended, PostgreSQL 17) so `lower()` unique indexes and btree text ordering cannot drift with OS/ICU updates — decide before Phase 18; (c) `ix_customers_phone` cannot serve prefix or digits-only lookups under a non-C collation — decide normalised `phone_digits` + `text_pattern_ops`/trigram in Phase 9 (new index only, no data loss).

1. **Returns without a receipt.** **Decided by the owner (U3):** not allowed in V1; `returns.sale_id` stays required. A Manager-authorized no-receipt return is future work (it would need a new permission, a manual refund price and a product reference on the return line).
2. **Expense void permission.** **Resolved (D9):** `expenses.void` (Owner, Manager) added to the `SECURITY.md` §7.2 matrix; `VoidExpenseCommand`.
3. **Gapless document numbers.** **Decided by the owner (U2):** `document_counters` (§6) replaces the sequences; the D16 "gaps accepted" default is superseded.
4. **Cost method.** **Decided by the owner (U7):** moving weighted average on `products.average_cost` (§7.5), with the negative-stock reset rule. (The earlier idea of keeping it on `inventory_items` was not taken: the Project Lead ruling keeps cost on the product, and the inventory row lock already serializes updates.)
5. **Currency changes after go-live.** **Resolved (D16):** currency is locked after the first transaction. A store re-denominating (e.g. LBP→USD) would need a planned migration or "new store file".
6. **Sale requires an open cash session even for card-only sales.** **Resolved (D16).** Returns follow the same rule (§3.6).
7. **Minor baseline-consistent deviations to note:**
   - Non-UUID PKs on `permissions` (natural code), `license_information` and `owner_recovery` (single-row), `application_settings` (key), `inventory_items` (shared key `product_id`), `document_counters` (document type) and `checkout_drafts` (terminal id).
   - The `xmin` concurrency token is applied to more tables than the baseline's minimum list.

   Neither contradicts the baseline's intent.
8. **Phase 0 reconciliation additions (Project Lead review requested).** `owner_recovery` table (storage for `SECURITY.md` §5.5); `audit_logs.outcome/approver_user_id/session_id` (`SECURITY.md` §13.2); `payments.reference` (`DESIGN-SYSTEM.md` §9.4) and tender types reduced to `CASH`/`CARD` to match `ARCHITECTURE.md` F7; `yourpos_owner` membership in `pg_signal_backend` (restore).
9. **Owner-decision additions (U1, U2, U4, U7; for Project Lead review).** `document_counters` (§6); `checkout_drafts` with a `cart_id` column beyond the ruling's column list, used by the stale-save guard and equal to the future `sales.id` (§3.4); `users.preferred_language` (§3.8); `store.defaultUiLanguage` and `receipt.language` settings (§11); `search_name` on products, customers and suppliers, maintained by the application instead of an immutable SQL function, because a function-dependent column conflicts with `routines.sql` and the function-free restore (§3.1); `products.cost_price` renamed `average_cost`; `stock_movements.unit_cost` made `NOT NULL` for every movement type (§3.2).
10. **Owner-decision additions (U10–U14).** No schema change: hardware settings are machine-local (§11); `cart.cancelled`, `cart.voided` and `product.cost_corrected` are new audit event types that fit the existing `event_type` CHECK; `sales.draft.void` and `inventory.cost.correct` are new permission rows seeded by migration per §10 (`SECURITY.md` §7.2); draft ownership uses the existing `checkout_drafts.user_id`.
