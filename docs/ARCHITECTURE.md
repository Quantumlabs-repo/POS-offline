# YourPOS — Architecture

| | |
|---|---|
| Status | Phase 0: done (Phase 0 review fixes R1–R22 applied; owner decisions U1–U14 of 2026-09-30 applied; U10–U14 finalize V1: optional hardware, drawer reasons, audited cart cancel, draft ownership, cost correction) |
| Owner | Architecture Agent (Requirements Analysis and Domain Modeling subagents) |
| Governing spec | `CLAUDE.md` in the repository root |
| Related docs | `DATABASE.md`, `LICENSING.md`, `SECURITY.md`, `DESIGN-SYSTEM.md`, `BACKUP-RESTORE.md`, `DEPLOYMENT.md`, `ROADMAP.md` |

This document is the source of truth for **structure, boundaries, and behavior**. It does not repeat these topics, which other documents own:

- Table and column definitions, constraints, indexes, and migrations: `DATABASE.md`
- License format, signature algorithm, device binding, and anti-rollback: `LICENSING.md`
- Password hashing, the permission matrix, credential storage, and ACLs: `SECURITY.md`
- Visual language and WPF resources: `DESIGN-SYSTEM.md`
- Backup and restore mechanics: `BACKUP-RESTORE.md`
- Installer and PostgreSQL provisioning: `DEPLOYMENT.md`

---

## 1. Refined V1 Requirements

### 1.1 Context

This is one Windows PC with one checkout. `YourPOS.exe` talks to a local PostgreSQL service (default `Host=localhost;Port=5432;Database=yourpos`). Nothing runs in the cloud, and the application never needs the internet.

### 1.2 Functional requirements

| # | Area | Requirement (V1) |
|---|---|---|
| F1 | Identity | Local user accounts with username and password. Each user has exactly **one** role (Owner, Manager, or Cashier). Permissions are assigned to roles. Login, logout, and change own password are supported. A manager or owner can reset another user's password and disable a user. On first run, if no users exist, the app requires creating the initial Owner. |
| F2 | Authorization | Every command and query declares its permission code (baseline codes). The Application layer enforces the check. Hiding a UI element is only a convenience. |
| F3 | Catalog | Products with name (one user-entered name in any script; no per-language duplicates, U1), optional SKU, category, sale price, average cost (system-maintained, U7; Owner-only audited correction, U14), tax rate, minimum stock (optional, on `Product`, D11), and an active flag. A product has zero or more barcodes, and each barcode value is unique across the store. Categories are flat in V1 (no nesting). Products can be deactivated but not deleted once referenced. |
| F4 | Inventory | Each product has exactly one `InventoryItem`, which holds quantity on hand. Only stock movements change stock (`PURCHASE`, `SALE`, `RETURN`, `ADJUSTMENT`, `DAMAGE`, `INITIAL_STOCK`). Users can view movement history and the low-stock list. Quantities have 3 decimal places, which covers weighed goods entered by hand. |
| F5 | Partners | Customers (name, phone, email, notes) and suppliers (name, contact details, active flag), with search. A sale can optionally be attached to a customer. The customer purchase history is a query over sales. |
| F6 | Purchasing | A purchase is recorded as **received goods** in one step: supplier, optional supplier invoice reference, and lines (product, quantity, unit cost). It increases stock and folds each line into the product's **moving weighted-average cost** (U7, §3.5). |
| F7 | Checkout | Scan a barcode, search products, add lines, change quantity, and remove lines. Apply a line discount or a sale-level discount within permission limits. Tax follows the store tax mode. Supports split tender (Cash and/or Card; Card is recorded only, with an optional terminal reference), shows change due, and completes atomically. Every sale requires an open `CashSession` (D16). The customer is optional. The active cart is saved as a crash-recovery **draft** (not a sale, no number, no stock or cash effect; U4, §11.4). The invoice number is allocated gaplessly at completion only (U2, §8.1). After commit the receipt prints **if the receipt printer is enabled**, then a cash sale opens the drawer **if the cash drawer is enabled** (both optional, U10, §15); authorized users can reprint when the printer is enabled. Cancelling a non-empty cart is audited (U12); the draft belongs to the cashier who created it (U13). |
| F8 | Cash | One drawer. Open a shift with a starting float, record cash-in and cash-out, open the drawer manually with a predefined reason and optional note (`cash.drawer.open`, U5/U11; only when the cash drawer is enabled, U10), and close with a counted amount. The app shows the expected amount and the difference. Every sale and every return requires an open session. A closed session can never be edited, and an already-open session can still be closed in Restricted license mode (D7). |
| F9 | Returns | Each return references an original sale and its lines. The returnable quantity is the quantity sold minus quantities already returned. The user records a reason and chooses, per line, whether the item goes back to stock. The refund method is Cash (from the open drawer) or Card. The refund amount is the net amount paid per unit, including tax. |
| F10 | Expenses | Expense categories and expense entries (date, amount, category, note, user, payment source). The payment source is `CashDrawer` or `Other`. When the source is `CashDrawer`, the expense also creates an `ExpensePayout` drawer movement in the same transaction. A recorded expense can be voided once (`VoidExpenseCommand`, `expenses.void`, D9); a drawer-paid void creates an `ExpenseVoid` movement. |
| F11 | Reports | Reports: sales by day, date range, product, category, and cashier; payment-method totals; returns; expenses; purchases; gross-profit estimate (based on the cost snapshot stored on each sale line); inventory levels; low stock; stock movements; and cash-session summaries. There is also a dashboard of today's key figures. Users can export to CSV (`data.export`). The cost snapshot is the moving weighted-average cost at sale time (U7). |
| F12 | Audit | The app writes an audit record for every event listed in `CLAUDE.md` §27, inside the same transaction as the business change. Audit records are append-only, and users can search them (`audit.view`). |
| F13 | Settings | Business settings live in the database (`settings.manage`, Owner, step-up): business name, address, phone, time zone, default UI language (U1), currency (code, symbol, symbol position, minor units 0–3, decimal and group separators, cash denominations; `DATABASE.md` §11), tax mode, default tax rate, receipt header/footer and receipt language (U1), default low-stock threshold, negative-stock policy, cashier discount limit, and idle-lock timeout. Machine settings live in a file (`settings.device.manage`, Owner/Manager, D12): Settings → Hardware (receipt printer and cash drawer, each **optional and disabled by default**, U10: printer name, paper width/receipt layout; drawer connection `ThroughReceiptPrinter` | `Direct`, pin and pulse timing), backup folder, schedule and retention, and scanner timing. |
| F14 | Receipts | Receipts print on 80 mm paper first and 58 mm where practical, in the store's receipt language (English or Arabic, independent of the UI language; U1), when the receipt printer is enabled (U10). With the printer disabled the POS works normally and nothing prints. A print failure never affects the sale. Reprints need `sales.receipt.reprint`, are marked "REPRINT", and are audited. |
| F15 | Backup/Restore | Manual backup, scheduled backup, retention, validation, and restore. All of it uses `pg_dump`/`pg_restore`. See `BACKUP-RESTORE.md`. |
| F16 | Licensing | An offline yearly signed license with device binding and clock-rollback protection. The license moves through the modes Full, Warning, Grace, and Restricted; a missing, malformed, or wrong-device license is Invalid, which uses the Restricted allow-list (D7). There is a separate owner-only `YourPOS.LicenseManager` tool. See `LICENSING.md`. |
| F17 | Installer | Installs prerequisites and local PostgreSQL, creates the DB roles (`yourpos_owner`, `yourpos_app`, `yourpos_backup`) and the database, applies migrations, pre-creates license/state files, and registers the scheduled backup task. See `DEPLOYMENT.md`. |
| F18 | Languages | English (LTR) and Arabic (RTL) ship in V1 (U1). Every UI string comes from localization resources; the language switches at runtime without a restart; each user has a preferred language (default: the store's default UI language) and the login screen has a language toggle. Money, quantities, barcodes and document numbers use Western digits (0–9) in both languages; dates use the Gregorian calendar. Details: §11.6. |

### 1.3 Non-functional requirements

| # | Quality | Target / rule |
|---|---|---|
| N1 | Offline | Every feature works with no network adapter. No code path makes an outbound network call. The only network traffic is to PostgreSQL on `localhost`. |
| N2 | Scan-to-line latency | Perceived time is **< 100 ms** from the scanner's Enter key to the line appearing, with totals updated. Budget: barcode lookup ≤ 20 ms p95 (single indexed query, one round trip), cart recompute ≤ 5 ms, and the render lands in the next dispatcher frame. |
| N3 | Product search | Results appear **< 200 ms** p95 with 50,000 products, with typing debounced at 150 ms. `DATABASE.md` chooses the index strategy. |
| N4 | Complete sale | **< 500 ms** p95 from pressing Pay to the committed result (a 30-line sale), not counting printing. |
| N5 | Startup | Cold start to the login screen **< 5 s** on reference hardware (4-core CPU, 8 GB RAM, SSD). The license check and DB health check run during startup behind a splash screen with a status line. |
| N6 | Reports | Any V1 report over 12 months of data (about 500 sales a day) returns **< 3 s**, and always runs off the UI thread with a busy indicator and cancellation. |
| N7 | Reliability | Every financial or stock change is atomic in one PostgreSQL transaction (§8). A crash at any point leaves no partial sale, purchase, return, or session close. |
| N8 | Integrity | Completed financial records are immutable. Corrections are made with reversing records (Return, stock adjustment, cash movement). |
| N9 | Recoverability | Backups do not affect anti-rollback license state. If the DB is unavailable, the app shows a dedicated "Database unavailable" screen with retry, not a crash. |
| N10 | Security | See `SECURITY.md`. In architecture terms: the app has no raw SQL outside Infrastructure, it enforces permissions in the pipeline, and it never logs secrets. |
| N11 | Usability | Checkout can be run entirely from the keyboard. The scanner works without focusing a field first. Focus rules and shortcuts are in `DESIGN-SYSTEM.md`. |
| N12 | Maintainability | Layer rules (§2.2) are enforced by project references and architecture tests. No handler exceeds one use case. |
| N13 | Observability | Structured local logs with correlation IDs and retention limits (§14). No telemetry. |

### 1.4 Explicitly out of scope for V1

These come from `CLAUDE.md` §41: cloud sync, remote web dashboard, mobile apps, multi-branch sync, multiple checkout terminals, e-commerce, online payments, advanced accounting, payroll, employee scheduling, loyalty, customer app, remote telemetry, online license server, and SaaS backend.

Additional V1 exclusions decided here:

- **Parked or held sales** (U4). There is exactly one active cart. It is saved only as a crash-recovery draft (§11.4); users cannot park a cart and start another.
- **Purchase orders** and draft purchases, supplier balances, supplier payments, and payables.
- **Customer credit, on-account sales, gift cards, store credit.**
- **Card-terminal integration.** Card payments are recorded manually after the external terminal approves them.
- **Multi-currency tender.** One currency per store.
- **Promotions engine** (buy-X-get-Y, time-based prices, price lists).
- **Product variants, serial or lot tracking, expiry dates, multiple stock locations.**
- **Scale integration and price-embedded barcodes.** Weighed quantities are entered by hand.
- **Returns without an original sale** (D16, confirmed by the owner, U3). A Manager-authorized no-receipt return is a possible future feature.
- **Manual unit-price override at checkout** (U8). Prices come from the catalog; the only price reductions are discounts within `DiscountPolicy`. A future override would need its own permission and audit event.
- **Cash (coin) rounding** (U5). Totals are never rounded for cash; only the `ICashRoundingPolicy` extension point exists (§4.3).
- **Voiding a completed sale.** Use a full return instead.
- **Editing or deleting expenses.** The only correction is a one-time void (D9).
- **Nested categories.**
- **Languages beyond English and Arabic**, per-language duplicate product/customer/supplier names, Eastern Arabic (Hindi) digits, and non-Gregorian calendars (U1, §11.6).

---

## 2. Solution Structure

### 2.1 Projects

```text
YourPOS.sln
src/
  YourPOS.Domain            net10.0          Entities, value objects, domain services, invariants. No I/O.
  YourPOS.Application       net10.0          Use cases (commands/queries + handlers), pipeline, ports (interfaces), DTOs.
  YourPOS.Infrastructure    net10.0          EF Core/Npgsql persistence, repositories, query services, pg_dump/pg_restore
                                             runner, receipt printer adapter, system clock, file config, license adapter.
  YourPOS.Licensing         net10.0          License file model, signature verification, device fingerprint,
                                             anti-rollback store (DPAPI), license evaluation. No YourPOS references.
  YourPOS.Presentation      net10.0          WPF-free UI logic: ViewModels, presentation-service contracts and
                                             implementations, ILocalizationService + LocalizationService (§11.6),
                                             LocalizedText, plural rules, money/quantity formatting and numeric input
                                             parsing, error-to-text mapping. Unit-tested on Linux (ML-1).
  YourPOS.Desktop           net10.0-windows  WPF shell, Views/XAML, resource dictionaries, WPF adapters (ResxStringTable,
                                             {loc:Tr}, LocalizationRoot, converters, error notice window, global
                                             exception handlers), scanner input, localization resources
                                             (Strings.resx = en, Strings.ar.resx), composition root.
tools/
  YourPOS.LicenseManager    net10.0-windows  Owner-only: key management, signing, customer/license records. Never shipped.
tests/
  YourPOS.Domain.Tests          Unit tests for domain rules (money, rounding, pricing, stock, returns, cash).
  YourPOS.Application.Tests     Handler + pipeline tests with in-memory fakes of ports; architecture tests.
  YourPOS.Infrastructure.Tests  Adapter tests that need no database (config, redaction, receipt rendering, licensing adapter).
  YourPOS.Presentation.Tests    ViewModel, localization (service, templates, plurals, pseudo-locales), formatting/parsing
                                and error-text tests; net10.0, so they run on Linux.
  YourPOS.IntegrationTests      PostgreSQL (Testcontainers) tests: mappings, migrations, transactions, concurrency.
```

The licensing library has its own tests (signature verification, clock-rollback logic, the no-signing-code architecture test). They live in `tests/YourPOS.Licensing.Tests`. This is the only test project added beyond `CLAUDE.md` §5 (agreed, D4). It is justified because Licensing has no project that would otherwise host its unit tests.

### 2.2 Dependency rules

```text
            YourPOS.Desktop  (views + composition root)
             │      │          │
             │      ▼          │
             │  YourPOS.Presentation (ViewModels, WPF-free)
             │      │          │
             ▼      ▼          ▼
   YourPOS.Application ◄──── YourPOS.Infrastructure ───► YourPOS.Licensing
             │                      │                         ▲
             ▼                      ▼                         │
        YourPOS.Domain ◄────────────┘            YourPOS.LicenseManager
```

| Project | May reference | Must NOT reference |
|---|---|---|
| Domain | BCL only | Everything else (no EF, Npgsql, WPF, Windows APIs, printing, Licensing, Microsoft.Extensions.*) |
| Application | Domain, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | Infrastructure, Licensing, EF Core, Npgsql, WPF |
| Infrastructure | Application, Domain, Licensing, EF Core, Npgsql, Serilog | Desktop, Presentation |
| Presentation | Application (+ Domain transitively), `CommunityToolkit.Mvvm`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | Infrastructure, Licensing, Desktop, EF Core, Npgsql, Serilog, WPF assemblies (`PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`), `System.Windows`/`MessageBox` usage |
| Licensing | BCL, `System.Security.Cryptography.ProtectedData`, `BouncyCastle.Cryptography` (verify only) | Every other YourPOS project (Domain, Application, Infrastructure, Desktop) — D4 |
| Desktop | Application, Presentation, Infrastructure (**only** in `App.xaml.cs` / `CompositionRoot` for DI registration), CommunityToolkit.Mvvm | Licensing, Domain behavior, EF Core types, `DbContext` |
| LicenseManager | Licensing | Every other YourPOS project |

Presentation is Desktop minus WPF (Retail Core ML-1): everything a screen needs that can run without WPF lives there so it is unit-tested on Linux; Desktop keeps only what needs WPF types (views, templates, markup extensions, converters, windows) plus the composition root. Presentation follows the Desktop async rule (no `ConfigureAwait(false)`; CA2007 stays off for it in `.editorconfig`), because ViewModel continuations must return to the UI thread.

Desktop and Presentation may use Domain value types that are exposed through Application DTOs, such as `Money` for display formatting. It never calls domain behavior directly. All behavior goes through the dispatcher.

**Licensing placement:**

- **Licensing references nothing in YourPOS.** This lets `YourPOS.LicenseManager` reuse the license file model and verification without pulling in business code. The private-key signing code lives **only** in LicenseManager, never in `YourPOS.Licensing`, so the shipped assembly can verify but not sign.
- **Application defines `ILicenseState`**, a narrow port with the current mode, expiry date, and restricted flag. Its implementation, `LicenseStateAdapter`, lives in **Infrastructure**, which references Licensing. The adapter also copies display metadata into the `LicenseInformation` table. That table is never used for decisions.
- **Domain does not reference Licensing.** Licensing decides *whether the business may operate right now*. It does not decide *what a valid sale is*. Putting it in Domain would couple business invariants to a Windows/DPAPI runtime policy and break `CLAUDE.md` §5. The gate lives in one place: the Application pipeline (§9).
- **Desktop does not reference Licensing.** License screens use `InstallInitialLicenseCommand`, `InstallLicenseCommand`, `GetLicenseStatusQuery`, `GetDeviceRequestCodeQuery` and the clock-reset use cases like any other feature (§3.12).

**Windows-only code in net10.0 projects.** DPAPI (Licensing, credential storage) and the Windows spooler (receipt printer) are Windows-only. They stay in net10.0 projects so the rest of those assemblies build and test on Linux. These classes are marked `[SupportedOSPlatform("windows")]`, the CA1416 analyzer is set to error, and each one sits behind an interface. Linux tests use fakes.

### 2.3 Architecture tests

`YourPOS.Application.Tests/Architecture` checks these rules with reflection over referenced assemblies:

- Domain references only BCL assemblies.
- Application does not reference EF Core, Npgsql, Infrastructure, or Licensing.
- Every `ICommand<>`/`IQuery<>` type has exactly one handler and exactly one authorization declaration (§9.2).
- **Every command is classified** in `RestrictedModePolicy` as `AllowedInRestricted` or `BlockedInRestricted`, and the classification set equals the command list in `LICENSING.md` §6.2 (no command missing, no stale name).
- `[SystemOperation]` appears only on commands that also carry `[RequiresPermission]`, and `[CommitsOnFailure]` only on `LoginCommand`, `ChangeOwnPasswordCommand` (Phase 4: a wrong current password is counted), `UnlockSessionCommand`, `RequestOverrideCommand` and `RecoverOwnerPasswordCommand` (§9.2).
- Every command handler that changes financial or stock data is registered as transactional.

- **Presentation** (`AssemblyDependencyTests`, `ProjectFileTests`, `PresentationSourceTests`): project references only Application; packages only CommunityToolkit.Mvvm and the DI/Logging abstractions; net10.0 without `UseWPF`; the compiled assembly references none of Infrastructure, Licensing, Desktop (`YourPOS`), EF Core, Npgsql, Serilog, `PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`; sources contain no `System.Windows`, `MessageBox`, `YourPOS.Infrastructure` or `DbContext`. Infrastructure must not reference Presentation. Desktop's project references are exactly Application, Presentation and Infrastructure.

Desktop rules (no `DbContext`, no business logic in code-behind) are checked in code review. A build-time check also fails if Desktop source files reference `Microsoft.EntityFrameworkCore`. The localization gates (no literal user-facing text in XAML, en/ar resource-key parity, every error code and enum value has a resource key) are tests too (§11.6).

---

## 3. Bounded Modules

Module names and entities are fixed by the Phase 0 baseline. Within each layer, each module is a folder and namespace (for example `YourPOS.Domain.Sales` and `YourPOS.Application.Sales`), not a separate assembly. Cross-module rules:

- A module references another module's aggregates **by ID only**. Example: `SaleItem.ProductId` is an ID, not a `Product` navigation that drives behavior.
- Cross-aggregate changes happen in the **Application handler** inside one transaction, never inside an entity.
- Read-side queries may join across modules freely. They are read-only projections.

| Module | Aggregate roots (children) | Notes |
|---|---|---|
| Catalog | `Product` (`Barcode`), `Category` | |
| Inventory | `InventoryItem`; `StockMovement` (append-only record) | |
| Partners | `Customer`, `Supplier` | |
| Sales | `Sale` (`SaleItem`, `Payment`) | The checkout draft (U4) is an Application record behind `ICheckoutDraftStore`, not an aggregate |
| Purchasing | `Purchase` (`PurchaseItem`) | |
| Returns | `Return` (`ReturnItem`) | |
| Expenses | `Expense`, `ExpenseCategory` | |
| Identity | `User`, `Role` (permission set); `Permission` (seeded reference data) | |
| Cash | `CashSession`; `CashMovement` (append-only record) | Opening the drawer (U5/U10/U11) is an optional device action behind `ICashDrawer`, not an entity |
| Audit | `AuditLog` (append-only record) | |
| Settings | `ApplicationSetting` | Typed access through `IStoreSettings` |
| Licensing | `LicenseInformation` (display copy only) | Authoritative state is outside the DB |
| Backup | none | Operations only; history through `AuditLog` |
| Reporting | none (Application read side only) | Queries across modules; not a domain module |

### 3.1 Catalog

**Aggregates.** `Product` is the root and owns its `Barcode` children. `Category` is its own root.

**Invariants**
- `Sku` is optional. When present it is normalized (§4.2) and unique among all products, active or not (enforced by the DB, case-insensitive).
- `BarcodeValue` is unique store-wide. The DB enforces this. The domain checks for duplicates within the product, and the handler checks the rest before insert so it can return a clean error.
- `SalePrice ≥ 0` and `AverageCost ≥ 0`. Both are `Money` (`AverageCost` at 4 decimal places, §3.5).
- `AverageCost` is **system-maintained** (U7): it changes only through stock postings (`INITIAL_STOCK`, `PURCHASE`, restocked `RETURN`; §3.5) and through the audited Owner-only `CorrectAverageCostCommand` (U14, §3.2). No other command sets it; the product form shows it read-only. A new product starts at 0 until its first costed posting.
- `Name` is one user-entered string in any script (U1). Setting it also sets `SearchName = SearchTextNormalizer.Normalize(name)` (Domain, pure; Arabic and case normalization, `DATABASE.md` §3.1). The same applies to `Customer` and `Supplier` names.
- `TaxRate` is a `Percentage` in [0, 100].
- `MinimumStock` (column `min_stock`, D11) is either null (meaning "use the store default") or a `Quantity` ≥ 0.
- The domain never deletes a product. `Deactivate()` blocks new sales and purchases of it. History stays.
- A product must reference an active category when it is created or its category is changed.

**Commands:** `CreateProductCommand`, `UpdateProductCommand` (never changes cost; see `CorrectAverageCostCommand`, §3.2), `ChangeProductPriceCommand` (audited as *Product price changed*), `SetProductActiveCommand`, `AddBarcodeCommand`, `RemoveBarcodeCommand`, `CreateCategoryCommand`, `UpdateCategoryCommand`, `SetCategoryActiveCommand`.
**Queries:** `FindProductByBarcodeQuery` (the hot path), `SearchProductsQuery` (the term is normalized with the same `SearchTextNormalizer` and matched against `search_name`, so `أحمد`, `احمد` and `إحمد` find each other), `GetProductDetailsQuery`, `ListCategoriesQuery`.
**Domain services:** none. The rules fit inside the aggregates.

`CreateProductCommand` also creates the product's `InventoryItem` with quantity 0 in the same transaction. Opening stock is recorded afterwards with `AdjustStockCommand` using type `INITIAL_STOCK` **and a unit cost** (U7), so all stock and all cost enter through a movement.

### 3.2 Inventory

**Aggregates.** `InventoryItem` is a root with a 1:1 link to `Product`, keyed by `ProductId`. It is separate from `Product` so that stock updates and catalog edits never conflict on concurrency tokens. `StockMovement` is an append-only record, created only through `InventoryItem`.

**Invariants**
- `QuantityOnHand` changes **only** through `InventoryItem.Apply(StockMovementType, Quantity signedQty, Money unitCost, reference, userId, allowNegativeSale, now)` (plus the audited cache rebuild below). `unitCost` is the movement's cost basis (U7, below) and is stored on the movement. That method computes the new balance, enforces the negative-stock rule (D3; the setting is passed in as `allowNegativeSale`, so Domain never reads settings), sets `QuantityAfter`, and returns `Result<StockMovement>`, which the handler adds to the repository.
- **Update mechanism (R3):** the handler first loads the affected `InventoryItem` rows with `SELECT … FOR UPDATE` ordered by `product_id` (D2 step 3) and tracks them in EF. `Apply` mutates the tracked item, and EF persists the item update and the new movement in the command's single `SaveChanges`. There is no raw `UPDATE … RETURNING` and no separate ledger service. `xmin` stays mapped on `InventoryItem`; it is harmless under the row lock.
- The sign follows the type: `PURCHASE`, `RETURN`, and `INITIAL_STOCK` must be positive. `SALE` and `DAMAGE` must be negative. `ADJUSTMENT` can be either sign but not zero.
- `INITIAL_STOCK` is allowed only while the item has no movements.
- **Negative stock (D3):** the setting `inventory.allow_negative_stock` (default `true`) governs `SALE` movements only. When true, a `SALE` may take `QuantityOnHand` below zero with a visible warning at checkout, because the checkout must never be blocked by a counting error; when false, such a sale is rejected. A stock-reducing `ADJUSTMENT` or `DAMAGE` may **never** produce a negative balance; a positive `ADJUSTMENT` that moves a negative balance toward zero is allowed (Phase 2 ruling, DATABASE.md §7.3). There is no DB CHECK on `quantity_on_hand ≥ 0`. Negative balances head the low-stock report.
- Each movement records the resulting balance (`QuantityAfter`), its cost basis (`UnitCost`), and its source document (type and ID of the Sale, Purchase, or Return, or null for manual adjustments). The exact columns are in `DATABASE.md`.
- **Moving weighted-average cost (U7, ADR-011).** `Product.AverageCost` is recomputed by the pure Domain service `WeightedAverageCostPolicy` for every **positive costed** posting, using the balance read from the row-locked `InventoryItem` **before** `Apply`:
  - `onHandBefore ≤ 0` → `newAvg = unitCost` (a negative or empty stock level resets the average to the incoming cost);
  - otherwise `newAvg = (onHandBefore × avg + qty × unitCost) / (onHandBefore + qty)`;
  - rounded to 4 decimal places with `MidpointRounding.AwayFromZero`. Several lines for the same product in one command are folded in sequentially, in line order.

  | Movement | Cost basis stored on the movement | Effect on the average |
  |---|---|---|
  | `PURCHASE` | the line's unit cost | folded in |
  | `RETURN` (restocked) | the **original** `SaleItem.UnitCost` | folded in |
  | `INITIAL_STOCK` | unit cost entered by the user (required) | folded in (stock is 0, so `newAvg = unitCost`) |
  | `ADJUSTMENT` positive | current average | unchanged (folding in at the current average is a no-op) |
  | `ADJUSTMENT` negative, `DAMAGE`, `SALE` | current average | unchanged |

  A sale into negative stock does not change the average; the next positive costed posting resets it by the first rule. The handler calls `product.FoldIntoAverageCost(onHandBefore, qty, unitCost)`, which returns the old and new values; every actual change is audited as `product.cost_changed` (`{productId, oldCost, newCost, source, sourceId}`, one event per product per command). Because each costed posting holds the product's `inventory_items` row lock (D2 step 3) and loads the `Product` **after** taking it, average updates for one product are serialized and never read a stale average.

**Commands:** `AdjustStockCommand` (types `ADJUSTMENT`, `DAMAGE`, `INITIAL_STOCK`; reason required; unit cost required for `INITIAL_STOCK`; `inventory.adjust`), `RebuildInventoryCacheCommand` (`inventory.reconcile`, Owner only; sets `QuantityOnHand := Σ quantity_change` for the selected products under the D2 row lock via `InventoryItem.RebuildCache(ledgerSum, now)`, writes no movement and leaves the average cost unchanged, audited as `inventory.cache_rebuilt` with old/new values; `DATABASE.md` §7.4). Physical count differences found afterwards are corrected with `AdjustStockCommand`. `CorrectAverageCostCommand { ProductId, NewAverageCost, Reason }` (U14; permission `inventory.cost.correct`, Owner only, not override-eligible, step-up re-authentication; Blocked in Restricted/Invalid): `Reason` required (3–200 characters), `NewAverageCost ≥ 0`, rounded to 4 dp away from zero. In one transaction it locks the product's `inventory_items` row `FOR UPDATE`, loads the `Product` (`xmin`), calls `product.CorrectAverageCost(newCost)` and writes the audit row **`product.cost_corrected`** `{productId, oldAverageCost, newAverageCost, quantityOnHand, reason}`. It writes **no** stock movement and never changes `sale_items.unit_cost`, `stock_movements.unit_cost` or any completed document: historical sale-line cost and profit stay as recorded; only future postings and sales use the new value (ADR-011). UI: an Owner-only "Correct average cost" action on the product detail (Phase 5).
**Queries:** `GetStockLevelsQuery`, `GetStockMovementsQuery`, `GetLowStockQuery`.
**Domain services:** `WeightedAverageCostPolicy` (above). Sales, purchases, and returns call `InventoryItem.Apply` from their handlers.

**Shared posting path (Phase 5).** Every stock posting goes through the Application service `IStockPostingService` (`Application/Inventory/StockPosting.cs`) so that no phase re-implements the sequence: `LockAsync(productIds)` takes D2 step 3 (`inventory_items` `FOR UPDATE`, ascending `product_id`) and only then loads the products; the returned `StockPostingSession.Post(line, userId, allowNegativeSale, now)` checks whole quantities for `EACH` products, calls `InventoryItem.Apply` with the cost basis of the table above (the given unit cost for `PURCHASE`/`RETURN`/`INITIAL_STOCK`, which are folded with `Product.FoldIntoAverageCost` using the balance before the movement; the current average for `SALE`/`ADJUSTMENT`/`DAMAGE`, which must pass no unit cost) and stages the ledger row; `StageCostChangeAudits(source, sourceId)` writes one `product.cost_changed` per product whose average actually changed (first old → last new). A handler that allocates a document number does so after `LockAsync` and before posting (counter last, U2). Phase 6 (`ReceivePurchaseCommand`), Phase 7 (`CompleteSaleCommand`, whose `SaleItem.UnitCost` snapshot is the session product's `AverageCost`) and Phase 10 (`ProcessReturnCommand`) use this service.

**Manual stock changes (Phase 5).** `AdjustStockCommand { ProductId, Kind, Quantity, UnitCost?, Reason? }` with `Kind` ∈ `InitialStock` (`INITIAL_STOCK`, unit cost required, only while the product has no movements), `Increase` / `Decrease` (`ADJUSTMENT` ±), `Damage` (`DAMAGE` −) and `CountedQuantity` (`ADJUSTMENT` of counted − on hand under the row lock; a zero difference posts nothing). `Quantity` is a non-negative magnitude; the reason is required except for initial stock; a unit cost is accepted only for initial stock. Audit `stock.adjusted` (+ `product.cost_changed`, source `initial_stock`).

### 3.3 Partners

**Aggregates.** `Customer` and `Supplier`, each a root.
**Invariants:** a name is required. Phone and email are optional, and the format is validated when present. Suppliers can be deactivated, and inactive suppliers cannot receive new purchases. Customers are never deleted once they are referenced by a sale.
**Commands:** `CreateCustomerCommand`, `UpdateCustomerCommand`, `CreateSupplierCommand`, `UpdateSupplierCommand`, `SetSupplierActiveCommand`.
**Queries:** `SearchCustomersQuery`, `GetCustomerHistoryQuery`, `SearchSuppliersQuery`.

### 3.4 Sales

**Aggregates.** `Sale` is the root and owns `SaleItem` and `Payment`.

**Invariants**
- A sale is created **only** in its completed form, through `Sale.Complete(...)`. The cart is an Application object (§11.4). Its crash-recovery **draft** (U4) is a persisted snapshot of the cart, not a `Sale`: it has no number and no stock, cash or financial effect.
- A sale has at least one line, and each line has `Quantity > 0`.
- A `SaleItem` **snapshots** product name, unit price, unit cost (the product's moving weighted-average cost at the moment of sale, U7), tax rate, and discount amounts at the moment of sale. Reports and returns never read current catalog values for historical sales.
- Line discount ≤ line gross amount. Sale-level discount ≤ subtotal after line discounts.
- The sale-level discount is **allocated to lines** in proportion to each line's net amount, using a largest-remainder rounding in minor units. The sum of the allocations equals the sale discount exactly. This gives every line a final net amount, which makes per-line tax and return refunds exact.
- Totals are computed by `SalePricingPolicy` (below). The persisted totals equal the sum of line values exactly.
- Payments: at least one (a zero-total sale has none). Methods are `Cash` and `Card`. The sum of applied `Payment.Amount` equals the total exactly. `Payment.Tendered ≥ Amount` is allowed only for `Cash`, and change equals `Tendered − Amount`. There is at most one `Cash` payment per sale. `Card` may carry an optional terminal reference (never a card number).
- `Sale.Number` is allocated from the gapless document counter inside the completing transaction (U2, §8.1). An unfinished or cleared cart never receives a number.
- Once completed, a `Sale` is immutable (no setters, no update commands). Corrections go through a return/refund, which is audited (U8).
- A sale references the open `CashSession`, the cashier `UserId`, and optionally a `CustomerId`.

**Domain services**
- `SalePricingPolicy`: a pure function from lines, discounts, and `TaxSettings` to line and document totals. It handles both tax modes (`PriceIncludesTax` and `PriceExcludesTax`) and the `Disabled` mode, and it applies the rounding rules in §4.3. The cart (for display) and the `CompleteSale` handler (as the authority) both use it, so the numbers always match.
- `DiscountPolicy` checks a requested discount against the user's capabilities. `sales.discount.apply` allows discounts up to the configured `CashierDiscountLimitPercent`. `sales.discount.override` removes the limit. The handler passes these capabilities in as a value, so Domain never sees the permission system.

**Commands:**
- `CompleteSaleCommand` (`sales.create`; also deletes the checkout draft in the same transaction, §8.1).
- `PrintReceiptCommand` (the first print after commit, and **Retry print** after a failure; prints only, it never opens the drawer; returns `Hardware.PrinterDisabled` without side effects when the printer is disabled, §15), `ReprintReceiptCommand`.
- `TriggerCashDrawerCommand(documentRef)` (`[RequiresAuthenticatedUser]`; the automatic drawer open after a committed sale with a Cash payment or a Cash refund, sent by the Desktop `PostCommitHardwareCoordinator` only when the drawer is Enabled; checks that the document exists, involves till cash, belongs to the current open session and has not already triggered the drawer in this process; no audit row, the sale/return is the record; returns `Hardware.CashDrawerDisabled` when the drawer is disabled; U10, §15).
- `SaveCheckoutDraftCommand` (`[RequiresPermission("sales.create")]`; upserts the single draft row after cart changes, debounced; not audited; rejects a save over another user's draft, U13; §11.4).
- `ClearCartCommand` (`[RequiresAuthenticatedUser]`; the current user's own "Cancel sale", F9): on a **non-empty** cart it deletes the draft and writes `cart.cancelled` `{cartId, itemCount (lines), quantityTotal, approxTotal, currency, reasonCode?}` in the same transaction (U12; actor = the cashier, timestamp = `IClock`; `approxTotal` is the displayed cart total, not re-priced). Clearing an empty cart is a no-op with no audit row. Whether a reason is collected is a Phase 7 UX decision. Removing a single line stays unpermissioned and unaudited (D17/U8).
- `VoidCartCommand` (`[RequiresAuthenticatedUser]`; **only the caller's own cart**: logout, switch user, or the caller's own draft from a closed shift; deletes the draft and writes `cart.voided` with the U12 metadata fields, `SECURITY.md` §6.3–6.4).
- `VoidCheckoutDraftCommand` (`[RequiresPermission("sales.draft.void")]`, Owner, Manager; Cashier only through the manager-override dialog, which records the Manager as approver; voids **another user's** draft, U13; deletes it and writes `cart.voided` `{draftOwnerId, approverId?, …U12 fields}`; Allowed in Restricted/Invalid, financially neutral).

**Queries:** `GetSaleQuery`, `SearchSalesQuery`, `FindSaleByNumberQuery`, `GetReceiptQuery`, `GetCheckoutDraftQuery` (`sales.create`; §11.4).

### 3.5 Purchasing

**Aggregates.** `Purchase` is the root and owns `PurchaseItem`.
**Invariants:** the supplier is active. There is at least one line, each with `Quantity > 0` and `UnitCost ≥ 0`. When a supplier invoice reference is given, it is unique per supplier. The purchase is immutable once received.
**Commands:** `ReceivePurchaseCommand`.
**Queries:** `GetPurchaseQuery`, `SearchPurchasesQuery`.
**Cost rule (U7):** each received line is folded into `Product.AverageCost` with the moving weighted-average formula of §3.2, under the product's inventory row lock; several lines for the same product are applied sequentially in line order. Each actual change is audited as `product.cost_changed` (`{productId, oldCost, newCost, source: "purchase", sourceId: purchaseId}`, one event per product, `DATABASE.md` §7.5) in the same transaction. See ADR-011. `Purchase.Number` comes from the gapless counter (U2, §8.2).

### 3.6 Returns

**Aggregates.** `Return` is the root and owns `ReturnItem`.

**Invariants**
- The return references exactly one original `Sale`, and each `ReturnItem` references one `SaleItem` of that sale.
- For each `SaleItem`, the total returned quantity across all returns is ≤ the quantity sold.
- Each line's refund is `(SaleItem final net amount incl. tax ÷ sold qty) × returned qty`, rounded to minor units. When a line is returned in full across several returns, the **last** return of that line gets the remainder, so the refunds add up exactly to the amount paid.
- A reason is required. `Restock` is set per item. `true` creates a `RETURN` movement whose cost basis is the **original** `SaleItem.UnitCost`, folded into the average cost (U7, §3.2). `false` creates no stock movement, because the goods never go back into sellable stock. The return record still documents them.
- The return gets its own number from the gapless `RETURN` counter (U2) and links to the original sale; the original sale is never changed.
- Every return requires an open `CashSession` and references it (same rule as sales). The refund method is `Cash` (reduces expected cash through the return's `RefundTotal`; **no** `CashMovement` is written, D1) or `Card` (no drawer effect).

**Domain service:** `ReturnPolicy` checks returnable quantities and computes refunds from the original sale and its previous returns.
**Commands:** `ProcessReturnCommand`, `PrintReturnReceiptCommand`.
**Queries:** `GetReturnableItemsQuery` (by sale number), `GetReturnQuery`, `SearchReturnsQuery`.

### 3.7 Expenses

**Aggregates.** `Expense` and `ExpenseCategory`, each a root.
**Invariants:** `Amount > 0`. The category is active. `PaymentSource ∈ {CashDrawer, Other}`. `CashDrawer` requires an open `CashSession`, and the handler records a `CashMovement` of type `ExpensePayout` in the same transaction. Expenses are immutable once created, except for a one-time void (D9): `Expense.Void(reason, user, now)` fails if already voided; voiding a drawer-paid expense requires an open session and records an `ExpenseVoid` movement (a reversal that adds the amount back to expected cash) in the same transaction.
**Commands:** `CreateExpenseCommand` (`expenses.create`), `VoidExpenseCommand` (`expenses.void`), `CreateExpenseCategoryCommand`, `UpdateExpenseCategoryCommand`, `SetExpenseCategoryActiveCommand` (`expenses.categories.manage`).
**Queries:** `SearchExpensesQuery`, `ListExpenseCategoriesQuery`.

### 3.8 Identity

**Aggregates.** `User` is a root that holds a `RoleId`, a password hash, and an active flag. `Role` is a root that holds a set of `Permission` codes. `Permission` is seeded reference data (the baseline codes). No command creates or deletes permissions.

**Invariants:** usernames are unique (case-insensitive). At least one active user must hold the Owner role, and the last active Owner can never be disabled or demoted. The Owner role always has every permission and cannot be edited. Password rules and hashing are in `SECURITY.md`.

**Commands:** `CreateInitialOwnerCommand` (allowed only when the user table is empty), `LoginCommand`, `LogoutCommand`, `LockSessionCommand`, `UnlockSessionCommand` (same user re-enters their password, `SECURITY.md` §6.2), `ChangeOwnPasswordCommand`, `RecoverOwnerPasswordCommand` (recovery code), `RegenerateRecoveryCodeCommand`, `RequestOverrideCommand` (`SECURITY.md` §6.5), `ChangeOwnLanguageCommand` (`[RequiresAuthenticatedUser]`; stores the current user's `PreferredLanguage`, §11.6), `CreateUserCommand`, `UpdateUserCommand` (includes the user's preferred language), `ResetUserPasswordCommand`, `UnlockUserCommand`, `DisableUserCommand`, `EnableUserCommand`, `UpdateRolePermissionsCommand`. (`DisableUserCommand` and `EnableUserCommand` are separate because Restricted mode allows disabling but blocks enabling, D6.)
**Queries:** `ListUsersQuery`, `GetUserQuery`, `ListRolesQuery` (`users.manage`), `GetCurrentSessionQuery` (authenticated, admitted while locked), `GetSignInContextQuery` (anonymous, pre-login: setup required?, store default language, store name). Read side over `IIdentityQueries` (no hashes).
**Ports (Phase 4):** `IUserRepository`, `IRoleRepository`, `IOwnerRecoveryStore`, `IFirstRunSetupLock` (setup advisory lock, shared with `InstallInitialLicenseCommand`), `IBusinessSettingsStore` (narrow read of `store`/`security`, first-run write; generalized in Phase 16), `IPasswordHasher` (async; PBKDF2), `IIdentityQueries`. Session-mutating handlers (login, logout, lock, unlock, own password/language, override, recovery) are not `[Transactional]`: they save once (atomic) and only then change the in-memory session or grant store.
**Service:** `IPasswordHasher` is a port defined in Application. Its algorithm is set in `SECURITY.md`.

### 3.9 Cash

**Aggregates.** `CashSession` is the root. `CashMovement` is an append-only record created only through `CashSession.Record(...)`.

**Invariants**
- At most **one** session is `Open` at a time. The domain rule and a DB partial unique index both enforce this.
- The session covers the drawer, not a person: any authorized user can sell into the open session. `OpenedBy` and `ClosedBy` are recorded.
- **Cash ledger (D1).** `Payment` rows (sales) and `Return` refund totals are the source of truth for cash taken and refunded at the till. `CashMovement` records **only** non-sale drawer effects: `CashIn` (+), `CashOut` (−), `ExpensePayout` (−), `ExpenseVoid` (+, reversal of a drawer-paid expense). Sales and returns do **not** create cash movements, so nothing is double-counted.
- Expected cash = `OpeningFloat` + cash payments (net of change) − cash refunds + `CashIn` − `CashOut` − `ExpensePayout` + `ExpenseVoid`, all for this session (`DATABASE.md` §8).
- `Close(counted, user, now)` stores `ExpectedAmount`, `CountedAmount`, `Difference = Counted − Expected`, `ClosedAt`, and `ClosedBy`, then sets the status to `Closed`. After that, `Record` and `Close` throw. Nothing edits a closed session.
- The session row holds no running total. Expected cash is always computed from payments, returns and movements, then stored once as a snapshot at close.

**Commands:** `OpenCashSessionCommand`, `RecordCashMovementCommand` (`CashIn`/`CashOut` with a reason; `ExpensePayout`/`ExpenseVoid` are written only by the Expenses handlers), `CloseCashSessionCommand`, `OpenDrawerCommand { ReasonCode, Note? }` (U5/U11: manual "No sale" drawer opening, F11; `cash.drawer.open`, Owner, Manager, Cashier via manager override; `ReasonCode` ∈ `GIVE_CHANGE`, `CASH_CHECK`, `CORRECTION`, `OTHER`; `Note` optional 0–200 characters, **required (3–200) when `OTHER`**; `HARDWARE_TEST` is system-only and never accepted here; available only when the drawer is Enabled, otherwise `Hardware.CashDrawerDisabled`; Allowed in Restricted only while the drawer is Enabled; moves no money and writes only the `cash_drawer.opened` audit row `{reasonCode, note?, sessionId?, outcome, approverId?}`, §15).
**Queries:** `GetCurrentCashSessionQuery`, `GetCashSessionSummaryQuery`, `ListCashSessionsQuery`.

### 3.10 Audit

`AuditLog` is append-only. Fields: event type, UTC timestamp, user ID (null for pre-login events such as a failed login), entity type, entity ID, and a JSON metadata object. Handlers write it through the `IAuditTrail` port (§9.3). Event types follow one convention, `<entity>.<past_tense_action>`: a singular lower-snake entity prefix, one dot, a lower-snake past-tense action (e.g. `sale.completed`, `sale.receipt_reprinted`, `user.login_failed`, `user.locked_out`); the canonical list is `SECURITY.md` §13.1 plus the business events, and `DATABASE.md` §3.10 enforces the shape with a CHECK; events and metadata are stored **language-neutral** (codes and values, never display text) and the audit viewer renders them in the viewer's language (§11.6); the table also records outcome, approver and session id (`DATABASE.md` §3.10, `SECURITY.md` §13). Metadata never contains secrets (`SECURITY.md`).
**Query:** `SearchAuditLogQuery`.

### 3.11 Settings

`ApplicationSetting` stores key/value rows with a typed value (JSON) and an `xmin` concurrency token. Application reads it only through typed accessors: `IStoreSettings` returns `StoreProfile` (including the store's default UI language, U1), `CurrencySettings`, `TaxSettings`, `ReceiptSettings` (including the receipt language), and `InventoryDefaults`. Values are cached in memory per process and invalidated when a settings command commits. This is safe because only one process writes (see §15).
**Commands:** `UpdateStoreProfileCommand`, `UpdateCurrencySettingsCommand`, `UpdateTaxSettingsCommand`, `UpdateReceiptSettingsCommand`, `UpdateInventoryDefaultsCommand`, `UpdateSecuritySettingsCommand` (all `settings.manage`, Owner, step-up), `UpdateMachineSettingsCommand` (writes the machine config file, §12; `settings.device.manage`, Owner/Manager, D12; rejects a cash drawer enabled `ThroughReceiptPrinter` while the printer is disabled with `Hardware.DrawerRequiresPrinter`, U10), and the Settings → Hardware diagnostics `TestPrintCommand` and `TestCashDrawerCommand` (`settings.device.manage`; each available only while its device is Enabled; Allowed in Restricted/Invalid; Test drawer is audited `cash_drawer.opened` with reason code `HARDWARE_TEST`, Test print is not audited; §15).
**Query:** `GetSettingsQuery`.

**Currency rule (D16):** currency settings can change only while no transactions exist (sale, purchase, return, or expense; `DATABASE.md` §11). After that, changing minor units would make historical rounding ambiguous.

### 3.12 Licensing, Backup, Reporting (boundary only)

- Licensing: `InstallInitialLicenseCommand` (`[AllowAnonymous]`; first-run only, R11), `InstallLicenseCommand` (`license.manage` + step-up), `GetLicenseStatusQuery`, `GetDeviceRequestCodeQuery`, `RequestClockResetCommand` (`license.manage`; generates and stores the reset nonce, audited, R10), `ApplyClockResetTokenCommand`, `ConfirmSystemDateCommand`. Semantics are in `LICENSING.md` §10.1.
- Backup: `CreateBackupCommand` (`backup.create`, `[SystemOperation]`, §9.2), `RestoreBackupCommand` (hands off to the elevated maintenance mode, §16), `ValidateBackupCommand` (`backup.create`; basic validation in-process, test restore via the elevated `verify-backup` verb), `DiscardPreviousDatabaseCommand` (`backup.restore`, step-up; hands off to the elevated `drop-previous-db` verb to drop `yourpos_prev_<ts>` early, `BACKUP-RESTORE.md` §6 step 10), `ListBackupsQuery`. Semantics are in `BACKUP-RESTORE.md`.
- Reporting: one query per report in F11, for example `GetSalesByDayQuery` and `GetGrossProfitEstimateQuery`, plus `GetDashboardSummaryQuery` and `ExportReportCommand` (CSV, `data.export`).
- Diagnostics: `RunIntegrityCheckCommand` (`reports.view`; runs the read-only deep checks of `DATABASE.md` §7.4/§14 and writes only the `database.integrity_checked` audit row).

The complete list of commands in this section is the list that `LICENSING.md` §6.2 classifies; the two must stay identical (architecture test, §2.3).

---

## 4. Domain Model Details

### 4.1 Entity conventions

- Every aggregate root and entity has `Guid Id`, generated in the application as UUIDv7 (`Guid.CreateVersion7()`) when the object is constructed. Identity never depends on the database.
- Entities have private setters and use constructor or factory creation that enforces invariants. EF Core maps through private fields or constructors. Domain has **no** EF attributes; all mapping is Fluent API in Infrastructure.
- Children (`SaleItem`, `Payment`, `Barcode`, `PurchaseItem`, `ReturnItem`) are reachable only through their root and are persisted with it.
- `StockMovement`, `CashMovement`, and `AuditLog` are **append-only records**, not children in a loaded collection. They are created through their owning root's method (`InventoryItem.Apply`, `CashSession.Record`) or through the audit port. Their own repositories only add. This avoids loading thousands of movements to add one.
- Document numbers (`Sale.Number`, `Purchase.Number`, `Return.Number`) are `long` values assigned by the handler from `IDocumentNumberAllocator` inside the business transaction. The allocator increments a row-locked counter in `document_counters` (U2, `DATABASE.md` §6), so a rolled-back transaction returns its number and numbering is **gapless and never reused**; the only legitimate gaps are ranges retired by a restore of an older backup, or by the Owner-assisted disaster numbering recovery after total machine loss, which are recorded and never reissued (U2-R, P2-1, `DATABASE.md` §6, `BACKUP-RESTORE.md` §6a). They are shown as `S-000123`, `P-000045`, and `R-000007` by `DocumentNumber`, always with Western digits (§11.6).
- Domain methods take time as a `DateTimeOffset now` argument. Domain never reads a clock.

### 4.2 Value objects

| Value object | Representation | Rules |
|---|---|---|
| `Money` | `decimal Amount` | No currency field (one currency per store; the currency lives in `CurrencySettings`). Arithmetic is exact. Rounding is explicit only, through `Round(CurrencySettings)`. Never float or double. |
| `Quantity` | `decimal` | At most 3 decimal places. Line quantities must be > 0. Movement quantities are signed. |
| `Percentage` | `decimal` | Between 0 and 100 inclusive, at most 4 decimal places (matches `numeric(7,4)`; Phase 2). |
| `Sku` | `string` | Trimmed, uppercased, 1–64 characters, `[A-Z0-9-_.]`. |
| `BarcodeValue` | `string` | Trimmed, 1–64 printable ASCII characters, no whitespace. **No** check-digit enforcement: scanners already verify symbology, and stores use internal codes. |
| `DocumentNumber` | `(DocumentKind, long)` | Formatting and parsing (`S-000123`). |
| `CurrencySettings` | code, symbol, symbol position (prefix/suffix), minor units (0–3), decimal separator, group separator, cash denominations (decimal list, used for quick-tender buttons) | Configurable, with no Lebanon-specific logic (`DATABASE.md` §11). |
| `TaxSettings` | mode (`Disabled`/`PriceIncludesTax`/`PriceExcludesTax`), default rate | |
| `Username` | `string` | Trimmed, case-insensitive comparison, 3–32 characters (`SECURITY.md` §5.3). |

Phone, email, and addresses are plain validated strings. A value object for them would add nothing in V1.

### 4.3 Rounding (explicit and tested)

1. All intermediate arithmetic uses `decimal` without rounding.
2. **Line level:** the gross amount (`unit price × qty`), line discount, allocated sale discount, and line tax are each rounded to the currency's minor units with `MidpointRounding.AwayFromZero`.
3. **Document level:** each total is the **sum of rounded line values**. Totals are never recomputed from unrounded values.
4. The sale-discount allocation uses largest-remainder distribution, so the allocations add up exactly.
5. Tax with `PriceIncludesTax`: `lineTax = round(lineNet × rate / (100 + rate))`. With `PriceExcludesTax`: `lineTax = round(lineNet × rate / 100)`, and the line total is `lineNet + lineTax`.
6. There is no cash (coin) rounding in V1 (U5): totals are never rounded for cash, silently or otherwise. The only artifact is the Domain extension point `ICashRoundingPolicy` (`Money Round(Money total, PaymentMethod method)`) with its single implementation `NoCashRounding`, which returns the total unchanged. No setting selects it in V1; a future policy would add a setting, a receipt line and tests.

`YourPOS.Domain.Tests` holds table-driven tests covering 0, 2, and 3 minor units, midpoints, inclusive and exclusive tax, and discount allocation remainders.

### 4.4 Domain events

**Not used in V1.** Every cross-aggregate effect of a use case (stock, cash, audit) is written as explicit, ordered steps in its handler inside one transaction (§8). The flow reads top to bottom, can be tested directly, and cannot trigger a hidden side effect outside the transaction. If a real need for decoupled reactions appears (for example multi-terminal notifications), this will be revisited in an ADR.

---

## 5. Repository and Unit of Work Contracts

Ports are defined in `YourPOS.Application/Abstractions/Persistence`. There is one repository per aggregate root, and it has only the methods that the use cases need. There is no generic `IRepository<T>`.

```csharp
public interface IUnitOfWork                                 // Phase 1 contract, implemented in Phase 2 (UnitOfWork over PosDbContext)
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct); // READ COMMITTED; used only by TransactionBehavior
    Task SaveChangesAsync(CancellationToken ct);             // flush tracked changes incl. staged audit rows
}
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);                // also rolled back on dispose if not committed
}

public interface IProductRepository
{
    Task<Product?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<bool> SkuExistsAsync(Sku sku, Guid? excludingId, CancellationToken ct);
    Task<bool> BarcodeExistsAsync(BarcodeValue value, CancellationToken ct);
    void Add(Product product);
}

public interface IInventoryRepository
{
    // SELECT ... FOR UPDATE, ordered by product_id (deadlock-safe, multi-terminal-ready);
    // rows are EF-tracked; InventoryItem.Apply mutates them and SaveChanges persists (R3).
    // An already-tracked unchanged row (and unchanged tracked Products of the same ids) is reloaded after the lock
    // (never stale); an inventory row with unsaved changes is refused
    // (InvalidOperationException) because it was changed without the lock.
    Task<IReadOnlyList<InventoryItem>> GetForUpdateAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct);
    void Add(InventoryItem item);
    void AddMovement(StockMovement movement);
}

public interface ICashSessionRepository
{
    Task<CashSession?> GetOpenForUpdateAsync(CancellationToken ct);   // row lock (D2 step 1)
    Task<Money> ComputeExpectedCashAsync(Guid sessionId, CancellationToken ct); // D1 formula, DATABASE.md §8
    void Add(CashSession session);
    void AddMovement(CashMovement movement);
}

public interface ISaleRepository
{
    Task<Sale?> GetAsync(Guid id, CancellationToken ct);
    Task LockForReturnAsync(Guid saleId, CancellationToken ct);       // pg_advisory_xact_lock (D2 step 2); app role cannot FOR UPDATE sales
    void Add(Sale sale);
}

public interface IDocumentNumberAllocator
{
    // UPDATE document_counters ... RETURNING next_number - 1 (row lock held until commit/rollback; U2).
    // Must be called inside the command's transaction and LAST among the ordered locks (§8).
    // P2-1: after the UPDATE and BEFORE returning, durably advances the external per-type high-water mark
    // (IDocumentNumberWatermark, LICENSING §7.11) to max(mark, number). A failed advance throws, so the transaction
    // rolls back and the document is not created (fail closed): a number can never be committed above the mark.
    Task<long> NextAsync(DocumentKind kind, CancellationToken ct);
}

public interface ICheckoutDraftStore                                  // U4, §11.4; not a domain repository
{
    Task<CheckoutDraft?> GetAsync(CancellationToken ct);              // the single draft row ('main')
    // One atomic INSERT ... ON CONFLICT (terminal_id) DO UPDATE; writes nothing when the cart is already a sale,
    // the stored draft belongs to another user (U13) or is newer (updated_at)
    Task<DraftSaveOutcome> UpsertAsync(CheckoutDraft draft, CancellationToken ct); // Saved | CartAlreadyCompleted | OwnedByAnotherUser | Stale
    void Delete();                                                    // staged; persisted by the command's SaveChanges
}

public interface IAuditTrail
{
    void Stage(AuditEntry entry);  // staged; persisted by the same SaveChanges/commit
}

public interface IIndependentAuditWriter   // own short transaction (permission.denied, §9.2)
{
    Task WriteAsync(AuditEntry entry, CancellationToken ct);
}
```

The others (`IPurchaseRepository`, `IReturnRepository`, `ICustomerRepository`, `ISupplierRepository`, `IExpenseRepository`, `IUserRepository`, `IRoleRepository`, `ISettingsRepository`, `ILicenseInformationRepository`) follow the same shape.

**Read side.** Queries do **not** go through repositories. Each area has a query-service port, for example `ICheckoutLookup.FindByBarcodeAsync`, `IProductSearch`, `ISalesReports`, and `ICashReports`. They return DTOs, not entities. Infrastructure implements them with `AsNoTracking` EF projections. Report aggregations use parameterized SQL through `Database.SqlQuery<T>` where LINQ would produce poor plans. Raw SQL exists **only** in Infrastructure.

**Infrastructure implementation**
- There is one `PosDbContext` (EF Core with Npgsql, snake_case naming, Fluent configurations per module). Both `IUnitOfWork` and all repositories wrap the same **scoped** context.
- `IUnitOfWork.BeginTransactionAsync` wraps `DbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted)`. Npgsql's EF execution strategy with retry-on-failure is **disabled** for transactional commands. Retrying a half-done financial command is not safe. A transient failure surfaces as `DatabaseUnavailable`, and the user retries. Because of this, a retry can never create a duplicate sale.
- `FOR UPDATE` loads use `FromSql` against the mapped table and are then tracked normally.
- `xmin` is mapped as the concurrency token on `Product`, `InventoryItem`, `CashSession`, and `ApplicationSetting`. A `DbUpdateConcurrencyException` becomes a `Conflict` error (§13).
- `IDocumentNumberAllocator` runs `UPDATE pos.document_counters SET next_number = next_number + 1 WHERE document_type = @kind RETURNING next_number - 1` over the command's connection and transaction (`DATABASE.md` §6). This is the one sanctioned raw `UPDATE … RETURNING` in the write path: the counter is not an aggregate and is never EF-tracked (R3 still governs stock).
- `ICheckoutDraftStore` is implemented over the same scoped `DbContext`; `CheckoutDraft` is an Application record serialized to `checkout_drafts.payload` (jsonb) with a `payload_version`.
- `DbContext` lifetime is **one DI scope per dispatched command or query** (§9.1). Contexts are never long-lived and never held by a ViewModel.

---

## 6. Data Model Dependencies

`DATABASE.md` owns the physical schema. It must support the invariants above. Constraints that the architecture depends on:

- a unique index on `barcodes.code`;
- a case-insensitive unique index on `products.sku` where the SKU is not null;
- a partial unique index allowing only one open `cash_sessions` row;
- a unique index on `(supplier_id, supplier_invoice_ref)` where the reference is not null;
- no `quantity_on_hand ≥ 0` check, because negative stock is configurable (§3.2, D3);
- `yourpos_app` holds UPDATE on `cash_sessions` and `inventory_items` (needed for `FOR UPDATE`) but only `SELECT, INSERT` on append-only tables (D2, D10);
- `yourpos_app` holds `SELECT` plus column-level `UPDATE (next_number)` on `document_counters` (U2), and full DML on `checkout_drafts` (U4; not financial history);
- `numeric(19,4)` money and `numeric(18,3)` quantities;
- `timestamptz` UTC;
- one `document_counters` row per document kind (`SALE`, `RETURN`, `PURCHASE`), and unique constraints on the three number columns (U2);
- a `search_name` column (normalized by `SearchTextNormalizer`) with a trigram index on products and customers (U1).

---

## 7. Time and Business Date

- `IClock` is defined in Application, with `UtcNow` and `Today` (the business date). `SystemClock` in Infrastructure implements it. Tests use `FakeClock`.
- Everything is stored as UTC `timestamptz`. The **business date** is the UTC timestamp converted to the store time zone, which is a `StoreProfile` setting defaulting to the Windows local zone. Reports group by business date.
- Licensing keeps its own trusted-time and monotonic checks inside `YourPOS.Licensing`. `IClock` does not try to detect rollback. That is the job of `ILicenseState` (§9.3).

---

## 8. Transaction Boundaries

Each of these runs as **one PostgreSQL transaction**, and its audit record is inside that transaction:

`CompleteSale`, `ReceivePurchase`, `ProcessReturn`, `AdjustStock`, `CorrectAverageCost` (U14), `OpenCashSession`, `RecordCashMovement`, `CloseCashSession`, `CreateExpense`, `VoidExpense` (D9).

Every other command that writes data also runs in one transaction through the same behavior, for example `CreateProduct` (product plus inventory item), `ChangeProductPrice`, `SaveCheckoutDraft`, `ClearCart` (draft delete plus, for a non-empty cart, the `cart.cancelled` row, U12), `VoidCart` and `VoidCheckoutDraft` (draft delete plus the `cart.voided` row, U12/U13). The exceptions are `RestoreBackupCommand`, `CreateBackupCommand`, `ValidateBackupCommand` and `DiscardPreviousDatabaseCommand`, which are marked `[NonTransactional]` because they run external tools or the elevated maintenance mode (see `BACKUP-RESTORE.md`); they write their audit rows in a short transaction of their own. `PrintReceiptCommand`, `PrintReturnReceiptCommand`, `ReprintReceiptCommand`, `TriggerCashDrawerCommand`, `OpenDrawerCommand`, `TestPrintCommand` and `TestCashDrawerCommand` never touch business data (U10, §15). Their **only** possible database write is an audit row, committed in its own short transaction whether or not the device succeeds: `sale.receipt_print_retried` / `return.receipt_print_retried` for a print retry, `sale.receipt_reprinted` for a reprint, and `cash_drawer.opened` (with the outcome) for `OpenDrawerCommand` and `TestCashDrawerCommand`. The first automatic print and `TriggerCashDrawerCommand` write no row, because `sale.completed` / `sale.refunded` already records the document; `TestPrintCommand` writes none. `LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand` and `RecoverOwnerPasswordCommand` are `[CommitsOnFailure]` (§9.2).

**Lock order (D2, extended by U2)** (to avoid deadlocks, including with future multiple terminals): (1) the open `cash_sessions` row `FOR UPDATE`; (2) `pg_advisory_xact_lock` keyed on the original sale id (returns only — `yourpos_app` cannot `SELECT … FOR UPDATE` insert-only tables); (3) `inventory_items` rows `FOR UPDATE` in ascending `product_id` order; (4) **last**, the `document_counters` row of the document kind (number allocation), so the counter — which every completing document of that kind needs — is held for the shortest possible time, from allocation to commit. Other mutable aggregates keep `xmin` optimistic concurrency. The `checkout_drafts` row is outside this order: `CompleteSale` deletes it in its final `SaveChanges`, and the only other writers (`SaveCheckoutDraft`/`ClearCart`/`VoidCart`/`VoidCheckoutDraft`) hold no other lock, so no cycle is possible. `CorrectAverageCost` (U14) takes only step (3) for one product, then the `products` row via `xmin`. **Product edits (Phase 2 review, B6):** a command that edits a `Product` (price, name, activation) and is not itself a posting must also take step (3) for that product **before** loading it, so a concurrent costed posting (purchase receive, return) that writes `products.average_cost` is never failed by an `xmin` conflict from a mere edit; the edit waits for the posting instead. **Lock before load:** every handler takes its D2 locks before it loads (and EF starts tracking) the affected `Product`, `InventoryItem` or `CashSession`; a row locked after it is already tracked would keep its stale in-memory values (EF identity resolution), and the repositories guard it (§5): an unchanged tracked row is re-read after the lock, a tracked inventory row with unsaved changes is refused.

### 8.1 CompleteSale

```text
Pipeline: validate payload → authorize sales.create (+ discount permissions if discounts present)
          → license gate → BEGIN (READ COMMITTED)
 1. Lock the open CashSession (FOR UPDATE). None → NoOpenCashSession error.
 2. Lock InventoryItems FOR UPDATE (ascending product_id; rows EF-tracked).
 3. Load the referenced Products (read after the inventory lock, so AverageCost is current, §3.2).
    Missing or inactive → ProductUnavailable error.
 4. Load TaxSettings/CurrencySettings; build lines from AUTHORITATIVE DB prices, average costs, and tax rates.
 5. DiscountPolicy.Check(discounts, user capabilities). Over the limit → DiscountNotPermitted.
 6. SalePricingPolicy computes totals. Compare with command.ExpectedTotal;
    mismatch → PriceChanged error (the UI refreshes the cart; nothing is written).
 7. Validate payments against the total (exact applied sum; cash change rules; ICashRoundingPolicy = NoCashRounding).
 8. number = IDocumentNumberAllocator.NextAsync(SALE)   ← counter row locked LAST (U2); held until COMMIT.
    The allocator advances the external high-water mark to `number` before it returns (P2-1), i.e. before COMMIT.
 9. Sale.Complete(number, lines, payments, sessionId, cashierId, customerId?, now) → repository.Add.
10. For each line: InventoryItem.Apply(SALE, −qty, unitCost: line's average-cost snapshot, ref: sale item,
    allowNegativeSale) → StockMovement added; QuantityOnHand and QuantityAfter computed in Domain (R3).
11. (No CashMovement: the Cash Payment row is the drawer record, D1.)
12. ICheckoutDraftStore.Delete() — the draft becomes the sale in the same transaction (U4).
13. Audit: sale.completed {saleId, number, total, lineCount, paymentMethods}.
14. SaveChanges → COMMIT.
Post-commit: return {SaleId, Number, ChangeDue}. The ViewModel shows the change and hands the sale to the
Desktop PostCommitHardwareCoordinator (U10, §15): (a) PrintReceiptCommand only if the receipt printer is Enabled;
then (b) TriggerCashDrawerCommand(sale) only if the cash drawer is Enabled and the sale has a Cash payment,
whether or not the print succeeded. With both devices disabled nothing is dispatched and the sale is complete.
A device failure never rolls back the sale or its number.
Any failure in steps 1–14 → ROLLBACK. No sale, item, payment, stock movement, audit row or number consumption
remains, and the draft is still there.
Step 10 applies the negative-stock rule (§3.2, D3); a warning shown in the cart does not block unless the setting is false.
```

Numbering is **gapless** (U2): the counter increment is part of the transaction, so a rollback returns the number, and a committed number is never reused because sales are never deleted. The only exception is a restore of an older backup: counters carry forward and the skipped range is recorded as retired, because never reusing a number beats gaplessness (U2-R, `DATABASE.md` §6, `BACKUP-RESTORE.md` §6). After total machine loss the floor also includes the Owner-entered last issued number (P2-1, `BACKUP-RESTORE.md` §6a). A printing failure never changes or cancels the number. The allocation happens after the pricing, discount and payment checks, so most invalid submissions never take the counter lock; a later failure (for example the negative-stock rule in step 10) simply rolls the increment back.

### 8.2 ReceivePurchase

```text
Pipeline: validate → authorize purchases.create → license gate → BEGIN
 1. Load Supplier. Missing or inactive → SupplierUnavailable.
 2. If an invoice ref is given, check it is not a duplicate for this supplier (the DB unique index is the backstop).
 3. Lock InventoryItems FOR UPDATE (ascending product_id).
 4. Load Products (active) for all lines (after the lock, so AverageCost is current).
 5. number = IDocumentNumberAllocator.NextAsync(PURCHASE)   ← counter locked last (U2).
    Purchase.Receive(number, supplier, lines, userId, now) → Add.
 6. For each line, in line order: onHandBefore = item.QuantityOnHand;
    product.FoldIntoAverageCost(onHandBefore, qty, unitCost) (U7, §3.2; xmin checked on save);
    InventoryItem.Apply(PURCHASE, +qty, unitCost, ref: purchase item).
 7. Audit: purchase.received {purchaseId, number, supplierId, total}, plus one product.cost_changed
    {productId, oldCost, newCost, source: "purchase", sourceId} per product whose average actually changed.
 8. SaveChanges → COMMIT.
```

### 8.3 ProcessReturn

```text
Pipeline: validate → authorize returns.create → license gate → BEGIN
 1. Lock the open CashSession FOR UPDATE (every return requires one). None → NoOpenCashSession.
 2. pg_advisory_xact_lock on the original sale id (serializes concurrent returns of the same sale, D2);
    load its items and all previous ReturnItems for it.
 3. ReturnPolicy validates returnable quantities and computes per-line refunds (with the final-remainder rule).
 4. Lock InventoryItems FOR UPDATE for restocked lines (ascending product_id); load their Products.
 5. number = IDocumentNumberAllocator.NextAsync(RETURN)   ← counter locked last (U2).
    Return.Create(number, sale, items, reason, method, sessionId, userId, now) → Add.
 6. For each restocked line: product.FoldIntoAverageCost(onHandBefore, qty, original SaleItem.UnitCost) (U7);
    InventoryItem.Apply(RETURN, +qty, unitCost: original SaleItem.UnitCost, ref: return item).
 7. (No CashMovement: a Cash refund reduces expected cash through Return.RefundTotal, D1.)
 8. Audit: sale.refunded {returnId, number, originalSaleId, refundTotal, method}, plus product.cost_changed
    (source: "return") per product whose average actually changed.
 9. SaveChanges → COMMIT.
Post-commit: the PostCommitHardwareCoordinator (U10, §15) sends PrintReturnReceiptCommand only if the printer is
Enabled, then TriggerCashDrawerCommand(return) only if the drawer is Enabled and the refund method is Cash
(whether or not the print succeeded). A device failure never rolls back the return or its number.
```

### 8.4 CloseCashSession

```text
Pipeline: validate (counted ≥ 0) → authorize cash.session.close
          → license gate (ALLOWED in Restricted/Invalid mode, D7) → BEGIN
 1. Lock the open CashSession FOR UPDATE. None → NoOpenCashSession.
 2. expected = ComputeExpectedCashAsync(sessionId): OpeningFloat + cash payments (net of change)
    − cash refunds + CashIn − CashOut − ExpensePayout + ExpenseVoid (D1).
 3. session.Close(counted, expected, userId, note?, now): stores Expected, Counted, Difference,
    ClosedAt, and ClosedBy; status → Closed (immutable from here).
 4. Audit: cash_session.closed {sessionId, expected, counted, difference}.
 5. SaveChanges → COMMIT.
Post-commit: the ViewModel shows the session summary (GetCashSessionSummaryQuery).
```

Holding the session row lock in steps 1–5 means no sale, return, or cash movement can post between the computation in step 2 and the close, because every posting command takes the same lock first (D2).

### 8.5 CreateExpense / VoidExpense (drawer-paid)

```text
CreateExpense: validate → authorize expenses.create → license gate → BEGIN
 1. If PaymentSource = CashDrawer: lock the open CashSession FOR UPDATE. None → NoOpenCashSession.
 2. Expense.Create(...) → Add; if CashDrawer: CashSession.Record(ExpensePayout, amount, ref: expense).
 3. Audit: expense.created. SaveChanges → COMMIT.

VoidExpense: validate (reason) → authorize expenses.void → license gate (BLOCKED in Restricted) → BEGIN
 1. If the expense was drawer-paid: lock the open CashSession FOR UPDATE. None → NoOpenCashSession.
 2. expense.Void(reason, userId, now) → AlreadyVoided error if voided (DB trigger is the backstop).
 3. If drawer-paid: CashSession.Record(ExpenseVoid, amount, ref: expense) in the CURRENT open session.
 4. Audit: expense.voided. SaveChanges → COMMIT.
```

---

## 9. Application Pipeline

### 9.1 Dispatcher

The project uses an in-house dispatcher (not MediatR, see ADR-005):

```csharp
public interface ICommand<TResult> { }
public interface IQuery<TResult> { }
public interface ICommandHandler<TCommand, TResult> where TCommand : ICommand<TResult>
{ Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken ct); }

public interface IDispatcher
{
    Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default);
    Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default);
}
```

`Dispatcher` creates a **new DI scope per call**. The scope holds a fresh `DbContext`, repositories, and the audit collector. It then resolves the pipeline behaviors and the handler inside that scope. Handlers and behaviors are registered by assembly scanning at startup.

### 9.2 Behavior order

```text
[Commands]
 CorrelationBehavior     – new CorrelationId, Serilog LogContext, timing, outer exception → Error mapping (§13)
 ValidationBehavior      – IValidator<TCommand> (structural rules, no DB) → Validation error
 AuthorizationBehavior   – [RequiresPermission("sales.create")] vs ICurrentUser permissions → Forbidden
 LicensePolicyBehavior   – RestrictedModePolicy.IsAllowed(commandType) vs ILicenseState.Mode → LicenseRestricted
 TransactionBehavior     – begin → handler → IUnitOfWork.SaveChanges (flushes staged audit) → commit
 Handler                 – domain calls; stages audit via IAuditTrail
[Queries]
 CorrelationBehavior → ValidationBehavior → AuthorizationBehavior → Handler   (no license gate: reads are always allowed)
```

- **Authorization declaration.** Every command and query has **exactly one** of `[RequiresPermission(code)]`, `[RequiresAuthenticatedUser]` (for example `ChangeOwnPasswordCommand`, `LogoutCommand`, `LockSessionCommand`, `UnlockSessionCommand`, `RequestOverrideCommand`, `ChangeOwnLanguageCommand`, `ClearCartCommand`, `VoidCartCommand`, `PrintReceiptCommand`, `PrintReturnReceiptCommand`, `TriggerCashDrawerCommand`), or `[AllowAnonymous]` (`LoginCommand`, `CreateInitialOwnerCommand`, `RecoverOwnerPasswordCommand`, `InstallInitialLicenseCommand`, `GetLicenseStatusQuery`, `GetDeviceRequestCodeQuery`, `GetSignInContextQuery`). An architecture test enforces this. Optional modifiers (Phase 4): `[RequiresStepUp]` (with `[RequiresPermission]` and `IGrantBearer`), `[AllowedWhileLocked]`, `[AllowedBeforePasswordChange]` (SECURITY §6.5). **License installation is split (D5, R11):** `InstallInitialLicenseCommand` is `[AllowAnonymous]`, and its handler takes the first-run setup advisory lock (the same key as `CreateInitialOwnerCommand`, `DATABASE.md` §10), verifies that the user table is empty, and otherwise rejects; `InstallLicenseCommand` is `[RequiresPermission("license.manage")]` plus step-up. Restricted mode still allows login, so the Owner can always renew; a forgotten Owner password uses the recovery code (`SECURITY.md` §5.5).
- **System principal (R5).** `SystemPrincipal` is a fixed `ICurrentUser` (no user ID, no session, `IsSystem = true`) used only by the headless scheduled backup (`YourPOS.exe --backup scheduled`) and by the automatic session-close backup that follows `CloseCashSessionCommand`. `AuthorizationBehavior` admits it **only** for commands declared `[SystemOperation]` (in V1: `CreateBackupCommand`) and treats it as holding that command's permission; for every other command it returns `Forbidden`. It is created only by the composition root for these two entry points and can never be obtained from UI input (no login path, no ViewModel can construct it). Audit rows written under it have `user_id = NULL` and `metadata.actor = "system"`.
- **Security counters survive failure (R4).** `LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand` and `RecoverOwnerPasswordCommand` are declared `[CommitsOnFailure]`. Their handlers write lockout counters (`users.failed_login_count`, `locked_until`, `last_failed_login_at`; `owner_recovery.failed_attempt_count`, `locked_until`) and the failure audit row through `ISecurityCounterWriter`, which persists them in **their own committed transaction**, independent of the command's `Result`. A wrong password therefore returns a failure *and* leaves the incremented counter and the `user.login_failed` / `override.denied` / `recovery_code.use_failed` row committed. Success-path bookkeeping (counter reset, rehash-on-login) commits in the normal transaction.
- **Extra permissions inside a handler.** When a command needs a permission that depends on its data, such as discounts on `CompleteSaleCommand`, the handler checks it through `ICurrentUser.Has(code)`.
- **Failed authorization** is logged and also written to `AuditLog` (`permission.denied`) in a **separate short transaction**, because the command's own transaction never starts.
- **Audit placement.** The baseline puts "Audit" at the end of the pipeline. It is realized as the staged `IAuditTrail` entries, which `TransactionBehavior` persists **inside** the commit. The audit record and the business change therefore commit or roll back together.

### 9.3 Where the abstractions live

| Abstraction | Defined in | Implemented in | Notes |
|---|---|---|---|
| `IClock` | Application | Infrastructure `SystemClock` | Domain receives `now` as an argument |
| `ICurrentUser` | Application | Application `UserSessionContext` (singleton in-memory session set by `LoginCommand`/`LogoutCommand`); `SystemPrincipal` for the two system entry points (§9.2) | Holds session ID, user ID, username, role, and permission set. Has `Has(code)` and `IsSystem`. Auto-lock/idle timeout is in `SECURITY.md`. |
| `ILicenseState` | Application | Infrastructure `LicenseStateAdapter` over `YourPOS.Licensing` (D4) | Returns a `LicenseSnapshot` (`LICENSING.md` §10.1): `Mode` (Full/Warning/Grace/Restricted/Invalid), `Reason`, `ExpiresAt`, and display data. Re-evaluated at startup, periodically (every 5 min), and after `InstallInitialLicenseCommand`/`InstallLicenseCommand`. |
| `RestrictedModePolicy` | Application | — (static table) | **Command type** → `AllowedInRestricted` / `BlockedInRestricted`, exactly as in `LICENSING.md` §6.2 (per command, because e.g. `ResetUserPasswordCommand` and `CreateUserCommand` share `users.manage`, D6). Applies to Restricted and Invalid. Unclassified commands are blocked. It is the single place this rule lives. |
| `IAuditTrail` | Application | Infrastructure (stages `AuditLog` entities in the scoped `DbContext`) | |
| `ISecurityCounterWriter` | Application | Infrastructure (own connection and short transaction) | Used only by `[CommitsOnFailure]` commands (§9.2) |
| `IHardwareProfile` | Application | Infrastructure `HardwareProfile` (builds `HardwareOptions` from the machine file on every reload; an invalid edit keeps the last good state and logs a warning; Phase 1) | §15 (U10); effective printer/drawer states, re-read on machine-settings change |
| `IReceiptPrinter` | Application | Infrastructure (Phase 13) | §15; print and status only (no drawer method, U10) |
| `ICashDrawer` | Application | Infrastructure (Phase 13: through-printer ESC/POS pulse adapter and direct adapter) | §15 (U10) |
| `ICheckoutDraftStore` | Application | Infrastructure (`checkout_drafts`) | §11.4 (U4) |
| `ICashRoundingPolicy` | Domain | Domain `NoCashRounding` (only implementation in V1) | §4.3 (U5) |
| `ILocalizationService` | Desktop | Desktop (`.resx` resources) | §11.6 (U1); not an Application port, because Application never produces display text |
| `IBackupService` | Application | Infrastructure (`pg_dump`/`pg_restore` runner) | §16 |
| `IPasswordHasher` | Application | Infrastructure | Algorithm in `SECURITY.md` |
| `IMachineSettingsStore` | Application | Infrastructure (JSON file in ProgramData) | §12 |
| `IDispatcher`, `IPipelineBehavior<,>` | Application | Application `Dispatcher` (behavior order fixed in the dispatcher, not by registration) | §9.1–9.2; Phase 1 |
| `IValidator<T>` | Application | Per command (assembly scan) | Fills `ValidationErrors` with field → **codes** (no text); Phase 1 |
| `ICorrelationContext` | Application | Application (scoped per dispatch) | `CorrelationId` for logs and the Unexpected message; Phase 1 |
| `IOverrideGrantStore`, `IAuthorizationContext` | Application | Application (in-memory one-shot grants) | Manager-override and step-up grants consumed by `AuthorizationBehavior` (SECURITY §6.5); Phase 4: bound to grant id + permission + requester + target command name, carried by `IGrantBearer` commands, `[RequiresStepUp]`, cleared on session end; Phase 1 |
| `SystemOperationRunner` | Application | Application | The only way to run as `SystemPrincipal` (internal, flows via `AsyncLocal` for that one call); used only by the composition root (R5); Phase 1 |
| `IIndependentAuditWriter` | Application | Infrastructure (own short transaction; Phase 1 placeholder logs only) | `permission.denied` (throttled 1/user/permission/minute) |
| `IExceptionTranslator` | Application | Infrastructure (`NpgsqlExceptionTranslator`, `ConfigurationExceptionTranslator`, `DeviceExceptionTranslator`) | §13.2; `CorrelationBehavior` asks each, else `Unexpected` |
| `PermissionCatalog` / `PermissionCodes` | Application | — (static) | The 42 codes of SECURITY §7.2 with default role grants, override and step-up flags; Phase 2 seeds from it |

**Phase 1 placeholders (replaced in Phase 2):** `NotConfiguredUnitOfWork`, `NotConfiguredAuditTrail` and `NotConfiguredSecurityCounterWriter` fail clearly if used; `LoggingOnlyIndependentAuditWriter` logs the event type only.

Until Phase 15, `ILicenseState` is served by a `DevelopmentLicenseState` (always Full). It is registered **only** when the host environment is `Development`, and the Release composition root refuses to start without the real adapter: until Phase 15 every non-Development host registers `MissingLicenseAdapterGuard`, whose `Licensing` options validation fails startup. Final Quality verifies this.

---

## 10. Security Hooks

`SECURITY.md` owns this. The architecture guarantees these hooks:

- authorization runs in `AuthorizationBehavior` for every command and query;
- secrets never cross the logging redaction layer (§14);
- credentials come from a protected store and never from `appsettings.json` (§12).

---

## 11. Desktop (WPF, MVVM)

### 11.1 Host and shell

- `App.xaml.cs` builds a `Microsoft.Extensions.Hosting` generic host with DI, configuration, and Serilog. `CompositionRoot` calls `AddApplication()` and `AddInfrastructure(config)`. This is the **only** place Desktop touches Infrastructure.
- Startup sequence:
  1. Splash
  2. Load config
  3. DB health check (`DatabaseUnavailable` screen with retry)
  4. Pending-migration check (the app **never** auto-migrates, D16. If migrations are pending, the app shows a blocking maintenance screen whose Owner-confirmed "Upgrade database" action relaunches `YourPOS.exe --maintenance upgrade-db` elevated; `DATABASE.md` §12, `DEPLOYMENT.md` §5.5.)
  5. License evaluation
  6. First-run wizard if there are no users (license import, store details, Owner account; `DEPLOYMENT.md` §7)
  7. Login (with the language toggle, §11.6; the UI switches to the user's preferred language after login)
  8. Shell (the Register restores a checkout draft if one exists, §11.4)
- **Shell:** one `MainWindow` with a persistent navigation rail and top status bar (user, shift state, license mode, DB state, and printer/drawer indicators only for enabled devices, U10), plus one content region bound to `ShellViewModel.Current`. Views are chosen by implicit `DataTemplate` (ViewModel type → View). Checkout is the default landing area for users with `sales.create`.
- `INavigationService.NavigateTo<TViewModel>(parameter?)` resolves the ViewModel from DI (transient), calls `INavigationAware.OnNavigatedToAsync`, and swaps the region. Navigation items are hidden when the user lacks the permission. This is only a convenience, because the pipeline still enforces it.
- Dialogs go through `IDialogService` (confirm, input, and custom dialog ViewModels). No `MessageBox` calls appear in ViewModels.

### 11.1a Phase 3 shell, navigation, dialogs and startup (Presentation)

All WPF-free and unit-tested in `YourPOS.Presentation`: `INavigationService`/`NavigationService` (transient VMs from DI, `INavigationAware` veto and lifecycle, permission refusal as a UI convenience), `NavigationDestination` registered with `AddNavigationDestination<TViewModel>` (Phase 4 to 7 add their own; only the Debug component gallery exists), `NavigationRailViewModel`, `ShellViewModel` (back office and Register modes, landing rules, Ctrl+B/R/1..9/F1, language switch that never re-navigates, `IsActive` gate so shortcuts are inert during startup), `TopBarViewModel`, `RegisterHeaderViewModel`, `LicenseBannerViewModel`, `StatusBarViewModel`, `DialogHostViewModel`/`IDialogService` (one dialog at a time, FIFO), `IStatusMessageService`, `StartupViewModel` with `IStartupGate` (Phase 4: first run order 100, login order 200), and the hook interfaces `IShiftStatusProvider`, `IBackupStatusProvider`, `IInputLanguageMonitor`, `ILanguagePreferenceStore`, `IMaintenanceLauncher`, `IAppLifetime`, `IUiThread`. Two anonymous read-only queries feed startup: `CheckDatabaseHealthQuery` (Application) and `GetDisplaySettingsQuery` (Infrastructure handler). Desktop adds views (implicit DataTemplates), `WpfUiThread`, `WpfAppLifetime`, `WindowsInputLanguageMonitor` and `ThemeWiring`; `CompositionRoot.AddDesktop` calls `AddPresentation()`. The contract list is `tests/YourPOS.Presentation.Tests/Shell/CompositionContractTests`.

### 11.1b Phase 4 identity UI (Presentation `Identity`)

`AddIdentityPresentation()` (after `AddPresentation`) registers: the two startup gates, `FirstRunGate` (order 100; asks `GetSignInContextQuery`, runs `FirstRunWizardViewModel` only while no user exists: store, currency, Owner account, then the one-time recovery code with an "I have saved it" check) and `LoginGate` (order 200; `LoginViewModel` with the language toggle and the Owner recovery panel, then `ForcedPasswordChangeViewModel` when the account uses a temporary password); `ISessionCoordinator` (lock, sign out, change password); `IIdleLockService` + `IUserActivityMonitor` (idle lock, monotonic time, armed by the login gate from `LoginResult.IdleLockMinutes`); `IAuthorizationPrompt` (step-up and manager-override dialog for later phases); `UserLanguagePreferenceStore` (replaces the inert `ILanguagePreferenceStore`: saves through `ChangeOwnLanguageCommand` only for a signed-in user); and the `users` and `roles` navigation destinations (Administration group, `users.manage` / `roles.manage`).

- **Window flow.** Lock and sign out replace the shell with the startup region: `MainWindowViewModel.ShowGateAsync` (lock screen; the shell and its page stay alive and the shell shortcuts are disabled via `ShellViewModel.IsActive`) and `ReauthenticateAsync` (`StartupViewModel.RunGatesAsync(Login)`, then `Completed` re-enters the shell at the landing page for the new session). Sign out and switch user first call `INavigationService.ResetAsync`, so a page that vetoes leaving (a sale in progress) blocks the sign out. `DialogHostViewModel.CancelAll` runs on lock and sign out so no dialog stays visible over the lock screen.
- **Step-up inside the dialog.** Dialogs never stack (`DialogHostViewModel`), so every dialog whose command is `[RequiresStepUp]` (`StepUpDialogBase`: add/edit user, reset password, disable/enable, save role permissions) carries its own "Your password" field. The dialog obtains the grant with `RequestOverrideCommand` (approver = the signed-in user) and runs the command with the grant id; the Application pipeline remains the only authority.
- **Passwords in the UI.** Passwords are `SecretText` properties set by `PasswordAssist` (a two-way attached property on `PasswordBox`); ViewModels clear them after every attempt. Nothing in Presentation or Desktop reads a password as a plain string except `SecretText.Reveal()` at the point of comparison (confirm-password equality) and the one-time display of a newly generated recovery code.
- **Permission-aware navigation.** Unchanged from Phase 3 (`NavigationService.IsPermitted`, rail and landing filtering over `ICurrentUser.Has`); the session becomes real in Phase 4. Hiding is a convenience: `AuthorizationBehavior` rejects the same calls when dispatched directly (integration-tested).

### 11.2 ViewModel responsibilities

- ViewModels hold screen state, commands (`[RelayCommand]` / `AsyncRelayCommand` from CommunityToolkit.Mvvm), and field-level input validation for immediate feedback. They call **only** `IDispatcher`, `INavigationService`, `IDialogService`, and presentation services (formatting, toasts).
- A ViewModel **never** references `DbContext`, repositories, or Infrastructure types, and never calculates financial values except through Application's `CheckoutCart` (§11.4).
- Code-behind is limited to view concerns: focus management, the scanner listener attachment, and animations. It contains no business decisions.
- Each screen gets one ViewModel, and child ViewModels are used for complex parts. `CheckoutViewModel` composes `CartViewModel`, `PaymentViewModel`, and `ProductSearchViewModel` to avoid a giant ViewModel.
- ViewModels live in `YourPOS.Presentation` (WPF-free, §2.1) and are unit-tested there; their views live in Desktop.
- Every `Result` failure maps to UI state through the error presentation in Presentation (`ErrorText` for the key/args mapping, §13.3).

### 11.3 Async and UI-thread rules

- All dispatcher calls are `async` and are awaited from `AsyncRelayCommand`. Nothing blocks with `.Result` or `.Wait()`.
- Application and Infrastructure use `ConfigureAwait(false)`. ViewModels do not, so continuations return to the UI thread.
- `AsyncRelayCommand` disables its button while it runs, which prevents a double-submit of `CompleteSale`. The command also carries a client-generated `Guid` (the sale ID, UUIDv7), so a duplicate submission fails on the primary key instead of creating a second sale.
- Reports and searches pass a `CancellationToken`. A new search cancels the previous one.
- Heavy work (reports, CSV export) never runs on the UI thread. Export writes the file off-thread.

### 11.4 Checkout cart and crash-recovery draft

`CheckoutCart` is an **Application-layer** object, and there is one per checkout screen. It holds lines of product snapshots from `FindProductByBarcodeQuery` or `SearchProductsQuery`, plus quantities and discounts, and recomputes totals with the Domain `SalePricingPolicy`. On Pay, the ViewModel builds a `CompleteSaleCommand` from the cart: lines, discounts, payments, customer, and `ExpectedTotal`. The handler recomputes everything from the database (§8.1). The UI is responsive because it computes locally, and the result is correct because the handler is authoritative.

Adding the same product twice by scanning increments the existing line's quantity instead of adding a new line.

**Crash-recovery draft (U4, ADR-007).** There is exactly one active cart and no manual parking. So that an app crash, power cut or forced restart does not lose a half-rung sale, the cart is mirrored to the single `checkout_drafts` row (`DATABASE.md` §3.4):

- **What is saved:** the cart id (the client-generated UUIDv7 that becomes `Sale.Id`), the lines (product id, quantity, entered line discount), the sale-level discount, the customer id, the user id and the open cash session id. **Not saved:** prices or totals as truth (they are re-priced from the database on restore and again by `CompleteSale`), payments and tendered amounts (the payment panel is never persisted; tender is re-entered), or anything secret. A draft is not a sale: it has no number and no stock, cash or financial effect.
- **When it is saved:** after every cart mutation, a Desktop `CheckoutDraftAutosaver` sends `SaveCheckoutDraftCommand` debounced (about 300 ms) and single-flight (at most one save in flight; the newest snapshot wins) off the UI thread. Saving never blocks scanning or the next keystroke. A failed save shows a status-bar warning ("Unfinished sale is not being saved") and the sale flow continues; the next mutation retries.
- **Ownership (U13):** a draft belongs to the cashier who created it (`user_id`). Only its owner can save, restore, continue or clear it; `SaveCheckoutDraftCommand` rejects a save over another user's draft. There is no ownership transfer and no "continue with approval" in V1.
- **Stale-save guard:** on Pay the autosaver cancels pending saves. `SaveCheckoutDraftCommand` rejects a snapshot whose cart id already exists as a sale, so a late save can never resurrect a completed cart.
- **When it is deleted:** `CompleteSaleCommand` deletes it in the **same transaction** as the sale (§8.1, step 12). `ClearCartCommand` ("Cancel sale" by the cart's own user; audited `cart.cancelled` when the cart is non-empty, U12), `VoidCartCommand` (the caller's own cart on logout or switch user, or the caller's own draft from a closed shift; audited `cart.voided`) and `VoidCheckoutDraftCommand` (another user's draft, U13; audited `cart.voided`) delete it too. A cart that becomes empty by removing its last line deletes the draft without an audit row (line removal is not audited, D17/U8).
- **Restore:** when the Register loads, `GetCheckoutDraftQuery` returns the draft, if any.
  - **Same user:** the cart is rebuilt and **re-priced from the database**, with a clear banner "Unfinished sale restored" that lists any line whose price changed or whose product is no longer available (such lines are dropped from the cart, and the banner says so). If the draft's cash session has since been closed, the lines are still restored; completing requires an open session as always.
  - **Another user's draft** (possible only after a crash, because logout and switch user already require completing or voiding the cart): it is never transferred. Any signed-in user who opens the Register sees that it exists (owner name, line count, approximate total, time) and **cannot sell** until it is resolved. They cannot continue or modify it. Only a holder of `sales.draft.void` (Owner, Manager; a Cashier only through the manager-override dialog, which records the Manager as approver) can void it with `VoidCheckoutDraftCommand` (U13), audited `cart.voided` `{draftOwnerId, approverId?, …U12 fields}`. Otherwise the owner signs in and resolves it.
- **Restricted/Invalid license mode:** the draft is kept and can be saved, cleared or voided, including `VoidCheckoutDraftCommand` (all Allowed, `LICENSING.md` §6.2); `CompleteSaleCommand` is blocked.
- **Backup/restore:** a restore empties `checkout_drafts` (`BACKUP-RESTORE.md` §6), because a draft from the backup's point in time is meaningless.
- **Multi-terminal:** the row is keyed by `terminal_id` (always `'main'` in V1), so a future terminal gets its own draft without a schema redesign.

### 11.5 Barcode scanner (keyboard wedge)

Supported hardware is USB or Bluetooth HID keyboard-wedge scanners configured to send **Enter** as the suffix. This is the factory default for nearly all scanners and is documented in `DEPLOYMENT.md`. There is no serial or OPOS driver in V1.

**Keyboard-layout independence (R20).** The app does not rely on switching the input language. The scanner must be configured in a layout-independent or layout-compatible mode (for example the scanner's "emulate numeric keypad / Alt+code" mode, or its keyboard-country setting matched to the Windows layout); the setup guide documents this per common scanner family. Settings → Hardware (`settings.device.manage`, U10) includes a **Scanner test**: the user scans a printed reference barcode, and the app compares the received text with the expected value and flags garbled input (for example Arabic or AZERTY characters in place of digits) with the fix. This section is the **canonical detector specification**; `DESIGN-SYSTEM.md` §10.4 references it.

The checkout screen detects scans in two layers:

1. **Primary.** The checkout's scan/search box holds keyboard focus by default, and focus returns to it after every action, including after a dialog closes. Enter in that box runs `FindProductByBarcodeQuery` with the exact text:
   - **exactly one match** adds the product to the cart;
   - **no match** runs `SearchProductsQuery` and opens the results list. This allows search by name or SKU with the same box.
2. **Burst capture.** A `ScannerInputListener` is attached to the checkout view's `PreviewTextInput`/`PreviewKeyDown`. It catches scans while focus is elsewhere on the checkout (for example the quantity editor):
   - Keystrokes are classified by inter-key interval. A burst is at least `MinLength` (default 4) characters with **each** interval ≤ `MaxInterKeyMs` (default 35 ms), ending in the Enter suffix, with the whole burst within `MaxBurstMs` (default 300 ms).
   - The listener buffers characters and holds each one back for at most `MaxInterKeyMs`. If the next key doesn't arrive in time, the buffered characters are re-raised to the focused element as normal text input, so human typing is not lost and the delay is not noticeable.
   - A completed burst is marked handled and raised as `BarcodeScanned(value)`. It never lands in the focused field.
   - The thresholds are machine settings (§12) because scanners differ. Phase 7 tunes them with real hardware on Windows.
3. **Outside checkout**, for example in the product form's barcode field, scans are plain text input into the focused field. The field treats Enter as "accept".

A scan while a modal payment dialog is open is ignored, with an audible or visual cue. The cart is never changed behind a dialog.

### 11.6 Localization: English and Arabic (U1)

V1 ships **English (LTR)** and **Arabic (RTL)**. Localization is architecture, not a later patch: every phase that adds UI adds both languages. Visual rules for RTL (mirroring, icons, typography) are owned by `DESIGN-SYSTEM.md` §13; this section owns the mechanics.

**Where text lives**
- All UI text is in `.resx` resources in `YourPOS.Desktop`: `Strings.resx` (neutral = English) and `Strings.ar.resx`. Keys are stable and area-scoped (`Checkout.Pay`, `Error.Sale.PriceChanged`, `Enum.PaymentMethod.Cash`, `Audit.sale.completed`). **No literal user-facing text in XAML or ViewModels.**
- **Application and Domain never produce user-facing text.** They return error **codes** plus parameters (`Error.Code`, `MessageKey`, `Args`; field errors are codes too, §13.1), enum values, and data. Presentation maps codes to keys (`ErrorText`, §13.3) and the localization service renders them. This keeps the `Result<T>` model (ADR-006) language-independent and testable.
- **Printed receipts are the one exception outside Desktop:** the receipt renderer in Infrastructure has its own small resource set (`ReceiptStrings.resx` / `ReceiptStrings.ar.resx`) because receipt text is device output in the store's **receipt language**, not UI text (§15).
- Log files are always English/invariant. Audit rows store language-neutral codes and values (`event_type`, metadata keys, enum codes) and are rendered in the viewer's language by the audit viewer. Enum and lookup display (payment methods, movement types, refund methods, roles, license modes, audit outcomes) is localized from codes; the three system role names are displayed from their fixed role ids, not from `roles.name`.

**Runtime switch without restart**
- **Where the code lives (P3-D1).** `ILocalizationService` and its implementation `LocalizationService` are WPF-free, in `YourPOS.Presentation.Localization` (singleton), together with `LocalizedText`, `LtrText`/`BidiIsolation`, `SupportedLanguages`, `TemplateFormatter`, `FormattingCultureFactory`, `PluralRules` and `PseudoLocalizer`. The service reads strings through the port `IStringTable`; Desktop implements it as `ResxStringTable` over the `Strings.resx` ResourceManager. Desktop keeps only the WPF adapters: `{loc:Tr}` (`TrExtension`), `{loc:TrBinding}`, `LocalizationSource`, `LocalizedTextConverter` (delegates to `Render`) and `LocalizationRoot` (binds `FlowDirection` from `IsRightToLeft` and `Language` from `CurrentLanguage` through `RightToLeftToFlowDirectionConverter` / `LanguageToXmlLanguageConverter`). Money and numbers are in `YourPOS.Presentation.Formatting` (`CurrencyFormat`, `MoneyFormatter`, `QuantityFormatter`, `NumericInputParser`, the `IDisplaySettings` contract); error text in `YourPOS.Presentation.Errors.ErrorText`.
- `ILocalizationService` exposes an indexer `this[string key]`, `Format(key, args)`, `Format(LocalizedText)`, `Render(object?)` (LocalizedText / Error / enum / string), `CurrentLanguage` (`en`/`ar`), `IsRightToLeft`, `FormattingCulture`, and change notification (`INotifyPropertyChanged` raising `Item[]`, plus a `LanguageChanged` event).
- **Plurals:** `LocalizedText.Plural(baseKey, count, args)` keeps the base key and count; the service picks `{baseKey}.{zero|one|two|few|many|other}` with `PluralRules` (CLDR integer rules for en/ar; non-integers → other) for the language current at render time, so a switch re-selects the category. The count is also the `{count}` placeholder. A family missing the selected category falls back to `.other` and logs the missing key once.
- **Pseudo-localization (Debug only):** `qps-ploc` (accented, ~+40 %, bracketed, placeholders untouched) and `qps-plocm` (same text, right-to-left) derive from English. `SupportedLanguages.All` stays `[en, ar]`; `SetLanguage` accepts the pseudo-locales only when the service is constructed with `allowPseudoLocales: true`, which the composition root passes only in Debug builds.
- XAML uses the markup extension `{loc:Tr Key}`, which returns a **Binding** to the service indexer, so every label updates live when the language changes. `x:Static` and `StaticResource` are **not** used for text, because they never update at runtime.
- Text built by ViewModels (status messages, banners, validation) is held as a key plus arguments (a `LocalizedText` value) and formatted by a converter at render time, so it re-renders on a switch too.
- `SetLanguage(lang)` sets `CultureInfo.CurrentUICulture` (and the default thread UI culture), updates `IsRightToLeft` (true for `ar`), which every open window's `FlowDirection` follows through the `LocalizationRoot` binding, and raises the change notification. Open dialogs and the checkout keep their state; a switch never clears the cart.

**Language preference**
- Per user: `users.preferred_language` (`en` | `ar`, nullable; `DATABASE.md` §3.8). Null means the store default, `store.defaultUiLanguage` (business setting, `settings.manage`).
- The login screen has a language toggle. Before login the screen shows the store default; the toggle switches instantly for that screen only. After login the user's preferred language (or the store default) applies. Changing the language while logged in switches instantly and stores the preference with `ChangeOwnLanguageCommand` (`[RequiresAuthenticatedUser]`, not audited, Allowed in Restricted mode). Owners and Managers can set a user's language in user management (`UpdateUserCommand`). Logout returns to the store default.

**Numbers, dates and culture**
- `CurrentUICulture` selects resources only. **Formatting is not taken from the Windows or language culture:** money uses `CurrencySettings` (symbol, position, separators, minor units; `DATABASE.md` §11) through `MoneyFormatter` (U+2212 minus left of everything, display rounding away from zero, symbol attached or separated by a no-break space), and quantities, barcodes, SKUs, document numbers and dates are formatted by a formatting culture the app constructs.
- **Western digits (0–9) in both languages** for money, quantities, barcodes, receipt/document numbers, and dates (POS and fiscal clarity, scanner consistency). WPF digit substitution is pinned to European digits at the root (`NumberSubstitution.Substitution="European"`). `NumericInputParser` normalizes typed Arabic-Indic and Extended Arabic-Indic digits (and U+066B/U+066C separators) to Western on commit, and rejects rather than rounds input with too many decimals.
- **Gregorian calendar in both languages**, with localized month and day names; Arabic uses the **Levantine month names** (كانون الثاني، شباط …), decided for V1 with no month-name setting (U1, `DESIGN-SYSTEM.md` §13.5). The app never uses a culture's default calendar implicitly (for example the Um Al-Qura calendar of `ar-SA`).
- **Bidi isolation:** numbers, money, codes and Latin product names shown inside Arabic text are isolated as LTR runs (`FlowDirection="LeftToRight"` runs in XAML; Unicode isolates U+2066…U+2069 around arguments in formatted strings), so signs, currency symbols and digits never reorder. `DESIGN-SYSTEM.md` §13 defines which elements are isolated.
- Keyboard shortcuts are physical keys (F-keys, `Key` enum), so they work under any input language; access keys (`_Save`) are defined per language in the resources. The scanner never depends on the input language (§11.5).

**Data in any script**
- Product, customer and supplier names are a single user-entered field in any script; there are no per-language duplicates in V1 (`CLAUDE.md` §8).
- Search handles Arabic through `SearchTextNormalizer` (Domain, pure): lower-case Latin; unify alef variants (أ إ آ ٱ → ا), taa marbuta (ة → ه) and alef maqsura (ى → ي); strip tatweel (ـ) and Arabic diacritics (U+064B–U+065F, U+0670). The normalized text is stored in `search_name` and indexed with `ext.gin_trgm_ops`; search terms are normalized with the same function (`DATABASE.md` §3.1).

**Quality gates (every UI phase)**
1. **No literal XAML text:** a test scans every `.xaml` file and fails on a literal value in a text-bearing property (`Text`, `Content`, `Header`, `Title`, `ToolTip`, `Watermark`/placeholder attached properties, `AutomationProperties.Name`) unless it is a binding or `{loc:Tr …}` (a short allow-list covers glyph icons).
2. **Resource-key parity:** every key in `Strings.resx` exists in `Strings.ar.resx` and vice versa (same for `ReceiptStrings`), no value is empty, and format placeholders match.
3. **Coverage:** every `Error.Code`, every displayed enum value and every audit event type has a resource key in both languages.
4. **Layout review in both directions:** pseudo-localization (expanded strings) for truncation, and an RTL screenshot review of each screen at 100 %, 125 % and 150 % scaling in both LTR and RTL, as part of the Taste + Impeccable review **[Win]** (`ROADMAP.md` C6).

---

## 12. Configuration Strategy

| Where | What | Why |
|---|---|---|
| `%ProgramFiles%\YourPOS\appsettings.json` (read-only, shipped) | Defaults: log levels, retention, scanner thresholds, license-check interval | Versioned with the binary |
| `%ProgramData%\YourPOS\config\connection.json` (installer-written, Users read-only) | Host, port, database name (no secrets) | The installer chooses the port (`DEPLOYMENT.md` §5.3). |
| `%ProgramData%\YourPOS\config\appsettings.machine.json` (Users: Modify) | Machine overrides: the `Hardware` section (U10, below: receipt printer enabled flag, printer name, paper width 80/58 and receipt layout; cash drawer enabled flag, connection, pin, pulse timing, direct port), backup folder, backup schedule and retention, scanner thresholds, log level. Changed with `settings.device.manage` (D12). | Specific to this PC's hardware and file system. Must be available when the DB is down or being restored. |
| `%ProgramData%\YourPOS\config\db-app.cred`, `db-backup.cred`, `db-owner.cred`, `db-superuser.cred` (DPAPI-protected) | DB role passwords | Never in JSON. `SECURITY.md` §10 owns scope and ACLs (owner/superuser files are admin-only). |
| `%ProgramData%\YourPOS\license\`, `\state\`, `HKLM\SOFTWARE\YourPOS\State` | License file; anti-rollback markers | `LICENSING.md` |
| PostgreSQL `ApplicationSetting` | Store profile (name, address, phone, time zone, default UI language), currency, tax mode and default rate, receipt header/footer and receipt language (U1), inventory defaults (low-stock threshold, negative-stock policy), cashier discount limit, idle-lock timeout | Business data (`settings.manage`). It travels with backups and is audited when changed (*Settings changed*). |

**Hardware section (U10)** of `appsettings.machine.json`, shown under **Settings → Hardware** (which also holds the scanner test and sounds; it replaces the former "Settings > Devices" name). Both devices are **optional and disabled by default** on a fresh install; the go-live checklist enables and tests only what the store has (`DEPLOYMENT.md` §13):

```json
"Hardware": {
  "ReceiptPrinter": { "Enabled": false, "PrinterName": null, "PaperWidthMm": 80 },
  "CashDrawer":     { "Enabled": false, "Connection": "ThroughReceiptPrinter", "Pin": 2, "PulseOnMs": 100, "PulseOffMs": 100, "DirectPortName": null }
}
```

`Connection` ∈ `ThroughReceiptPrinter` | `Direct` (a separate drawer-trigger device, for example a USB/serial trigger exposed as a COM port; the exact adapter is chosen in Phase 13). A disabled device needs no further configuration (a null `PrinterName` or `DirectPortName` is valid while disabled). These values are machine-local: they are not stored in PostgreSQL, do not travel with business backups and are not changed by a restore.

Rules:
- Configuration binds to typed options classes (`DatabaseOptions`, `HardwareOptions` → `ReceiptPrinterOptions` and `CashDrawerOptions` (replacing the former `PrinterOptions`), `BackupOptions`, `ScannerOptions`, `LoggingOptions`, `LicenseOptions`).
- **Critical vs optional capability configuration (U15).** Configuration is split into two classes with different failure behavior:

  | Class | Sections / files | Invalid or unreadable → |
  |---|---|---|
  | **Critical** — continuing could corrupt data or weaken security | shipped `appsettings.json` (unreadable), `connection.json` (unreadable) and `Database`, `Licensing` (incl. the Release dev-stub guard), `Backup`, `Logging`, DB credentials | `ValidateOnStart` stops startup with the `Configuration` error screen that names the bad key (exit code 2). |
  | **Optional capability** — peripherals and their tuning | `Hardware` (`ReceiptPrinter`, `CashDrawer`), `Scanner`; any future optional peripheral; a syntactically unreadable `appsettings.machine.json` | **Never fails startup.** The POS starts normally, only the affected capability is disabled (`ConfigurationError`/`Unavailable`), a Warning is logged (keys only, never values) and a warning is shown; the user corrects it in Settings → Hardware and the change applies without restart. |

- **Optional hardware never fails startup (U10, U15).** `HardwareOptions` is not registered with the options system at all (no `IValidateOptions`, no `ValidateOnStart`, no `IOptions<HardwareOptions>`); `HardwareProfile` reads the `Hardware` section itself through `HardwareSettingsReader`, **one device at a time**, so a bad printer value cannot affect the drawer and vice versa. A device with `Enabled = false` or no `Enabled` key is `Disabled` whatever its other values contain (no validation, no warning); a device section given as a single value, an `Enabled` that is not `true`/`false` (`null`, `{}`, `[]`), or an object/array where a single value is expected on an enabled device is `ConfigurationError`. A failing `Changed` subscriber is logged and never reaches the configuration reload thread. An enabled device is validated by `HardwareOptionsValidator` (printer: `PrinterName` required, `PaperWidthMm` 80/58; drawer: `Connection`, `Pin` 2/5, pulse 2–510 ms, `DirectPortName` required for `Direct`); a binder type error (for example `"Pin": "two"`, `"Connection": "Serial"`, `"Enabled": "maybe"`) is treated the same way. The cross-device drawer-requires-printer rule is enforced by `UpdateMachineSettingsCommand` (`Hardware.DrawerRequiresPrinter`); a hand-edited file in that state yields the drawer state `ConfigurationError` (`DrawerRequiresPrinter`, §15). The POS core always works with both devices disabled.
- **Unreadable machine file (U15).** `appsettings.machine.json` is loaded with read errors tolerated (`SectionFilteredJsonConfigurationSource.TolerateParseErrors`): a syntax error, or a file that exists but cannot be opened (locked by an antivirus scan or editor, broken ACL), is recorded in `MachineSettingsFileStatus`, the file contributes no keys (every machine section uses its defaults), both devices report `ConfigurationError` (`SettingsFileUnreadable`) with a warning, and fixing the file recovers without restart. `Scanner` has no `ValidateOnStart`; the Phase 7 scanner listener falls back to the default thresholds with a warning instead of reading `IOptions<ScannerOptions>.Value`. `Backup` and `Logging` values in a readable machine file stay critical (validated on start); after an unreadable file they run on defaults, and Phase 14 shows the backup settings as needing attention.
- Only `UpdateMachineSettingsCommand` writes the machine file. Because Users cannot create files in `config\`, it overwrites the installer-created file in place (write, `SetLength`, `Flush(true)`) after validating the new content fully in memory (`SECURITY.md` §10). The app does not write anywhere under `%ProgramFiles%`.
- There is no `ASPNETCORE`-style environment switching on customer machines. `Development` is set only by developers' launch profiles.

**Implemented in Phase 1 (`YourPOS.Infrastructure/Configuration`):**
- **`Database` section** (critical, validated on start): `Host`, `Port`, `Database`, `Username`, `ConnectTimeoutSeconds` (5), `CommandTimeoutSeconds` (30), `MaxPoolSize` (default 8, 1–9: must stay below the `yourpos_app` `CONNECTION LIMIT 10`, `DATABASE.md` §13), `LockTimeoutSeconds` (5, below the command timeout) and `IdleInTransactionTimeoutSeconds` (60), the last two applied as session settings on every app connection (`DATABASE.md` §9). The password is never in configuration; it comes from the protected credential store through the data source's password provider.
- `AddYourPosConfiguration` clears the generic host's default sources and adds exactly the layers above, in order: shipped `appsettings.json` → `appsettings.Development.json` (Development only) → `config\connection.json` → `config\appsettings.machine.json` (reload on change). No environment-variable or command-line configuration; Desktop parses `--backup` / `--maintenance` itself.
- Each ProgramData file sets only its own sections, matching its ACL (`SECURITY.md` §10): `connection.json` only `Database`; `appsettings.machine.json` only `Hardware`, `Scanner`, `Backup`, `Logging` (`YourPosConfigurationSources.MachineFileSections`; later phases add their machine sections there). Other keys in those files are ignored, so a standard user cannot redirect the database target through the machine file.
- A value of the wrong type (for example `"Port": "abc"`) is reported like a range error (`OptionsValidationException`, `[Section:Key] …`, exit code 2), never as a generic startup failure.
- The environment is `Development` only in Debug builds with `DOTNET_ENVIRONMENT=Development`; Release builds are always `Production` and do not ship `appsettings.Development.json`, so an environment variable on a customer PC can never select the development license stub or the environment-variable credentials.
- Section names: `Database`, `Hardware` (`ReceiptPrinter`, `CashDrawer`), `Scanner`, `Backup` (`Retention`), `Logging`, `Licensing`; `Paths:DataRoot` is honoured only in Development (Linux dev default `~/.local/share/YourPOS-dev`).
- Validation messages have the form `[Section:Key] reason` and never echo values, so the configuration-error screen names the key (exit code 2).
- DB passwords: DPAPI `LocalMachine` credential files (`CredentialFileFormat`, versioned header) outside Development; in Development only, environment variables `YOURPOS_DB_PASSWORD` (and `_BACKUP_`, `_OWNER_`, `_SUPERUSER_` variants). Never JSON.

---

## 13. Error Handling

### 13.1 Result vs exceptions

- **Expected outcomes** (a business rule, validation, permission, conflict, or "not found") return `Result<T>` with an `Error`. Handlers and domain factories never throw for these. Domain methods that can fail return `Result`. Throwing is reserved for violated **programming** invariants (for example calling `Close()` on a closed session after the handler already checked), which indicate bugs.
- **Infrastructure failures** (Npgsql, IO, printer, `pg_dump`) are exceptions. They are caught **once** at the edge of the pipeline in `CorrelationBehavior`, logged with full technical detail, and translated into a categorized `Error`. They are never swallowed.

```csharp
public sealed record Error(ErrorCategory Category, string Code, string MessageKey,
                           IReadOnlyDictionary<string, string[]>? FieldErrors = null,   // field → error codes
                           IReadOnlyDictionary<string, object>? Args = null);         // format arguments (§11.6)

public enum ErrorCategory
{
    Validation, BusinessRule, NotFound, Conflict, Forbidden,          // expected
    DatabaseUnavailable, PrinterUnavailable, CashDrawerUnavailable,   // CLAUDE.md §33; device errors (U10)
    BackupFailure,
    LicenseFailure, LicenseRestricted, ConfigurationFailure,
    Unexpected
}
```

### 13.2 Translation table (in `CorrelationBehavior`)

| Source | Category |
|---|---|
| `NpgsqlException` with `IsTransient`, socket/timeout, connection refused | `DatabaseUnavailable` |
| `DbUpdateConcurrencyException` | `Conflict` ("changed by another action; reload") |
| `PostgresException` unique violation (23505) on a known constraint | `Conflict`, with a specific code (for example `Barcode.Duplicate`) |
| `PrinterException` (Infrastructure) | `PrinterUnavailable` |
| `CashDrawerException` (Infrastructure, through-printer or direct adapter) | `CashDrawerUnavailable` (U10) |
| `BackupProcessException` | `BackupFailure` |
| `OptionsValidationException` | `ConfigurationFailure` |
| anything else | `Unexpected` (logged at Error with the exception; the user sees a generic message and the correlation ID) |

### 13.3 User message mapping

`ErrorText` (static mapping, `YourPOS.Presentation.Errors`) maps `Error.Code`/`MessageKey` (plus parameters) to a `LocalizedText` that renders in the current UI language (§11.6); `IErrorPresenter`/`ErrorPresenter` (Presentation) applies the category behavior below through `IDialogService`, `IStatusMessageService` and `IDatabaseStatus`. String arguments that look like codes or ids are isolated as LTR runs. Application and Domain never produce user-facing text. Users never see exception text, SQL, or stack traces. Presentation by category:
- `Validation`: inline field errors, and focus moves to the first invalid field.
- `BusinessRule` / `Conflict` / `Forbidden` / `LicenseRestricted`: an inline banner on the screen with the next step (for example "Open a shift to start selling").
- `PrinterUnavailable`: a non-blocking warning with **Retry print**. The sale stays completed.
- `CashDrawerUnavailable` (U10): a persistent status-bar warning offering **Open drawer** (F11) or the drawer's manual key. The sale or return stays completed.
- Disabled or misconfigured devices are not failures (U10): print commands invoked while the printer is disabled return `BusinessRule` code `Hardware.PrinterDisabled`, drawer commands while the drawer is disabled return `Hardware.CashDrawerDisabled`, and `UpdateMachineSettingsCommand` returns `Validation` code `Hardware.DrawerRequiresPrinter`; none has side effects. Device failures (`PrinterUnavailable`, `CashDrawerUnavailable`) are logged at Warning with the correlation id and no secrets.
- `DatabaseUnavailable`: at startup a full-screen blocking state with Retry (auto-retry every 5 s); during use the status-bar indicator turns Danger and `DatabaseStatusMonitor` re-checks every 5 s and announces recovery. Originally specified as a full-screen blocking state with Retry. The cart is kept in memory; draft saving pauses and resumes with the connection.
- `Unexpected`: a dialog with a short explanation and the correlation ID for support.

### 13.4 Global handlers

`App` subscribes to `DispatcherUnhandledException`, `AppDomain.CurrentDomain.UnhandledException`, and `TaskScheduler.UnobservedTaskException`. Each logs at Fatal/Error with context.

- **Dispatcher exceptions** show the `Unexpected` dialog and mark the exception handled, so the app stays alive. The exception: if the same exception repeats 3 times within 10 s, the app shuts down gracefully.
- **AppDomain exceptions** flush logs, and the process exits.

Because a transaction is committed only as its last step, an unhandled exception can never leave partial financial data.

---

## 14. Logging

- **Serilog** writes compact JSON rolling files to `%ProgramData%\YourPOS\logs\yourpos-.log`. Files roll daily and at 20 MB, the last **30** files are kept, and files are buffered with flush on shutdown. In Development only, there is also a debug sink.
- **Enrichers:** timestamp (UTC), level, `SourceContext` (component), `MachineName`, `AppVersion`, `CorrelationId` (one per dispatched command or query, pushed into `LogContext` by `CorrelationBehavior`), `UserId` (not username), and `Command` (type name only).
- **Events:** each command logs start and finish at Debug, and failures at Warning (expected) or Error (unexpected), with duration. Key business events are logged at Information with identifiers only (`Sale {SaleNumber} completed, total {Total}`).
- **Redaction:**
  - Command and query payloads are **never** logged whole.
  - A Serilog destructuring policy masks any property whose name contains `Password`, `Pin`, `Secret`, `Token`, `PrivateKey`, `Credential`, or `ConnectionString`.
  - Connection strings are logged only through `NpgsqlConnectionStringBuilder` with the password removed.
  - EF Core `EnableSensitiveDataLogging` is **off** outside Development, and EF SQL logging is at Warning.
  - License file contents and anti-rollback values are never logged. Only the license ID and mode are.
- There is no remote sink and no telemetry.

---

## 15. Printing and Cash Drawer (optional hardware; interface level, detail in Phase 13)

**Both devices are optional and independently configurable (U10).** The POS core (checkout, returns, cash sessions, reports, backup) works fully with the receipt printer and the cash drawer both disabled. A missing, disconnected, disabled or failing device **never** corrupts or rolls back a committed sale, return or its number (U2).

```csharp
public enum HardwareCapabilityState { Disabled, Ready, ConfigurationError, Unavailable }   // U15
public sealed record HardwareCapability(HardwareCapabilityState State, HardwareIssue Issue); // Issue selects the warning

public interface IHardwareProfile                                 // Application port (U10, U15)
{
    HardwareCapability ReceiptPrinter { get; }
    HardwareCapability CashDrawer { get; }
    CashDrawerConnection CashDrawerConnection { get; }
    event EventHandler? Changed;                                  // settings reload or availability report; no restart
}

public interface IReceiptPrinter                                  // print and status only; no drawer method
{
    Task<Result> PrintAsync(ReceiptDocument receipt, CancellationToken ct);
    Task<Result<PrinterStatus>> GetStatusAsync(CancellationToken ct);
}

public interface ICashDrawer                                      // separate port (U10)
{
    Task<Result> OpenAsync(CancellationToken ct);
    Task<Result<CashDrawerStatus>> GetStatusAsync(CancellationToken ct);
}
```

- `IReceiptPrinter.KickDrawerAsync` no longer exists. Infrastructure provides two `ICashDrawer` adapters, selected by `CashDrawer.Connection`: **through-printer** (an ESC/POS drawer pulse with the configured pin and pulse timing over the printer transport) and **direct** (a separate drawer-trigger device on `DirectPortName`).
- **Effective state (U15, locked rule: optional peripheral failure never makes the core POS unavailable).** Optional hardware is never an application-startup dependency: nothing is initialized, probed or validated before the shell opens, and no device state can stop startup. `HardwareStateEvaluator` (pure, Application) maps per-device settings (§12) and adapter-reported availability to a capability:

  | State | When | Effect |
  |---|---|---|
  | `Disabled` | `Enabled = false` | No initialization, no warning, no attempt; F7/F11 hidden. |
  | `Ready` | Enabled, settings valid, nothing reported failing | Device actions available. |
  | `ConfigurationError` | Enabled with an invalid/missing/wrong-type setting (`InvalidSettings`), an unreadable machine file (`SettingsFileUnreadable`), or a drawer `ThroughReceiptPrinter` while the printer is disabled (`DrawerRequiresPrinter`) | That capability only is disabled; warning shown and logged; Test print/Test drawer and the fix live in Settings → Hardware. |
  | `Unavailable` | Settings valid, but the adapter reported the device not responding (`DeviceNotResponding`), or a through-printer drawer whose printer is not `Ready` (`ReceiptPrinterNotReady`) | That capability only is disabled (F11/automatic opening off, with the dependency explained); **sale completion stays available**. |

  A **direct** drawer is independent of the printer. Device adapters (Phase 13) report availability through `HardwareProfile.ReportResponding`. Only `Ready` allows device actions. The shell shows one warning per device that needs attention (`Hardware.Notice.{Device}.{Issue}` resources; placeholder banner in Phase 1, the status bar from Phase 3).

**Supported combinations**

| Receipt printer | Cash drawer | Behavior after a committed sale/return |
|---|---|---|
| Disabled | Disabled | Nothing is printed or opened. The document is complete. |
| Enabled | Disabled | commit → print. |
| Disabled | Enabled | Allowed **only** with `Connection = Direct`: commit → open drawer (cash documents). |
| Enabled | Enabled | commit → attempt print → attempt drawer (cash documents). |

**Post-commit hardware workflow.** After a committed sale or return, the Desktop `PostCommitHardwareCoordinator` dispatches, as separate commands that never share the business transaction:
1. `PrintReceiptCommand` / `PrintReturnReceiptCommand` **only if the printer is `Ready`**;
2. then `TriggerCashDrawerCommand(documentRef)` **only if the drawer is `Ready`** and the document involves till cash (a sale with a Cash payment, or a Cash refund). The drawer attempt happens **whether or not the print succeeded**, because the cashier must give change.

It never opens the drawer for card-only documents, print retries or reprints; print commands never open the drawer. `TriggerCashDrawerCommand` is `[RequiresAuthenticatedUser]` (it is part of the sale or return, whose own permission was already checked); the handler checks that the document exists, involves cash, belongs to the current open session, and has not already triggered the drawer in this process (one automatic open per document). It writes no audit row (`sale.completed` / `sale.refunded` is the record) and logs the outcome.

**Printing**
- `ReceiptDocument` is a device-independent model (header lines, item rows, totals, payments, change, footer, reprint flag, **receipt language**). Application's `ReceiptComposer` builds it from `GetReceiptQuery` (committed data) and `ReceiptSettings`. It is never built from cart state. It carries data and label **keys**, never display text (§11.6).
- `PrintReceiptCommand` / `ReprintReceiptCommand` / `PrintReturnReceiptCommand` run **after** the business transaction commits, as separate dispatches. They never share its transaction, and a failure returns `PrinterUnavailable` (warning with **Retry print**) without touching the sale. A print failure never changes or cancels the document number (U2).
- `ReprintReceiptCommand` requires `sales.receipt.reprint`, is audited (*Receipt reprinted*), and prints a "REPRINT" marker.
- **Printer disabled:** no printer configuration is required, nothing is printed, the status bar has no printer indicator, and Reprint (F7) and Retry print are hidden. Print commands invoked anyway return `Hardware.PrinterDisabled` without side effects.
- The Infrastructure adapter is chosen in Phase 13 (ESC/POS through the Windows spooler is the expected default for 80 mm and 58 mm thermal printers). It is Windows-only behind the interface.

**Receipt language and Arabic rendering (U1).** The receipt language is a store setting (`receipt.language`, `en` | `ar`), independent of the UI language of the cashier. Labels come from `ReceiptStrings` in that language; product names print as entered. An **Arabic receipt is rendered as a raster image** (WPF/GDI text layout with proper Arabic shaping and RTL, at the printer's dot width: 576 dots for 80 mm, 384 for 58 mm) and sent as ESC/POS raster graphics (`GS v 0`), instead of relying on printer code pages, which cannot shape Arabic. English receipts may use text mode or the same raster path (Phase 13 decides by measurement). Digits are Western in both languages, and money uses `CurrencySettings`. Control-character stripping (`SECURITY.md` §8) still applies before rendering.

**Cash drawer (U5, U10, U11).**
- **Drawer disabled:** no drawer configuration is required, nothing is opened, and **Open drawer (F11) is hidden** from the More menu and shortcut hints; the key is inert. `OpenDrawerCommand` / `TriggerCashDrawerCommand` return `Hardware.CashDrawerDisabled`. **Drawer `ConfigurationError` or `Unavailable` (U15):** F11 and automatic opening are disabled; Open drawer is visible but disabled with the reason (invalid configuration, printer dependency, or not responding).
- **Manual open (`OpenDrawerCommand { ReasonCode, Note? }`, "No sale", F11, U11):** permission `cash.drawer.open` (Owner, Manager; Cashier via manager override). `ReasonCode` ∈ `GIVE_CHANGE` ("Give change"), `CASH_CHECK` ("Check or count cash"), `CORRECTION` ("Correct a payment mistake"), `OTHER` ("Other"), localized through `DrawerReason.<CODE>` resource keys; `Note` is optional (0–200 characters) and **required (3–200) for `OTHER`**. `HARDWARE_TEST` is system-only (Test drawer) and never offered in the dialog. Audited `cash_drawer.opened` `{reasonCode, note?, sessionId?, outcome, approverId?}`. Allowed in Restricted/Invalid mode **only while the drawer is Enabled**, because the drawer must be counted to close a shift (`LICENSING.md` §6.2).
- **Failure:** a drawer failure returns `CashDrawerUnavailable` (§13) with a persistent status-bar warning offering Open drawer (F11) or the drawer's manual key. It never affects a sale, a return, its number or a session.

**Diagnostics (U10).** Settings → Hardware offers `TestPrintCommand` and `TestCashDrawerCommand` (`settings.device.manage`, Allowed in Restricted/Invalid), each enabled only when its device is Enabled. Test drawer is audited as `cash_drawer.opened` with reason code `HARDWARE_TEST`; Test print is not audited.

**Cash rounding (U5).** None in V1. `ICashRoundingPolicy` / `NoCashRounding` (§4.3) is the only extension point; totals and change are never rounded silently.

## 16. Backup and Licensing Boundaries

**Backup** (`BACKUP-RESTORE.md` owns the design):
- Application defines `IBackupService` (create, validate, restore, list). Infrastructure runs `pg_dump`/`pg_restore` as child processes with credentials passed through the environment, never on the command line. The app never copies live PostgreSQL data files.
- The scheduled backup runs from a **Windows Task Scheduler** task registered by the installer (D15), which starts the same executable headless (`YourPOS.exe --backup scheduled`), so backups happen even when the app is closed. It dispatches `CreateBackupCommand` under `SystemPrincipal` (§9.2, R5), reads `db-backup.cred` for `pg_dump` and `db-app.cred` to insert its audit row. App-triggered backups use the same engine: manual backups run as the logged-in user (`backup.create`); the automatic session-close backup runs under `SystemPrincipal`, so a Cashier who closes a session still gets the backup. See `BACKUP-RESTORE.md` §3.
- **Restore** is a maintenance operation (D14):
  1. The unelevated app checks `backup.restore`, performs step-up re-authentication, and the ViewModel confirms with a typed confirmation. `RestoreBackupCommand` is blocked in Restricted/Invalid license modes (D7).
  2. The dispatcher enters maintenance mode: new commands are rejected and the connection pools are cleared.
  3. The app relaunches the same signed executable elevated via UAC (`YourPOS.exe --maintenance restore <file>`). The elevated process re-authenticates the Owner itself and runs the restore as `yourpos_owner`. There is no separate restore tool.
  4. An audit event `backup.restored` is written into the restored database.
  5. The app restarts and forces a license re-evaluation.

  Restore never reads or writes `%ProgramData%\YourPOS\license` or `\state`; license anti-rollback state is outside PostgreSQL and is never touched by a restore.

**Licensing** (`LICENSING.md` owns the design):
- `YourPOS.Licensing` does all verification and references no other YourPOS project (D4). The rest of the app sees only `ILicenseState` and the license use cases (§3.12), implemented by the Infrastructure adapter.
- The only effect licensing has on business behavior is `LicensePolicyBehavior` combined with `RestrictedModePolicy`. No business code contains `if (licensed)` checks.
- `LicenseInformation` in the DB is a display copy. It is never read for decisions.

---

## 17. Future Multi-Terminal Readiness

**Deliberately preserved in V1:**
- UUIDv7 keys generated in the application, so no ID coordination is needed.
- Document numbers come from row-locked `document_counters` rows (U2): gapless (except restore-retired ranges, U2-R) and correct across connections, with the lock held only from allocation to commit (§8).
- The checkout draft is keyed by `terminal_id` (`'main'` in V1), so each future terminal gets its own draft.
- Row locks (`FOR UPDATE`) in a fixed lock order, plus optimistic `xmin`, so everything is correct under concurrent writers today.
- `CompleteSale` is server-authoritative: prices and totals are recomputed in the transaction and the client total is only compared.
- No in-process cache of mutable **business** data (stock, prices, sessions). Only settings are cached, with invalidation noted as a multi-terminal item.
- The cash session is scoped to the drawer. A future terminal would add a `TerminalId` and change the "one open session" index to "one open session per terminal".
- Business logic never assumes `localhost`. The connection target comes from config.

**Deliberately NOT built:** terminal registration, a `TerminalId` column on business tables (only `checkout_drafts` is keyed by terminal), LAN or `pg_hba` configuration, cross-process cache invalidation, a per-terminal license count beyond `Allowed Checkout Count = 1`, and sync.

---

## 18. Architecture Decisions (ADR summary)

| # | Decision | Rationale | Consequences |
|---|---|---|---|
| ADR-001 | Layered/clean architecture: 5 projects, strict references (§2.2) | `CLAUDE.md` §5; testability without WPF or a DB | Architecture tests required; some mapping code between layers |
| ADR-002 | .NET 10 LTS; net10.0 for all non-UI projects | LTS support window; lets Linux dev machines build and test everything except the UI | Windows-only adapters need `SupportedOSPlatform` and interfaces; UI verified on Windows only |
| ADR-003 | UUIDv7 keys generated in the application; document numbers from a transactionally locked counter row per kind (`document_counters`, `UPDATE … RETURNING`), allocated inside the business transaction and locked last (U2; supersedes the earlier "bigint sequences, gaps accepted" decision of D16) | Multi-terminal-ready, index-friendly, idempotent submit; owner requires strictly sequential, never-reused invoice numbers, which sequences cannot give because `nextval()` is not rolled back | Gapless and never reused; completing documents of one kind serialize on the counter row for the few milliseconds between allocation and commit; a restore of an older backup never rolls the counters back: each carries forward to `GREATEST(restored, replaced)` and the skipped range is recorded in `document_number_retirements` (U2-R, `BACKUP-RESTORE.md` §6) |
| ADR-004 | Pessimistic row locks for stock and the cash session, an advisory lock per sale for returns; `xmin` optimistic tokens elsewhere (D2) | Financial correctness under future concurrency; no lost updates; the app role cannot `FOR UPDATE` insert-only tables | Must follow the lock order (§8) |
| ADR-005 | In-house dispatcher and pipeline instead of MediatR | MediatR has been commercial since 2025; the need is small (about 150 LOC) | Owned code; covered by Application tests |
| ADR-006 | `Result<T>` for expected failures, exceptions for infrastructure faults, translated once | Predictable UI mapping; no exception-driven control flow | Handlers return `Result` consistently |
| ADR-007 | One active cart, mirrored to a single crash-recovery draft row (`checkout_drafts`) that is not a sale; `CompleteSale` recomputes from the DB, compares `ExpectedTotal`, and deletes the draft in the same transaction (U4; supersedes "no persisted cart") | A crash must not lose a half-rung sale, while a draft must never carry financial effect or a number | No parked sales in V1; drafts store no prices or payments as truth and are re-priced on restore; a draft belongs to its creator and another user's draft can only be voided by `sales.draft.void` (Manager/Owner or manager override, audited `cart.voided`, U13); cancelling a non-empty cart is audited `cart.cancelled` (U12); restore empties drafts |
| ADR-008 | No domain events in V1 | Explicit, ordered handler steps inside one transaction are easier to verify | Handlers orchestrate cross-aggregate effects |
| ADR-009 | Payments/returns are the source of truth for till cash; `CashMovement` holds only non-sale drawer effects (`CashIn`, `CashOut`, `ExpensePayout`, `ExpenseVoid`); expected cash is computed and snapshotted at close (D1) | No duplicated cash facts; simple reconciliation; no running-total drift | The expected-cash query reads three sources (`DATABASE.md` §8) |
| ADR-010 | Negative stock governed by `inventory.allow_negative_stock` (default true, warning shown) for `SALE` only; `ADJUSTMENT`/`DAMAGE` never below zero (D3) | Checkout must never be blocked by a counting error | No DB `≥ 0` check; low-stock report shows negatives |
| ADR-011 | Product cost = **moving weighted-average cost** (`products.average_cost`, 4 dp, away-from-zero), folded in on each positive costed posting under the inventory row lock; reset to the incoming cost when stock is ≤ 0; restocked returns come back at the original sale-line cost; `SaleItem` snapshots the average at sale time; every movement stores its cost basis (U7; supersedes "last purchase cost") | Owner's chosen method; smooths price changes; profit uses the cost at time of sale | Average cost is system-maintained; the only manual change is the audited Owner-only `CorrectAverageCostCommand` (U14, `product.cost_corrected`), which never rewrites historical sale-line or movement cost; every posting-driven change is audited as `product.cost_changed`; gross profit remains labeled an estimate when stock went negative |
| ADR-012 | Sale-level discount allocated to lines (largest remainder) | Exact per-line tax and return refunds | Allocation logic needs thorough tests |
| ADR-013 | `YourPOS.Licensing` is standalone (references no YourPOS project); the adapter lives in Infrastructure; the gate lives only in the pipeline (D4) | Reuse by LicenseManager; Domain stays clean; one enforcement point | License screens go through Application like everything else |
| ADR-014 | No EF execution-strategy retries on commands; the app never auto-migrates | Retrying a partial financial transaction is unsafe; schema changes are an explicit deployment step | The user sees "database unavailable, retry"; the installer or the elevated maintenance mode runs migrations |
| ADR-017 | Elevated maintenance mode of the same executable (`--maintenance` with verbs `restore`, `verify-backup`, `drop-previous-db`, `upgrade-db`, `rotate-credentials`, `reset-owner`, `remove-data`) for operations that need `yourpos_owner`/`postgres` (D14) | Keeps owner/superuser credentials admin-only; no extra tool to sign and ship | Restore and in-app DB upgrade need a Windows admin password (UAC) |
| ADR-015 | One DI scope and one `DbContext` per dispatched call | Short-lived contexts; no stale tracking in a long-running desktop process | ViewModels hold DTOs, never entities |
| ADR-016 | Keyboard-wedge scanners with focus-first plus burst detection | Works with commodity scanners and no drivers | Thresholds must be tuned on real hardware (Phase 7, Windows) |
| ADR-018 | English + Arabic in V1 (U1): `.resx` resources in Desktop, codes-not-text from Application/Domain, a binding-based `{loc:Tr}` markup extension over `ILocalizationService` for live switching, `FlowDirection` per language, per-user preference with a store default, Western digits and the Gregorian calendar in both languages, a separate receipt language with raster rendering for Arabic | Owner requirement; localization retrofitted later is expensive and error-prone; codes keep the core testable and language-free | Every UI phase ships both languages and passes the literal-text, key-parity and LTR/RTL review gates (§11.6); receipt printing needs a raster path (Phase 13) |
| ADR-019 | Receipt printer and cash drawer are **optional, independently configurable** devices (U10; amends U5): separate `IReceiptPrinter` and `ICashDrawer` ports behind `IHardwareProfile`; the drawer connects through the printer (ESC/POS pulse) or directly; after a committed cash sale or cash refund the Desktop `PostCommitHardwareCoordinator` prints if the printer is enabled, then opens the drawer if it is enabled, even when the print fails; manual opening via `OpenDrawerCommand` with predefined reason codes (`cash.drawer.open`, audited, U11); no cash rounding, only the `ICashRoundingPolicy` extension point (U5) | Not every store has a printer or a drawer; the POS core must never depend on hardware; the cashier must give change even without a receipt; manual openings must be accountable | Both default to disabled; a drawer through the printer requires the printer (else `ConfigurationError`, never a startup failure; U15: optional hardware is never a startup dependency, states `Disabled`/`Ready`/`ConfigurationError`/`Unavailable`); device failures surface as `PrinterUnavailable` / `CashDrawerUnavailable` and never touch committed documents; an unreachable drawer falls back to the drawer's manual key |

---

## 19. Open Questions / Objections for Project Lead

1. **Receipt number gaps.** **Decided by the owner (U2):** strictly sequential, gapless, never reused; row-locked counter (`document_counters`) allocated inside the transaction (§8.1, ADR-003). After a restore of an older backup, never reuse beats gapless: the skipped range is retired and recorded (U2-R). This supersedes the D16 "gaps accepted" default.
2. **Returns without an original sale.** **Decided by the owner (U3):** not allowed in V1; returns require the original sale.
3. **Expense corrections.** **Resolved (D9):** `VoidExpenseCommand` with permission `expenses.void` (Owner, Manager), one void per expense, `ExpenseVoid` cash movement when drawer-paid (§3.7, §8.5).
4. **Cash (coin) rounding.** **Decided by the owner (U5):** none in V1; `ICashRoundingPolicy`/`NoCashRounding` extension point only (§4.3).
5. **Cash drawer kick.** **Decided by the owner (U5), amended by U10/U11:** printer and drawer are optional and independently configurable (both disabled by default); the drawer opens through the receipt printer or a direct trigger device after cash documents, Phase 13 (§15); `OpenDrawerCommand` with `cash.drawer.open` and predefined reason codes (`OTHER` requires a note).
6. **Test project addition.** **Resolved (D4):** `tests/YourPOS.Licensing.Tests` agreed.
7. **Anonymous license installation.** **Resolved (D5, R11):** split into `InstallInitialLicenseCommand` (`[AllowAnonymous]`, handler verifies zero users under the setup advisory lock) and `InstallLicenseCommand` (`license.manage` + step-up). The anonymous license operations are `InstallInitialLicenseCommand`, `GetLicenseStatusQuery` and `GetDeviceRequestCodeQuery`.
8. **Currency change lock.** **Resolved (D16):** locked after the first transaction.
9. **Languages.** **Decided by the owner (U1):** English and Arabic in V1 (§11.6, ADR-018).
10. **Crash recovery of the cart.** **Decided by the owner (U4):** single crash-recovery draft, no parking (§11.4, ADR-007).
11. **Cost method.** **Decided by the owner (U7):** moving weighted average (§3.2, ADR-011).
12. **Receipt labels outside Desktop (U1 implementation ruling, for Project Lead review).** Receipt labels live in an Infrastructure resource set (`ReceiptStrings`) next to the receipt renderer rather than in Desktop, because the receipt is device output in the store's receipt language and is rendered by Infrastructure; the parity test covers both resource sets.
13. **Manual average-cost correction.** **Resolved by the owner (U14):** `CorrectAverageCostCommand` (`inventory.cost.correct`, Owner only, step-up, reason required, audited `product.cost_corrected`), no stock movement, no rewrite of historical sale-line or movement cost (§3.2, ADR-011).
