# YourPOS — Implementation Roadmap

| | |
|---|---|
| Owner | POS Project Lead (maintained by the Architecture Agent) |
| Governing spec | `CLAUDE.md` §6–§28, §44 |
| Architecture | `docs/ARCHITECTURE.md` |

Update this file whenever a phase changes status. A phase is **Done** only when every exit criterion is met and the phase is committed (`CLAUDE.md` §6).

Status values: `Not started` · `In progress` · `In review` · `Done` · `Blocked`.

---

## Development environment reality

- **The development machine runs Linux.** All projects build on Linux. `YourPOS.Desktop` and `YourPOS.LicenseManager` (net10.0-windows, WPF) compile using `<EnableWindowsTargeting>true</EnableWindowsTargeting>`, but they **cannot be run** on Linux.
- **Runs on Linux:** Domain, Application, Infrastructure, and Licensing unit tests (Windows-only adapters are replaced by fakes), plus the PostgreSQL integration tests. The integration tests use Testcontainers/Docker, which is **dev/test only** and never needed on customer machines.
- **Needs a Windows machine:** running the WPF UI, the Taste + Impeccable review of *implemented* screens (screenshots), keyboard-wedge scanner tuning, receipt printing, DPAPI and device-fingerprint behavior, `pg_dump`/`pg_restore` against a native Windows PostgreSQL service, and installer tests.
- In the phases below, any exit criterion that needs Windows is marked **[Win]**. A phase with [Win] criteria can reach `In review` on Linux, but it becomes `Done` only after the [Win] items are verified on Windows, or are explicitly deferred by the Project Lead with a tracked item in the phase notes.

## Exit criteria common to every implementation phase (1–18)

These apply to every phase in addition to the phase's own criteria:

- **C1.** `dotnet build YourPOS.sln -warnaserror` succeeds with no errors.
- **C2.** All existing tests pass: unit tests plus the integration tests relevant to the phase.
- **C3.** The architecture review passes: dependency rules and architecture tests (ARCHITECTURE §2.3) are green, and nothing violates ARCHITECTURE.md.
- **C4.** The code-quality review is done, and its findings are fixed or tracked.
- **C5.** A security review is done where applicable (auth, data, secrets, files, licensing).
- **C6.** For UI phases: Taste + Impeccable review is complete **in both LTR (English) and RTL (Arabic)**, at 100 %, 125 % and 150 % scaling, the §43 UI completion standard is met, and the fixes are applied **[Win]**. Localization is part of done (U1, ARCHITECTURE §11.6): every new string exists in both `Strings.resx` and `Strings.ar.resx` (and `ReceiptStrings` for receipt text), the no-literal-XAML-text, resource-key parity and code/enum coverage tests are green, and numbers, money and codes render with Western digits as isolated LTR runs in RTL layouts.
- **C7.** Affected docs are updated in the same phase.
- **C8.** The phase is committed in a coherent state.

---

## Phase overview

| Phase | Name | Primary agent | Depends on | Status |
|---|---|---|---|---|
| 0 | Planning and Architecture | Architecture Agent | — | **Done** (owner decisions U1–U14 applied, 2026-09-30) |
| 1 | Solution Foundation | Foundation Agent | 0 | **In review** (all Linux criteria met; [Win] items pending) |
| 2 | PostgreSQL and Persistence | Database Agent | 1 | **In progress** (started 2026-10-01; Phase 1 Windows gate does not block it) |
| 3 | Design System and Application Shell | UI Foundation Agent | 1 (2 for DB-state shell) | Not started |
| 4 | Authentication, Users, Permissions | Identity Agent | 2, 3 | Not started |
| 5 | Products, Categories, Inventory | Inventory Agent | 4 | **Complete on Linux** (2026-10-11; [Win] visual review pending) |
| 6 | Suppliers and Purchases | Purchasing Agent | 5 | Not started |
| 7 | POS Checkout | Checkout Agent | 5, 8 (cash-session domain) | Not started |
| 8 | Cash Register and Shifts | Cash Management Agent | 4 | Not started |
| 9 | Customers | Customer Agent | 7 | Not started |
| 10 | Returns and Refunds | Returns Agent | 7, 8 | Not started |
| 11 | Expenses | Expense Agent | 8 | Not started |
| 12 | Reports and Dashboard | Reporting Agent | 6, 7, 8, 10, 11 | Not started |
| 13 | Receipt Printing | Printing Agent | 7, 10 | Not started |
| 14 | Backup and Restore | Backup Agent | 2, 4 | Not started |
| 15 | Offline Licensing | Licensing Agent | 1, 4 | Not started |
| 16 | Settings | Settings Agent | 4 (extends as others land) | Not started |
| 17 | Audit Logging | Audit Agent | 4–16 | Not started |
| 18 | Installer and Deployment | Deployment Agent | 2, 14, 15 | Not started |
| FQ | Final Quality | Final Quality Agent | all | Not started |

**Ordering note on Phases 7 and 8 (D16: Phase 8 before or with Phase 7).** Every sale requires an open `CashSession` (ARCHITECTURE §3.9). The Phase 8 **cash-session domain and commands** (`OpenCashSession`, `CloseCashSession`, `RecordCashMovement`, expected-cash computation per D1) must therefore be built **before or together with** Phase 7; Phase 7 cannot reach Done without them. In practice this means running Phase 8 before Phase 7, or running 8's domain slice in parallel. They touch disjoint modules (Cash vs Sales), so parallel work is allowed under `CLAUDE.md` §45.

**Cross-cutting foundations are built early and filled in later:**
- The audit trail port and `AuditLog` persistence arrive in Phase 2/4. Every phase writes its own audit events. Phase 17 adds the audit viewer, security-event coverage review, and integrity checks.
- `ILicenseState` and the license gate arrive in Phase 1 with `DevelopmentLicenseState` (Development environment only). Phase 15 replaces it with the real adapter.
- Store settings needed early (currency, tax, inventory defaults incl. `inventory.allow_negative_stock`) are seeded in Phase 2 and consumed from Phase 5 onward. Phase 16 builds the settings UI.
- **Settings split (D12):** business settings in the DB are changed with `settings.manage` (Owner, step-up); machine-local settings (the optional receipt printer and cash drawer under Settings → Hardware, U10; receipt layout, scanner timing, backup folder/schedule) in `appsettings.machine.json` with `settings.device.manage` (Owner, Manager). Phases 13 (printer and drawer) and 14 (backup) add their device-settings screens under `settings.device.manage`; Phase 16 unifies them.

---

## Phase 0 — Planning and Architecture

- **Primary:** Architecture Agent. **Subagents:** Requirements Analysis, Domain Modeling, Security Architecture, Licensing Architecture, Design-System.
- **Deliverables:** `docs/ARCHITECTURE.md`, `docs/DATABASE.md`, `docs/LICENSING.md`, `docs/SECURITY.md`, `docs/DESIGN-SYSTEM.md` (Taste + Impeccable direction), `docs/BACKUP-RESTORE.md`, `docs/DEPLOYMENT.md` (initial), `docs/ROADMAP.md`, `README.md`.
- **Exit criteria:**
  - All docs are consistent with the Phase 0 baseline as amended by the Phase 0 decisions D1–D17, the Phase 0 review fixes R1–R22 and the owner decisions U1–U14 (entity names, permission codes, license modes, paths, transaction boundaries). See *Phase 0 decision log* and *Owner decisions* below.
  - The Project Lead cross-review is done, with no contradictions between docs.
  - Every "Open Questions / Objections" item is resolved or explicitly deferred with an owner (owner-level items are listed under *Open product questions* below).
  - The design direction was produced with Taste and audited with Impeccable.
  - The docs are committed.
- **Status:** Done. Review fixes R1–R22 applied; the owner answered Q1–Q9 on 2026-09-30 (U1–U9) and finalized the V1 decisions U10–U14 the same day (optional hardware, drawer reasons, audited cart cancel, draft ownership, cost correction); the docs were updated and cross-checked accordingly.

## Phase 1 — Solution Foundation

- **Primary:** Foundation Agent. **Subagents:** Solution Structure, Dependency Injection, Configuration, Logging, Error Handling, Test Foundation.
- **Deliverables:**
  - Solution with all projects (ARCHITECTURE §2.1) and the exact references allowed by §2.2.
  - `Directory.Build.props` (nullable, analyzers, warnings as errors, `EnableWindowsTargeting`, CA1416 as error), `.editorconfig`.
  - Generic host, DI composition root, typed options with `ValidateOnStart`, and the Serilog setup with redaction (§14). Options include `HardwareOptions` (receipt printer and cash drawer **disabled by default**, U10) with the drawer-requires-printer rule evaluated as an effective state, never as a startup failure. *Amended by U15:* hardware configuration is optional-capability configuration, never validated on start; per-device states `Disabled`/`Ready`/`ConfigurationError`/`Unavailable`.
  - Dispatcher and pipeline behaviors (Correlation, Validation, Authorization, LicensePolicy, Transaction) with `Result`/`Error`, plus `IClock`, `ICurrentUser`, `ILicenseState` (dev stub), and `RestrictedModePolicy`.
  - WPF global exception handlers and an empty shell window.
  - **Localization infrastructure (U1, ARCHITECTURE §11.6):** `ILocalizationService`, the binding-based `{loc:Tr Key}` markup extension, `Strings.resx` (en) and `Strings.ar.resx`, `LocalizedText` for ViewModel messages, runtime switching of `CurrentUICulture` and window `FlowDirection`, the app-built formatting culture (Western digits, Gregorian calendar, `NumberSubstitution` pinned to European), and `Error` codes with `Args` (no display text from Application/Domain).
  - Test projects (including `tests/YourPOS.Licensing.Tests`, D4) and architecture tests, including the `YourPOS.Licensing` no-YourPOS-reference rule.
- **Exit criteria:**
  - C1–C4, C7, C8.
  - Architecture tests enforce the layer rules.
  - Pipeline unit tests cover the behavior order, forbidden, license-restricted, validation, and exception-to-category translation.
  - Pipeline test for `[CommitsOnFailure]` (R4): a failing `LoginCommand`/`UnlockSessionCommand`/`RequestOverrideCommand`/`RecoverOwnerPasswordCommand` returns a failure `Result` **and** its counter update plus failure audit row are committed.
  - Pipeline test for `SystemPrincipal` (R5): admitted only for `[SystemOperation]` commands, `Forbidden` for every other command, never constructible from the UI layer.
  - Architecture test: every command is classified in `RestrictedModePolicy` and the set equals `LICENSING.md` §6.2 (R9); grant-path rule for `RequestOverrideCommand` (R1).
  - A log redaction test proves passwords and connection strings are masked.
  - Localization gates are in place and green: no literal user-facing text in XAML, en/ar resource-key and placeholder parity, and every `Error.Code` has a resource key in both languages.
  - The empty shell launches **[Win]** and switches between English/LTR and Arabic/RTL at runtime without a restart **[Win]**.

- **Status:** In review (2026-09-30). C1–C4, C7 met on Linux: `dotnet build YourPOS.sln -warnaserror` clean; 233 tests green (architecture, R9/R1 policy table, R4, R5, pipeline, redaction, localization gates, PostgreSQL 17 Testcontainers smoke test). **U15 follow-up (2026-09-30):** optional hardware isolated from startup (per-device capability states, tolerant machine file incl. locked/unopenable files, shape checks, shell warnings, host-start regression tests for malformed printer/drawer configuration; independent review findings fixed); 270 tests green. Open owner confirmation: `Logging` values in the machine file are classified **critical** (an invalid log level still stops startup with the configuration screen); reclassify as optional if preferred. Stays **In review** until the Windows validation gate below passes; this gate does not block Phase 2.
- **Windows validation gate (must pass before the application can be considered production-ready; NOT verified on Linux):**
  - [ ] Launch the WPF shell on Windows.
  - [ ] English ⇄ Arabic runtime switching without restart.
  - [ ] RTL layout (window `FlowDirection`, mirrored placeholder shell, LRI/PDI isolation honoured by WPF).
  - [ ] Western 0–9 digits under Arabic.
  - [ ] Arabic font rendering.
  - [ ] Error screens: configuration-error window (exit 2), Unexpected dialog (exit 3; shutdown after 3 repeats in 10 s).
  - [ ] Hardware warning banner (U15): shell starts with a malformed `Hardware` section / invalid drawer pin and shows the warning in English and Arabic.
  - [ ] DPAPI / encrypted credential files (`db-*.cred`).
  - [ ] Relevant Windows filesystem/ACL behavior (`%ProgramData%\YourPOS\config`, machine-file overwrite in place).
- **Phase notes / tracked items:**
  - [Win] See the Windows validation gate above.
  - Native Lebanese-retail review of all Arabic resource strings, including the U15 `Hardware.Notice.*` warnings — an outstanding **Phase 3 sign-off requirement** (DESIGN-SYSTEM §13.10).
  - Phase 3: show the correlation id in the Unexpected dialog; LTR-isolate code arguments in RTL; fallback log sink for failures before the host is built (or Phase 18).
  - Phase 4: `[RequiresStepUp]` per action (SECURITY §6.5) with its error code; bind override grants to a context/grant id; consider consuming a grant only after the license gate passes.
  - Phase 7: the scanner listener reads `Scanner` tuning without throwing (defaults + warning on invalid values; U15); Phase 14: `Backup` consumers read hot-reloaded values without `IOptionsMonitor.CurrentValue` throwing, and show backup settings as needing attention after an unreadable machine file.
  - Phase 3: move the U15 hardware warnings from the placeholder banner into the designed status bar (Taste + Impeccable), with the Settings → Hardware link per `settings.device.manage`.
  - Phase 13: device adapters call `HardwareProfile.ReportResponding`; Test print / Test drawer are available in `ConfigurationError` to support repair (U15), Settings → Hardware shows the failing keys.
  - *Resolved by U15:* the former owner call "out-of-range `Hardware` values still fail startup" is reversed — no hardware value can fail startup.
  - Phase 15: localize the LicenseManager placeholder title; replace the signing-API heuristic test with an IL call-site scan.

## Phase 2 — PostgreSQL and Persistence

- **Primary:** Database Agent. **Subagents:** PostgreSQL Schema, EF Core, Migration, Database Constraints, Integration Testing, Backup Strategy.
- **Deliverables:**
  - `PosDbContext`, Fluent mappings for all baseline entities (per `DATABASE.md`), and the initial migration.
  - Constraints and indexes; schema `ext` with `pg_trgm` and schema-qualified `ext.gin_trgm_ops` indexes on the `search_name` columns (R2, U1); `stock_movements.seq` identity column (R13); `stock_movements.unit_cost` (U7).
  - `document_counters`, seeded with `SALE`/`RETURN`/`PURCHASE`, replacing the document-number sequences (U2, DATABASE §6); `checkout_drafts` (U4); `users.preferred_language`; `products.average_cost`; `search_name` on products, customers and suppliers, maintained by the Domain `SearchTextNormalizer` (U1, DATABASE §3.1).
  - The canonical `grants.sql` and `routines.sql` artifacts (`DATABASE.md` §13.1–13.2, R7/R14), run after every migration in the dev bootstrap and the Testcontainers fixture.
  - Repositories, `IUnitOfWork` (incl. `BeginTransactionAsync`; replaces the planned `ITransactionScopeFactory`), `IDocumentNumberAllocator` (counter `UPDATE … RETURNING`, locked last), and `ICheckoutDraftStore`.
  - The `IAuditTrail` persistence.
  - Seed data: permissions (the canonical list in `SECURITY.md` §7.2, including `expenses.void`, `settings.device.manage`, `inventory.reconcile`, `cash.drawer.open`, `sales.draft.void` (U13) and `inventory.cost.correct` (U14)), roles, default settings (including `store.defaultUiLanguage` and `receipt.language`), and the three document counters.
  - DB roles `yourpos_owner`, `yourpos_app`, `yourpos_backup` in the dev bootstrap (D8); privileges plus the three state-dependent triggers only (D10).
  - DB health check and pending-migration check.
  - The dev database workflow: Docker compose file for **development only**, plus Testcontainers fixture.
- **Exit criteria:**
  - C1–C5, C7, C8.
  - Integration tests (Linux, Docker) cover: migrations apply on an empty DB, constraints reject invalid data, `xmin` conflicts are detected, `FOR UPDATE` locking and the D2 lock order work, the CI grant-matrix test passes over migrations + `grants.sql` (D10, R7), default privileges are `SELECT`-only (R6), `pg_trgm` lives in `ext` and search uses the trigram indexes (R2), and a rollback leaves no rows **and consumes no document number** (U2). Counter tests: concurrent allocations get consecutive numbers, the counter row is locked last (no deadlock with the D2 order), and the document-number reconciliation check passes. The grant matrix covers `document_counters` (column-level `UPDATE (next_number)` only) and `checkout_drafts` (full DML). `SearchTextNormalizer` unit tests cover the Arabic rules (alef variants, taa marbuta, alef maqsura, tatweel, diacritics) and Latin case folding.
  - `DATABASE.md` matches the migration.
- **Status:** Complete on Linux (2026-10-05). `dotnet build YourPOS.sln -warnaserror` clean; 750 tests green, 0 skipped (133 PostgreSQL 17 integration tests via Testcontainers, run as `yourpos_app` against migrated template clones). Work packages WP1 Domain, WP2 SQL artifacts and dev tooling, WP3 EF Core mapping and ports, WP4 `InitialSchema` migration and seed, WP5 integration tests. Three independent reviews (schema/migrations; transactions/concurrency; architecture/security/quality) found no blockers; 3 majors (non-proving lock-order test, stale tracked entities under `FOR UPDATE`, disaster-restore numbering) and the reasonable minors were fixed with regression tests and re-reviewed (the lock-order test was mutation-checked: it fails without `ORDER BY`). Disaster-restore numbering, DB collation and customer phone lookup were resolved by owner rulings P2-1…P2-3 (below; 2026-10-05, P2-1 total-machine-loss follow-up 2026-10-06); the P2-2/P2-3 schema changes and the `DISASTER_RECOVERY` retirement reason are in `InitialSchema`. After the rulings: `-warnaserror` build clean, 797 tests green, 0 skipped, EF model matches the migration. **Unverified until tested on Windows (Linux results do not count):** PostgreSQL database creation with the selected UTF-8 Windows locale; Arabic trigram search against PostgreSQL on Windows; installer locale behaviour; WPF shell launch; Arabic/English runtime switching; RTL layout; Western digits in the Arabic UI; Arabic font rendering; Windows error screens; DPAPI credential/protected-state behaviour; Windows ACL/filesystem behaviour; native PostgreSQL 17 service and `bootstrap-dev-db.ps1` (Phase 1 Windows gate).

## Phase 3 — Design System and Application Shell

- **Primary:** UI Foundation Agent. **Mandatory skills:** Taste, Impeccable. **Subagents:** Visual Direction, Navigation, WPF Component, Accessibility, Design QA.
- **Deliverables:**
  - WPF resource dictionaries (tokens, typography, spacing, controls: buttons, inputs, tables, dialogs, badges, alerts).
  - The shell (nav rail, status bar, content region), `INavigationService`, `IDialogService`, and `IErrorPresenter`/`ErrorText`.
  - Loading, empty, and error state templates.
  - The DB-unavailable screen and the splash/startup sequence.
  - Mirrored (RTL) shell layout and the in-shell language switch; direction-aware icons (DESIGN-SYSTEM §13).
- **Exit criteria:**
  - C1–C4, C6–C8.
  - `DESIGN-SYSTEM.md` is updated to match the implemented resources.
  - No per-screen ad-hoc styles.
  - Keyboard focus visuals are verified **[Win]**.

- **Status (2026-10-10): In review.** Implemented and tested structurally on Linux, NOT visually verified. Presentation project split (P3-D1..D8: localization, formatting, errors, navigation, dialogs, status, shell, startup, gallery), design system resources and 24 control templates, Noto Sans Arabic UI bundled with OFL, Desktop views (shell, Register header, startup screens, dialog host, component gallery in Debug, restyled error notice), anonymous startup queries, automated design gates. Deferred with reasons: fallback log sink before host build (Phase 18), Interface size setting (Phase 16, the root scale hook is in place), Register F1 entries (Phase 7).
- **[Win] backlog (requires Windows visual validation):** screenshot review of the component gallery at 100/125/150 % in EN and AR (LTR/RTL); XAML load at run time (StaticResource order, template bindings, popups); focus rings and focus order, F6 region cycling, dialog focus trap and restore; context-menu and combo popup placement and `Language` in RTL; Arabic line heights and clipping (28 DIP status bar, rail with long labels); Narrator announcements (status live region, dialog title); high-contrast brush swap; client-area animation off; input-language chip; Noto font resolution through the composite font; DPI scaling of 1 px lines; scan-box focus is Phase 7.

## Phase 4 — Authentication, Users, and Permissions

- **Primary:** Identity Agent. **Subagents:** User Domain, Password Security, Authorization, Login UI, Audit.
- **Deliverables:**
  - The Identity module commands and queries (ARCHITECTURE §3.8), including first-run Owner creation, login and logout, and the session/idle lock per `SECURITY.md`.
  - User and role management screens, including a user's preferred language.
  - The login-screen language toggle, `ChangeOwnLanguageCommand`, and applying `users.preferred_language` (or the store default) after login (U1).
  - Audit events: User logged in, User created, User disabled.
- **Exit criteria:**
  - C1–C8.
  - Unit tests cover permission checks, the last-Owner protection, and password hashing and verification.
  - Integration tests show a forbidden command is rejected even when invoked directly, and a failed authorization is audited.
  - The login and user-management UI has been reviewed **[Win]**.
- **Status:** Complete on Linux (2026-10-10), pending the Milestone Lead's commit. `dotnet build YourPOS.sln -warnaserror` clean; 1620 tests green, 0 skipped (171 PostgreSQL integration tests). No schema change (Phase 2 tables, triggers and grants were sufficient; the `owner_invariant` trigger is exercised by the integration tests). Delivered: first-run wizard (store, currency, Owner, one-time recovery code), sign-in with language toggle and Owner recovery flow, forced change of a temporary password, lock screen and idle lock, sign out / switch user, own password change, user management (create, edit, role, disable/enable, admin reset, unlock) and the Roles page (Owner edits Manager/Cashier permission sets), step-up inside the dialogs, manager-override/step-up prompt for later phases (`IAuthorizationPrompt`), permission-aware navigation over the real session, preferred language saved and applied (U1), security audit events. Review: independent security/code review found no blockers; fixed: lock fails closed when the lock command cannot be written (M1), a pending sign-out prompt no longer blocks the idle lock (M2), `ChangeOwnPasswordCommand` counts wrong current passwords toward the lockout and audits them (M3, now `[CommitsOnFailure]`), logout failure ends the in-memory session anyway, idle lock armed before the forced password change, timing parity on locked accounts. Deferred with reason (tracked below).
- **Phase 4 follow-ups (not blockers):** (1) audit-row throttling for repeated `unknown_user` / `locked_out` failures and a per-requester limit on `RequestOverrideCommand` (a walk-up can keep an approver locked); (2) failure counters are written as absolute values (a lost increment is possible only with two simultaneous verifications of one account; move to SQL `+ 1 ... RETURNING` when convenient); (3) audit business-rule denials of user management (hierarchy, self-management) as `permission.denied`-style rows; (4) decide whether "Sign in as someone else" on the lock screen may discard unsaved page state (Phase 7 draft mirroring reduces the impact); (5) `xmin` concurrency token on `owner_recovery` so two simultaneous valid recoveries cannot both succeed; (6) the `AccountLocked` message deliberately tells a person that the account exists and is locked (usability: they must ask a manager); unknown usernames stay generic. **[Win] backlog:** Windows session-lock trigger (`SessionSwitch` to `LockSessionCommand(WindowsLock)`), `WpfUserActivityMonitor` coverage and cost, `PasswordAssist` behaviour (clearing, UI automation), full-window gates (sign-in, first run, lock) rendering, focus order and Enter/Esc in EN and AR at 100/125/150 %, Arabic first-run strings native review, PBKDF2 600k timing on low-end hardware, IANA time-zone conversion on Windows (`TimeZoneOption`), Register header has no lock/sign-out menu entries yet (Phase 7).

## Phase 5 — Products, Categories, and Inventory

- **Primary:** Inventory Agent. **Subagents:** Product Domain, Category, Barcode, Stock Movement, Product UI, Inventory UI, Inventory Testing.
- **Deliverables:**
  - Catalog and Inventory commands and queries (ARCHITECTURE §3.1–3.2), including `FindProductByBarcodeQuery` and `SearchProductsQuery`, which must meet the N2/N3 budgets, and `RebuildInventoryCacheCommand` (`inventory.reconcile`, R12). Stock changes use the EF-tracked `InventoryItem.Apply` path under `FOR UPDATE` (R3).
  - Product, category, and stock screens: adjustments and movement history. `INITIAL_STOCK` requires a unit cost and sets the average cost; the product form shows the average cost read-only (U7). `CorrectAverageCostCommand` (`inventory.cost.correct`, Owner only, step-up, audited `product.cost_corrected`; U14) with the Owner-only "Correct average cost" action.
  - Arabic-aware product search through `search_name` (U1).
- **Exit criteria:**
  - C1–C8.
  - Unit tests cover the movement cost basis per type and that `ADJUSTMENT`/`DAMAGE`/`SALE` leave the average unchanged (U7), the movement sign rules, the negative-stock policy (D3: setting governs `SALE` only; `ADJUSTMENT`/`DAMAGE` never below zero), and SKU/barcode normalization. Cost correction (U14): Owner-only, reason required, audit row carries old/new cost and quantity on hand, and no `sale_items.unit_cost` or `stock_movements.unit_cost` value changes (integration test).
  - Integration tests show every stock change creates a movement, duplicate barcodes are rejected, and performance is measured at 50k products (barcode lookup ≤ 20 ms p95, search ≤ 200 ms p95, including Arabic names and terms).
- **Status:** Complete on Linux (2026-10-11), pending the Milestone Lead's commit. `dotnet build YourPOS.sln -warnaserror` clean; 2042 tests green, 0 skipped (199 PostgreSQL integration tests). No schema change. Shared `IStockPostingService` for Phases 6/7/10; `CorrectAverageCostCommand` and `RebuildInventoryCacheCommand` use the Phase 4 step-up grant model; cost columns are null for users without `products.manage`/`reports.profit.view` (SECURITY §7.2). Independent review: no defects in lock order, ledger, weighted average or authorization; fixed the Inventory low-stock view (now a server-side `GetStockLevelsQuery.LowStockOnly`, so Arabic normalization/paging apply), unsaved product-form edits surviving a stock action, movement time formatting, and a loading-flag race. **[Win] backlog:** visual LTR/RTL review of Products, Product editor, Categories, Inventory and the stock/cost dialogs; keyboard walk-through; Arabic trigram search on a Windows-locale PostgreSQL (Phase 2 item). **Follow-ups:** the product list/stock filters do not match barcodes (only `SearchProductsQuery` does); update + price change in the editor are two transactions.

## Phase 6 — Suppliers and Purchases

- **Primary:** Purchasing Agent. **Subagents:** Supplier, Purchase Domain, Purchase Transaction, Purchase UI, Purchase Testing.
- **Deliverables:** Supplier management, `ReceivePurchaseCommand` (ARCHITECTURE §8.2), purchase history, and the **moving weighted-average cost** update (U7, ADR-011; `product.cost_changed` audit).
- **Exit criteria:**
  - C1–C8.
  - Unit tests (`WeightedAverageCostPolicy`): the owner's example, 10 units at $10 then 10 units at $14 → average $12.0000; the negative/zero-stock reset (on hand ≤ 0 → average = incoming unit cost); several lines of the same product in one purchase folded sequentially; rounding to 4 decimal places with midpoint away from zero (including a repeating-decimal case).
  - Integration tests show atomic receipt: an injected failure after the stock movements leaves nothing behind and consumes no purchase number. They also cover invoice-ref uniqueness, the average-cost update under the inventory row lock, and the `product.cost_changed` rows.

## Phase 7 — POS Checkout

- **Primary:** Checkout Agent. **Mandatory skills:** Taste, Impeccable. **Subagents:** Checkout Domain, Cart, Barcode Workflow, Pricing, Payment, Receipt, Checkout UI, Keyboard Workflow, Checkout Testing, Design QA.
- **Deliverables:**
  - `SalePricingPolicy`, `DiscountPolicy`, `CheckoutCart`, and `CompleteSaleCommand` (ARCHITECTURE §8.1).
  - The checkout screen with the full keyboard workflow and `ScannerInputListener`.
  - Split tender and change calculation (no cash rounding; `ICashRoundingPolicy`/`NoCashRounding`, U5).
  - Gapless sale numbering through `document_counters` (U2).
  - The crash-recovery draft (U4, ARCHITECTURE §11.4): `CheckoutDraftAutosaver` (debounced, single-flight, off the UI thread), `SaveCheckoutDraftCommand`, `ClearCartCommand` (audited `cart.cancelled` when the cart is non-empty, U12; the reason UX is decided here), `GetCheckoutDraftQuery`, draft deletion inside `CompleteSale`, the "Unfinished sale restored" banner with re-pricing, and the other-user draft prompt with `VoidCheckoutDraftCommand` (`sales.draft.void`, Manager/Owner or manager override, U13).
  - The `PostCommitHardwareCoordinator` hook (U10): print and drawer steps are dispatched only when the device is enabled; with both devices disabled the checkout is fully functional.
  - Customer attach (the hook only, filled in by Phase 9).
- **Exit criteria:**
  - P2-1: `IDocumentNumberAllocator` advances the external high-water mark (`IDocumentNumberWatermark`) before COMMIT; a failed advance fails the document and consumes no number (test with a failing fake store).
  - C1–C8.
  - Unit tests cover rounding across 0/2/3 minor units, inclusive and exclusive tax, discount allocation, discount limits, and payment rules.
  - Integration tests show that a failure injected at each step of CompleteSale leaves no partial sale, **consumes no sale number and keeps the draft**, that PriceChanged is detected, and that a duplicate submit (same sale ID) is rejected. Draft tests: a completed sale deletes the draft in the same transaction; a late save after completion is rejected (stale-save guard); a restored draft is re-priced and never contains payments; another user's draft cannot be continued or modified, and only `sales.draft.void` (or a manager override) can void it (audited `cart.voided`, U13); cancelling a non-empty cart writes `cart.cancelled` with item count and approximate total, an empty cart writes nothing (U12); in Restricted mode saving and clearing work and completing is blocked. A sale completes normally with printer and drawer both disabled (U10).
  - Unit test: `SaleItem.UnitCost` snapshots the product's average cost read after the inventory lock (U7).
  - A draft save never blocks scanning: scan-to-line stays < 100 ms with autosave active **[Win]**.
  - Scan-to-line < 100 ms perceived is measured **[Win]**.
  - Scanner thresholds are tuned with a real scanner **[Win]**.
  - The full keyboard-only checkout is verified **[Win]**.

## Phase 8 — Cash Register and Shifts

- **Primary:** Cash Management Agent. **Subagents:** Cash Session, Cash Movement, Reconciliation, Cash UI, Testing.
- **Deliverables:** Open/close shift, cash in/out, expected/counted/difference, session history (ARCHITECTURE §3.9, §8.4). Expected cash follows D1: payments/returns are the till-cash source; `CashMovement` holds only `CASH_IN`, `CASH_OUT`, `EXPENSE_PAYOUT`, `EXPENSE_VOID`. **Built before or with Phase 7 (D16).**
- **Exit criteria:**
  - C1–C8.
  - Unit tests cover the expected-cash calculation and that a closed session rejects all changes.
  - Integration tests cover the one-open-session constraint and that close holds the lock so no concurrent movement slips in.
  - Closing is allowed in Restricted mode (pipeline test).

## Phase 9 — Customers

- **Primary:** Customer Agent. **Subagents:** Customer Domain, Customer Search, Customer UI, Customer History.
- **Deliverables:** Customer records, search, history, and attach-to-sale. No loyalty or credit.
- **Exit criteria:** C1–C8; search performance and the history query are tested.

## Phase 10 — Returns and Refunds

- **Primary:** Returns Agent. **Subagents:** Return Domain, Refund Rules, Inventory Reversal, Return UI, Audit, Testing.
- **Deliverables:** `ReturnPolicy` and `ProcessReturnCommand` (ARCHITECTURE §8.3), the return UI starting from a sale lookup, and the return receipt hook.
- **Exit criteria:**
  - C1–C8.
  - Unit tests cover returnable-quantity limits, proportional refunds, and the final-remainder rule.
  - Integration tests cover concurrent returns on the same sale being serialized (advisory lock, D2), a cash refund reducing expected cash without a cash movement (D1), a return requiring an open session, the original sale staying unchanged, gapless return numbers (a failed return consumes none, U2), and a **restocked return at the original sale-line cost** folded into the average (U7 unit and integration test).

## Phase 11 — Expenses

- **Primary:** Expense Agent. **Subagents:** Expense Domain, Expense Category, Expense UI, Cash Integration.
- **Deliverables:** Categories, expense entry, drawer-paid expenses creating an `EXPENSE_PAYOUT` movement in the same transaction, and `VoidExpenseCommand` (`expenses.void`, D9) creating an `EXPENSE_VOID` movement for drawer-paid expenses.
- **Exit criteria:** C1–C8; integration tests show the expense (and the void) and the cash movement are atomic, and a second void is rejected by the trigger.

## Phase 12 — Reports and Dashboard

- **Primary:** Reporting Agent. **Mandatory skills:** Taste, Impeccable. **Subagents:** Sales Reporting, Inventory Reporting, Profit Reporting, Cash Reporting, Dashboard, Query Performance, Report UI.
- **Deliverables:** All F11 reports as query services, the dashboard, and CSV export (`data.export`). The gross-profit estimate uses the snapshotted `sale_items.unit_cost` (average cost at sale time, U7), never the current average. Report labels, enum values and dates are localized; figures use Western digits in both languages (U1).
- **Exit criteria:**
  - C1–C8.
  - Report totals reconcile with transactional data in integration tests.
  - Every report is < 3 s on a seeded 12-month dataset, with query plans reviewed.
  - All report work runs off the UI thread with cancellation.

## Phase 13 — Receipt Printing and Cash Drawer (optional hardware, U10)

- **Primary:** Printing Agent. **Subagents:** Printer Integration, Receipt Layout, Print Failure, Configuration (plus a Cash Drawer subagent).
- **Deliverables:** `ReceiptComposer`, the `IReceiptPrinter` adapter (80 mm first, 58 mm where practical), reprint with audit, the failure UX (Retry print), and the Settings → Hardware printer section. Plus (U1, U5, U10, U11; ARCHITECTURE §15):
  - Receipts in the store's receipt language (`receipt.language`), with `ReceiptStrings.resx` / `ReceiptStrings.ar.resx`.
  - **Arabic receipt raster rendering:** WPF/GDI layout with proper shaping and RTL at the printer's dot width, sent as ESC/POS raster graphics.
  - **Optional devices:** `IHardwareProfile` effective states, the Enabled/Disabled switches, the drawer `Connection` (`ThroughReceiptPrinter` | `Direct`) with the drawer-requires-printer rule, and Test print / Test drawer diagnostics.
  - **Cash drawer:** the `ICashDrawer` port with the through-printer (ESC/POS pulse) and direct adapters; `TriggerCashDrawerCommand` after cash sales and cash refunds (commit → attempt print → attempt drawer); `OpenDrawerCommand` (`cash.drawer.open`, Cashier via override, predefined reason + optional note, `OTHER` needs a note, audited `cash_drawer.opened`, Allowed in Restricted while the drawer is enabled).
- **Exit criteria:**
  - C1–C8.
  - Receipt layout rendering is unit-tested (byte or text snapshots for English; image snapshots for the Arabic raster path at 576 and 384 dots).
  - A print failure never affects a committed sale or its number (test).
  - Hardware matrix tests: all four printer/drawer combinations; with both disabled a sale completes and no device call happens; the drawer-requires-printer rule rejects the invalid save and a hand-edited invalid file yields the drawer state `ConfigurationError` (no startup failure, U15); an unresponsive printer makes the printer and a through-printer drawer `Unavailable` while sales still complete; F11/Reprint visibility follows the effective state.
  - Drawer tests: an attempt after a cash sale even when the print fails; no attempt on card-only sales, retries or reprints; a drawer failure never affects the sale and surfaces `CashDrawerUnavailable`; `OpenDrawerCommand` authorization, override path, reason-code validation and audit row.
  - Real printing on an 80 mm thermal printer, in English and in Arabic, and a real drawer open through the printer (and a direct trigger if one is available) **[Win]**.

## Phase 14 — Backup and Restore

- **Primary:** Backup Agent. **Subagents:** PostgreSQL Backup, Restore, Backup Scheduling, Backup Validation, Backup UI.
- **Deliverables:** Per `BACKUP-RESTORE.md`: manual and scheduled backup (as `yourpos_backup`, D8; Task Scheduler headless run), retention, validation, restore and test restore in the **elevated maintenance mode** of `YourPOS.exe` (D14), and the audit events.
- **Exit criteria:**
  - P2-1: manifests record per-type counters and the protected high-water mark; a normal restore (protected mark available) carries counters forward automatically to the maximum of replaced DB, protected mark and manifests, records `RESTORE` retired ranges, and is tested with an unreadable replaced database.
  - P2-1 (2026-10-06): with the protected mark unavailable (total machine loss), the restore requires the Owner-assisted disaster numbering recovery (BACKUP-RESTORE §6a): never pre-filled, never below the highest backup watermark, floor = MAX(restored DB, highest manifest watermark, readable replaced DB, Owner value), `DISASTER_RECOVERY` retired ranges, `document_numbering.disaster_recovered` audit, protected mark re-seeded max-only.
  - C1–C8.
  - Backup → restore round-trip integration test (Linux/Docker), including the `ext` round trip (R2): a `--schema=pos` dump restores as `yourpos_owner` into a scratch DB after the routine creates `ext` + `pg_trgm`, and trigram search works afterwards.
  - Restore hardening (R14, R7): function/trigger-free TOC, `routines.sql` + `grants.sql` before swap; lock-file exclusion (R15); scheduled backup under `SystemPrincipal` (R5); secondary-copy destination validation (R16).
  - A restore does not read or write `license\`/`state\`, does not change the anti-rollback state, and forces a license re-check (D14; test with the Licensing fake plus a **[Win]** check with DPAPI).
  - After a restore, `checkout_drafts` is empty (U4), the document counters match the restored documents and pass the reconciliation check (U2), and `backup.restored` records the replaced and restored counter values; the confirmation dialog shows the renumbering warning.
  - UAC elevation and Owner re-authentication of the maintenance mode **[Win]**.
  - Backup and restore against the native Windows PostgreSQL service **[Win]**.

## Phase 15 — Offline Licensing

- **Primary:** Licensing Agent. **Subagents:** Cryptography, Device Fingerprint, Clock Rollback, License Storage, License UI, License Generator, Licensing Security Review.
- **Deliverables:** Per `LICENSING.md`:
  - `YourPOS.Licensing` (verification, anti-rollback, evaluation), referencing no other YourPOS project (D4), with `tests/YourPOS.Licensing.Tests`.
  - `LicenseStateAdapter` in Infrastructure replacing the dev stub.
  - `InstallInitialLicenseCommand` / `InstallLicenseCommand` authorization per D5/R11, `RequestClockResetCommand` (R10), and the complete Restricted allow/block table per D6/D7/R1/R9 (`LICENSING.md` §6.2).
  - License screens.
  - `YourPOS.LicenseManager`: signing, customers, renewals, device rebind.
- **Exit criteria:**
  - P2-1: the `docNumbers` marker record (LICENSING §7.11) is written max-only, synchronously and fail-closed, survives deletion of one location and is never lowered by a restore.
  - C1–C8.
  - Unit tests cover signature tamper cases, expiry, warning, grace, and restricted mode transitions, the rollback tolerance, the monotonic jump detection, and zero-length license/marker/`install.key` files treated as Missing (R8).
  - No private key or signing code exists in any shipped assembly (review plus a test that scans assembly references and types).
  - Release composition refuses to start with the dev stub.
  - DPAPI storage and device fingerprint work on Windows **[Win]**.

## Phase 16 — Settings

- **Primary:** Settings Agent. **Subagents:** Store Settings, Currency, Tax, Printer Settings, Database Settings, UI Settings.
- **Deliverables:** Settings UI and commands for DB business settings (`settings.manage`, Owner, step-up) and machine settings (`settings.device.manage`, Owner/Manager; allowed in Restricted mode) per D12 (ARCHITECTURE §3.11, §12), the currency change lock, audited changes, the store default UI language and the receipt language (U1), and the unified Settings → Hardware screen (printer and drawer switches, drawer connection, diagnostics; U10).
- **Exit criteria:** C1–C8; there is no hardcoded currency behavior (review plus tests with 0/2/3 minor units); authorization tests for the settings split.

## Phase 17 — Audit Logging

- **Primary:** Audit Agent. **Subagents:** Audit Domain, Security Event, Audit UI, Integrity Review.
- **Deliverables:** Audit viewer (`audit.view`) that renders language-neutral events and metadata in the viewer's language (U1), a coverage review against the full `CLAUDE.md` §27 event list plus `cash_drawer.opened`, `cart.voided`, `cart.cancelled`, `product.cost_changed` and `product.cost_corrected`, and a check that no secrets appear in metadata.
- **Exit criteria:** C1–C8; there is a test for each §27 event type that the event is written inside the business transaction.

## Phase 18 — Installer and Deployment

- **Primary:** Deployment Agent. **Subagents:** Windows Installer, PostgreSQL Provisioning, Migration, Upgrade, Uninstall, Deployment Testing.
- **Deliverables:** Per `DEPLOYMENT.md`:
  - The installer (prerequisites, local PostgreSQL bound to localhost, the three generated DB roles incl. `yourpos_backup`, DPAPI-stored credentials, migrations).
  - D15: pre-created license/state files with Administrators ownership and `LICENSING.md` §8.2 ACLs, `HKLM\SOFTWARE\YourPOS\State`, and the scheduled-backup task.
  - The upgrade path with pre-upgrade backup.
  - Repair.
  - An uninstall that keeps business data.
  - The per-customer go-live checklist (`DEPLOYMENT.md` §13), including the **accountant's verification of tax and invoice configuration** (U2) and enabling/testing only the hardware the store actually has (U10).
- **Exit criteria:**
  - P2-2: the installer creates the database with the builtin `C.UTF-8` provider and a UTF-8 Windows locale for `LC_COLLATE`/`LC_CTYPE`; the health check passes and Arabic trigram search works on Windows.
  - C1–C8.
  - Clean install, upgrade, repair, and uninstall are tested on a clean Windows VM **[Win]**.
  - LicenseManager is excluded from the customer installer (verified).

## Final Quality

- **Primary:** Final Quality Agent. **Subagents:** Architecture Review, Security Review, Database Review, Licensing Review, Performance Review, UX Review, Taste Design Review, Impeccable Design Review, Test Coverage Review, Deployment Review.
- **Deliverables:** The findings are **fixed**, not just reported (`CLAUDE.md` §44), and all docs are brought up to date.
- **Exit criteria:**
  - Clean-clone build and all tests green.
  - Every review area in §44 signed off.
  - The §35 critical workflows are executed end to end on Windows **[Win]**: Login → Open Shift → Scan → Complete Sale → Print/Reprint → Return → Close Shift → Backup → Restore → Renew License, once with printer and drawer enabled and once with both disabled (U10).
  - The N2–N6 performance targets are measured.
  - The Taste + Impeccable full design audit is applied in both English/LTR and Arabic/RTL **[Win]**.

---

## Phase 0 decision log

Binding Project Lead decisions from the Phase 0 reconciliation. They override the original baseline wherever the two differ; every doc has been aligned to them. Where a later owner decision (U1–U9, below) superseded part of an entry, the entry is kept for history and marked.

| # | Decision (one line) | Main docs |
|---|---|---|
| D1 | Payments/returns are the source of truth for till cash; `CashMovement` holds only `CASH_IN`, `CASH_OUT`, `EXPENSE_PAYOUT`, `EXPENSE_VOID`; expected cash is computed from all of them and snapshotted at close. | ARCHITECTURE §3.9/§8, DATABASE §8 |
| D2 | Lock order: open CashSession `FOR UPDATE` → advisory lock on original sale id (returns) → `inventory_items FOR UPDATE` by `product_id`; `xmin` elsewhere. *Extended by U2:* the `document_counters` row is locked last. | ARCHITECTURE §8, DATABASE §7.2/§9 |
| D3 | `inventory.allow_negative_stock` (default true, visible warning) governs `SALE` only; `ADJUSTMENT`/`DAMAGE` never below zero; no DB `>= 0` CHECK. | ARCHITECTURE §3.2, DATABASE §7.3, DESIGN-SYSTEM §9.5 |
| D4 | `YourPOS.Licensing` references no YourPOS project; Infrastructure adapts it to Application's `ILicenseState`; `tests/YourPOS.Licensing.Tests` added. | ARCHITECTURE §2, LICENSING §10 |
| D5 | `InstallLicenseCommand` needs `license.manage` (Owner, step-up) except in the first-run wizard; `GetLicenseStatusQuery` and `GetDeviceRequestCodeQuery` are anonymous; login always allowed in Restricted. | ARCHITECTURE §9.2, LICENSING §9–10, SECURITY §7.2 |
| D6 | Restricted mode `users.manage`: reset password, unlock, disable only; create user and role changes blocked. | SECURITY §7.3, LICENSING §6.2 |
| D7 | Restricted also: reprint allowed, restore blocked, customers/suppliers/expense-categories/roles/business-settings blocked, device settings allowed, closing an open session allowed; Invalid uses the Restricted lists. | LICENSING §6.2, DESIGN-SYSTEM §8.4 |
| D8 | DB roles `postgres` (installer/maintenance), `yourpos_owner` (DDL/migrations/restore), `yourpos_app` (least-privilege DML), `yourpos_backup` (`pg_read_all_data`, all backups). | DATABASE §13, SECURITY §9.3, BACKUP-RESTORE §2 |
| D9 | New permission `expenses.void` (Owner, Manager) and `VoidExpenseCommand` (void once; `EXPENSE_VOID` movement if drawer-paid); blocked in Restricted. | SECURITY §7.2, ARCHITECTURE §3.7/§8.5, DATABASE §3.7 |
| D10 | Append-only enforced by privileges + CI grant-matrix test; triggers only for closed-session freeze, expense void-once, ≥1 active Owner. | DATABASE §5, SECURITY §9.3 |
| D11 | Minimum stock lives on `Product` (`min_stock numeric(18,3) NULL` → store default). | DATABASE §3.1, ARCHITECTURE §3.1 |
| D12 | New permission `settings.device.manage` (Owner, Manager; allowed in Restricted) for machine-local settings; `settings.manage` Owner-only with step-up for business settings. | SECURITY §7.2, ARCHITECTURE §3.11/§12 |
| D13 | Manager override credential in V1 is the approver's password; no PIN. | SECURITY §6.5, DESIGN-SYSTEM §7.8 |
| D14 | Restore runs in the elevated maintenance mode of the same executable (`YourPOS.exe --maintenance restore`, UAC, Owner re-auth); never touches `license\`/`state\`; forces a license re-check. | BACKUP-RESTORE §6–7, SECURITY §9.4, ARCHITECTURE §16 |
| D15 | Installer pre-creates license/state files (Administrators-owned, LICENSING ACLs), creates `HKLM\SOFTWARE\YourPOS\State`, registers the scheduled-backup task, creates `yourpos_backup`. | DEPLOYMENT §5.4/§5.6 |
| D16 | Confirmed: receipt gaps accepted (*superseded by U2: gapless counter*); returns need original sale (*confirmed by U3*); currency locked after first transaction; every sale needs an open session (Phase 8 before/with 7); `IClock` timestamps, no DB `now()`; no auto-migration; compiled-in clock tolerances; clock-reset token is the only rollback recovery; light theme only; no domain events; `Result<T>`. | all |
| D17 | Cart line removal before payment is neither permissioned nor audited in V1; voiding a whole unfinished cart on user switch is audited. *Confirmed by U8.* | SECURITY §6.3–6.4, DESIGN-SYSTEM §10.2 |

**Phase 0 review fixes (R1–R22).** Binding Project Lead fix decisions from the independent Phase 0 review; applied to all docs.

| # | Decision (one line) | Main docs |
|---|---|---|
| R1 | Phase 0 review fixes: `RequestOverrideCommand` is Allowed in Restricted/Invalid; policy test that every Allowed command needing step-up/override has its grant path Allowed. | LICENSING §6.2/§13 |
| R2 | Phase 0 review fixes: `pg_trgm` lives in schema `ext` (`ext.gin_trgm_ops`, qualified references); dumps are `--schema=pos` only; restore creates `ext` + `pg_trgm` in the scratch DB before `pg_restore`. | DATABASE §2.1/§3.1, BACKUP-RESTORE §2/§6, SECURITY §14.4 |
| R3 | Phase 0 review fixes: stock changes go through EF-tracked `InventoryItem.Apply` on rows locked `FOR UPDATE` (product_id order); D3 in Domain; one `SaveChanges`; no raw `UPDATE … RETURNING`; `xmin` stays mapped. *Clarified by U2:* the document-counter allocation is the one sanctioned raw `UPDATE … RETURNING` (not stock). | ARCHITECTURE §3.2/§5/§8, DATABASE §7 |
| R4 | Phase 0 review fixes: `[CommitsOnFailure]` on `LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand`, `RecoverOwnerPasswordCommand`; counters + failure audit committed via `ISecurityCounterWriter`. | ARCHITECTURE §9.2, SECURITY §5.4/§5.5/§13.3 |
| R5 | Phase 0 review fixes: `SystemPrincipal` for scheduled and session-close backups, admitted only for `[SystemOperation]` commands; headless run reads `db-backup.cred` and `db-app.cred`; audit `user_id = NULL`. | ARCHITECTURE §9, SECURITY §7/§13, BACKUP-RESTORE §3/§8, LICENSING §6 |
| R6 | Phase 0 review fixes: default privileges fail closed (`SELECT` only); writes granted per table. | SECURITY §9.3, DATABASE §13 |
| R7 | Phase 0 review fixes: canonical idempotent `grants.sql`, run after every migration bundle and every restore (before swap); grant-matrix test. | DATABASE §5/§13.1, BACKUP-RESTORE §6, SECURITY §9.3/§14.4, DEPLOYMENT §5.5 |
| R8 | Phase 0 review fixes: zero-length license file, marker or `install.key` = Missing (NoLicense / first-run seed). | LICENSING §5.2/§7.4/§7.5/§13, DEPLOYMENT §5.6 |
| R9 | Phase 0 review fixes: Restricted policy classifies every command; `SetUserActiveCommand` split into `DisableUserCommand` (Allow) / `EnableUserCommand` (Block); print/retry, `ValidateBackupCommand`, `RegenerateRecoveryCodeCommand`, `ExportReportCommand` Allowed; print commands write only audit. | LICENSING §6.2, ARCHITECTURE §2.3/§3/§8 |
| R10 | Phase 0 review fixes: `GetClockResetRequestQuery` → `RequestClockResetCommand` (`license.manage`, audited, Allowed in Restricted/Invalid). | ARCHITECTURE §3.12, LICENSING §6.2/§7.9/§10.1 |
| R11 | Phase 0 review fixes: `InstallInitialLicenseCommand` (`[AllowAnonymous]`, zero users under the setup lock) split from `InstallLicenseCommand` (`license.manage` + step-up); both Allowed in Restricted/Invalid. | ARCHITECTURE §9.2, SECURITY §5.6/§7.2, LICENSING §9–10, DEPLOYMENT §7 |
| R12 | Phase 0 review fixes: `RebuildInventoryCacheCommand` (`quantity_on_hand := Σ quantity_change`, audited), new permission `inventory.reconcile` (Owner only, Blocked in Restricted); count differences via AdjustStock. | DATABASE §7.4, SECURITY §7.2, ARCHITECTURE §3.2 |
| R13 | Phase 0 review fixes: `stock_movements.seq bigint GENERATED ALWAYS AS IDENTITY` (unique); running-balance/reconciliation order by `seq` (not needed for `cash_movements`/`audit_logs`, whose docs do not order by time+id). | DATABASE §3.2/§7.4 |
| R14 | Phase 0 review fixes: restore uses `--no-owner --no-acl` and a function/trigger-free TOC; canonical `routines.sql` re-creates functions/triggers, then `grants.sql`, before the swap. | BACKUP-RESTORE §6, DATABASE §13.2, SECURITY T11/§14.4 |
| R15 | Phase 0 review fixes: backup/restore mutual exclusion via exclusive lock file `%ProgramData%\YourPOS\backups\.backup.lock` (`FileShare.None`; handle-based, no stale locks). | BACKUP-RESTORE §3.1/§6 |
| R16 | Phase 0 review fixes: secondary backup copy only to local fixed/removable drives or UNC paths (no mapped letters); settings validate `LOCAL SERVICE` write access and state the limitation. | BACKUP-RESTORE §9 |
| R17 | Phase 0 review fixes: currency minor units 0–3; `currency` adds `symbolPosition`, `decimalSeparator`, `groupSeparator`, `cashDenominations`. | DATABASE §11, ARCHITECTURE §4.2, DESIGN-SYSTEM §9.4/§13 |
| R18 | Phase 0 review fixes: at most one Cash payment per sale; split flow merges extra Cash into the Cash line; next method after Cash defaults to Card. | DESIGN-SYSTEM §9.4 |
| R19 | Phase 0 review fixes: removed "barcode matches several products" dialog and the Products `[Import]` action (import is future). | DESIGN-SYSTEM §7.8/§8.2/§9.5 |
| R20 | Phase 0 review fixes: scanner uses a layout-independent/compatible mode plus an in-app Scanner test (no `InputLanguageManager` reliance); ARCHITECTURE §11.5 is the canonical detector spec. | ARCHITECTURE §11.5, DESIGN-SYSTEM §10.4 |
| R21 | Phase 0 review fixes: T15 uses the advisory lock; canonical `product.cost_changed`; all audit events normalized to `<entity>.<past_tense_action>`; `OWNER RIGHTS` ACE limited to read/write on license/state files. | SECURITY T15/§13.1, ARCHITECTURE §3.5/§3.10, DATABASE §3.10, LICENSING §8.2/§12, BACKUP-RESTORE §8 |
| R22 | Phase 0 close-out: `RegenerateRecoveryCodeCommand` declared `[RequiresPermission(settings.manage)]` (Owner-reserved, step-up) so every command has exactly one authorization declaration. | SECURITY §6.5, LICENSING §6.2 |

## Owner decisions (2026-09-30)

The owner answered the open product questions Q1–Q9. These decisions are binding and supersede the earlier default assumptions; the Project Lead's implementation rulings are applied in the listed docs.

| # | Decision (one line) | Main docs |
|---|---|---|
| U1 | English (LTR) and Arabic (RTL) in V1 as architecture: all UI text in resources, runtime switch, per-user preference with a store default, Western digits and Gregorian dates, Arabic-aware search, separate receipt language with raster Arabic receipts, LTR+RTL design review. | ARCHITECTURE §11.6/§15/ADR-018, DATABASE §3.1/§3.8/§11, DESIGN-SYSTEM §13 |
| U2 | Invoice numbers strictly sequential and gapless: allocated only at completion from a row-locked `document_counters` row in the same transaction (locked last), never reused; returns have their own numbers; accountant verifies tax/invoice setup before go-live. | DATABASE §6, ARCHITECTURE §8/ADR-003, SECURITY §9.3, BACKUP-RESTORE §6, DEPLOYMENT §13 |
| U2-R | Project Lead ruling on U2: restoring an older backup never rolls numbering back — each `document_counters.next_number` carries forward to `GREATEST(restored, replaced)`; the skipped range is recorded in `pos.document_number_retirements` (reason `RESTORE`) and in `backup.restored`, and the reconciliation check treats it as an explained gap. Never reuse beats gapless. | DATABASE §6, BACKUP-RESTORE §6/§11 |
| U3 | Returns without the original receipt are not allowed in V1 (unchanged); a Manager-authorized no-receipt return is future work. | ARCHITECTURE §1.4/§3.6, DATABASE §3.6 |
| U4 | No manual parked sales; the single active cart is saved as a crash-recovery draft (no number, no stock or cash effect), deleted by completion in the same transaction and by clear/void. | ARCHITECTURE §11.4/ADR-007, DATABASE §3.4, SECURITY §6.6, LICENSING §6.2, BACKUP-RESTORE §6 |
| U5 | No cash rounding in V1 (extension point `ICashRoundingPolicy` only); cash drawer kicked through the receipt printer after cash sales (even if printing fails), plus `OpenDrawerCommand` with new permission `cash.drawer.open` (audited `cash_drawer.opened`). *Amended by U10/U11:* printer and drawer are optional; the drawer may also be a direct device; manual opening uses reason codes. | ARCHITECTURE §4.3/§15/ADR-019, SECURITY §7.2/§13.1, LICENSING §6.2 |
| U6 | No application-level backup encryption in V1 (unchanged); BitLocker, BitLocker To Go and secure external storage guidance; encrypted portable backups are future work. | SECURITY §14.3, BACKUP-RESTORE §9 |
| U7 | Moving weighted-average cost on `products.average_cost` (4 dp, away from zero; reset to incoming cost when stock ≤ 0; returns restock at the original sale-line cost); every movement stores its cost basis. | DATABASE §7.5, ARCHITECTURE §3.2/§3.5/ADR-011 |
| U8 | Removing items from an unfinished cart needs no permission and is not audited (confirms D17); a completed sale is never modified (return/refund + audit); no manual unit-price override in V1. | SECURITY §7.2, ARCHITECTURE §1.4 |
| U9 | The V1 local-machine trust model is accepted with the listed protections; a determined Windows administrator can bypass local protections; the V2 local service is defense in depth, not admin-proofing. | SECURITY §4.2.1, T6 |

## Owner decisions — V1 finalization (2026-09-30, U10–U15)

Second batch of binding owner decisions, applied at Phase 0 close-out. They supersede any earlier text that conflicts (notably parts of U5, D17's "cancel is not audited" implementation ruling, and the "anyone may void another user's draft" rule). Each row states the owner decision and the Project Lead implementation ruling.

| # | Decision | Main docs |
|---|---|---|
| U10 | **Receipt printer and cash drawer are OPTIONAL and independently configurable** (Settings → Hardware). Supersedes the mandatory-device reading of U5. | ARCHITECTURE §3/§11–§13/§15/ADR-019, SECURITY §7.2/§13, LICENSING §6.2, DESIGN-SYSTEM §8/§9.5/§9.9/§10, DEPLOYMENT §13 |
| U11 | Manual Open Drawer (F11) uses **predefined reasons + optional note; `Other` requires a note**; available only when the drawer is enabled; audited. | ARCHITECTURE §3.9/§15, SECURITY §13.1, DESIGN-SYSTEM §9.9 |
| U12 | **Cancelling a whole non-empty cart is audited** (`cart.cancelled`): cashier, timestamp, item count, approximate cart value, and the reason if the Phase 7 UX collects one. Removing a single line stays unpermissioned and unaudited (D17/U8). | ARCHITECTURE §3.4, SECURITY §6/§13, DATABASE §9, LICENSING §6.2, DESIGN-SYSTEM §7.8/§9.8/§10.2 |
| U13 | **A checkout draft belongs to the cashier who created it.** Other users can see that it exists but cannot continue or modify it. Only Manager/Owner may void another user's draft (audited). No ownership transfer in V1. | ARCHITECTURE §11.4, SECURITY §6.6/§7.2, LICENSING §6.2, DESIGN-SYSTEM §9.8 |
| U14 | **Audited Owner-only average-cost correction** (`CorrectAverageCostCommand`). It never rewrites historical sale-line cost. | ARCHITECTURE §3.1–3.2/ADR-011, DATABASE §3.1/§7.5/§9, SECURITY §7.2/§13.1, LICENSING §6.2 |
| U15 | **Optional hardware never prevents startup** (owner ruling, 2026-09-30; locked): *optional peripheral failure must never make the core POS unavailable.* Invalid, unavailable, disconnected or unsupported printer/drawer configuration → POS starts, only that capability is disabled (`Disabled`/`Ready`/`ConfigurationError`/`Unavailable`), a warning is shown and logged, the user fixes it in Settings → Hardware. Configuration is split into **critical** (DB, core config, security: may stop startup) and **optional capability** (printer, drawer, scanner tuning, future peripherals: never stops startup). Hardware stays outside the sale transaction; a device failure never rolls back a committed sale. | ARCHITECTURE §12/§15/ADR-019, DESIGN-SYSTEM §7.9/§9.9, SECURITY §15 |

**Confirmed unchanged by the owner in the same batch:** U1 (English + Arabic, instant switch without losing the cart, resource-only UI text, Lebanese Arabic terms, **Levantine month names** — now decided, no longer an open question, currency formatting configurable, e.g. `150,000 ل.ل.`, no hard-coded LBP, design review in LTR and RTL); U2/U2-R (controlled sequential numbering allocated inside the completing transaction, failed documents consume no number, **never reuse beats gapless** after a restore, retired ranges recorded and explainable, returns numbered separately and referencing the original sale, accountant go-live check); U4 (one autosaved crash-recovery draft, no number, no stock/cash effect, re-priced on restore, deleted inside `CompleteSale`); U6 (no application-level backup encryption; BitLocker guidance; business restore never rolls back anti-rollback state or reuses numbers); U7 (moving weighted average, owner example 10×$10 + 10×$14 → $12, each sale line snapshots its cost, returns restock at the original sale-line cost); U9 (local-machine trust model; a Windows administrator can ultimately bypass local protections; V2 local service is defense in depth).

### U10 implementation rulings (hardware)

1. **Machine-local settings** (`appsettings.machine.json`, `settings.device.manage`, D12), shown under **Settings → Hardware** (this replaces the former "Settings > Devices" name; the scanner test and sounds live there too):
   ```json
   "Hardware": {
     "ReceiptPrinter": { "Enabled": false, "PrinterName": null, "PaperWidthMm": 80 },
     "CashDrawer":     { "Enabled": false, "Connection": "ThroughReceiptPrinter", "Pin": 2, "PulseOnMs": 100, "PulseOffMs": 100, "DirectPortName": null }
   }
   ```
   `Connection` ∈ `ThroughReceiptPrinter` | `Direct` (a separate drawer-trigger device, e.g. a USB/serial trigger exposed as a COM port; the exact adapter is chosen in Phase 13). **Both default to disabled** on a fresh install; the go-live checklist enables and tests what the store actually has. Typed options: `HardwareOptions` → `ReceiptPrinterOptions`, `CashDrawerOptions` (replacing the former `PrinterOptions`).
2. **Supported combinations.** Printer OFF + Drawer OFF: sales complete normally, nothing is printed or opened. Printer ON + Drawer OFF: commit → print. Printer OFF + Drawer ON: allowed **only** with `Connection = Direct`. Printer ON + Drawer ON: commit → attempt print → attempt drawer (per rule 5).
3. **Dependency rule.** `CashDrawer.Enabled = true` with `Connection = ThroughReceiptPrinter` requires `ReceiptPrinter.Enabled = true`. `UpdateMachineSettingsCommand` rejects the combination (validation error `Hardware.DrawerRequiresPrinter`), and the Hardware screen explains it inline ("This drawer opens through the receipt printer. Turn on the receipt printer, or choose Direct connection."). If the file is hand-edited into that state, **startup does not fail** (the POS core must work): the effective drawer state is `ConfigurationError` with issue `DrawerRequiresPrinter` (U15; formerly `Misconfigured`), drawer actions are disabled with that explanation, and a warning is logged and shown in the status bar.
4. **Effective state port.** Application defines `IHardwareProfile` (current effective `ReceiptPrinterState` = `Disabled | Enabled` and `CashDrawerState` = `Disabled | Enabled | Misconfigured`, re-read when machine settings change, no restart). *Superseded by U15:* both devices expose a `HardwareCapability` (`Disabled | Ready | ConfigurationError | Unavailable` plus a `HardwareIssue`). Ports: `IReceiptPrinter` (print, status) and a separate **`ICashDrawer`** (open, status); Infrastructure provides a through-printer drawer adapter (ESC/POS pulse over the printer transport) and a direct adapter. `IReceiptPrinter.KickDrawerAsync` is removed.
5. **Post-commit hardware workflow.** After a committed sale or return, the Desktop `PostCommitHardwareCoordinator` dispatches, as separate commands that never share the business transaction: (a) `PrintReceiptCommand` / `PrintReturnReceiptCommand` **only if the printer is Enabled**; then (b) `TriggerCashDrawerCommand(documentRef)` **only if the drawer is Enabled** and the document involves till cash (a sale with a Cash payment, or a Cash refund). The drawer attempt happens whether or not the print succeeded. Never on card-only documents, print retries or reprints. `TriggerCashDrawerCommand` is `[RequiresAuthenticatedUser]`; the handler checks that the document exists, involves cash, belongs to the current open session, and has not already triggered the drawer in this process (one automatic open per document); it writes no audit row (the sale/return is the record) and logs the outcome.
6. **Failures.** A missing, disconnected, disabled or failing printer or drawer never corrupts or rolls back a committed sale, return or its number. Print failure → `PrinterUnavailable` warning with Retry print. Drawer failure → new error category **`CashDrawerUnavailable`** (next to `PrinterUnavailable`, ARCHITECTURE §13) with a persistent status-bar warning offering Open drawer (F11) or the drawer key. Both are logged (Warning, correlation id, no secrets).
7. **Disabled devices are not errors.** Printer disabled: no printer configuration required, no print attempted, no printer indicator in the status bar, Reprint (F7) and Retry print hidden; print commands invoked anyway return `Hardware.PrinterDisabled` without side effects. Drawer disabled: no drawer configuration required, no drawer attempted, **Open drawer (F11) hidden from the More menu and shortcut hints and the key is inert**; `OpenDrawerCommand` / `TriggerCashDrawerCommand` return `Hardware.CashDrawerDisabled`. Drawer `ConfigurationError` or `Unavailable` (U15): Open drawer visible but disabled with the reason.
8. **Diagnostics.** `TestPrintCommand` and `TestCashDrawerCommand` (`settings.device.manage`, Allowed in Restricted/Invalid) on the Hardware screen, each enabled only when its device is Enabled. Test drawer is audited as `cash_drawer.opened` with reason code `HARDWARE_TEST`; Test print is not audited.

### U11 implementation ruling (manual Open Drawer)
`OpenDrawerCommand { ReasonCode, Note? }`: `ReasonCode` ∈ `GIVE_CHANGE` ("Give change"), `CASH_CHECK` ("Check or count cash"), `CORRECTION` ("Correct a payment mistake"), `OTHER` ("Other"); `Note` optional, 0–200 characters, **required (3–200) when `OTHER`**. `HARDWARE_TEST` is system-only (Test drawer) and never offered in the dialog. Permission unchanged: `cash.drawer.open` (Owner, Manager; Cashier via manager override). Audit `cash_drawer.opened` `{reasonCode, note?, sessionId?, outcome, approverId?}`. Reason codes are localized via `DrawerReason.<CODE>` resource keys. Allowed in Restricted only while the drawer is Enabled.

### U12 implementation ruling (cart cancellation)
`ClearCartCommand` ("Cancel sale", F9) on a **non-empty** cart writes `cart.cancelled` `{cartId, itemCount (lines), quantityTotal, approxTotal, currency, reasonCode?}` inside the same transaction that deletes the draft; actor = the cashier, timestamp = `IClock`. `approxTotal` is the cart total as displayed (not re-priced), hence "approximate". Clearing an empty cart is a no-op with no audit row. Whether a reason is collected (and whether it is required) is a **Phase 7 UX decision**; the audit schema already carries the optional `reasonCode`. `VoidCartCommand` (own cart on logout/switch user) and `VoidCheckoutDraftCommand` write `cart.voided` with the same metadata fields. This reverses SECURITY open item 10.

### U13 implementation ruling (draft ownership)
- Only the draft's owner can save, restore, continue or clear it (`SaveCheckoutDraftCommand` rejects a save over another user's draft).
- Any signed-in user who opens the Register while another user's draft exists sees that it exists (owner name, line count, approximate total, time) and **cannot sell** until it is resolved.
- `VoidCheckoutDraftCommand` (void another user's draft): new permission **`sales.draft.void`** (Owner, Manager; Cashier only through the manager-override dialog, which records the Manager as approver). Audited `cart.voided` `{draftOwnerId, approverId?, …U12 fields}`. Allowed in Restricted/Invalid (financially neutral).
- `VoidCartCommand` stays `[RequiresAuthenticatedUser]` and applies **only to the caller's own cart** (logout, switch user, own draft from a closed shift).
- No ownership transfer and no "continue with approval" in V1.

### U14 implementation ruling (average-cost correction)
`CorrectAverageCostCommand { ProductId, NewAverageCost, Reason }`: new permission **`inventory.cost.correct`** (Owner only, not override-eligible, step-up re-authentication required); Blocked in Restricted/Invalid. Transaction: lock `inventory_items` row `FOR UPDATE` → load product (`xmin`) → set `products.average_cost` (≥ 0, 4 dp, away from zero) → audit **`product.cost_corrected`** `{productId, oldAverageCost, newAverageCost, quantityOnHand, reason}`. It writes **no** stock movement and never changes `sale_items.unit_cost`, `stock_movements.unit_cost`, or any completed document; only future postings and sales use the new value. `Reason` is required (3–200 characters). UI: an Owner-only "Correct average cost" action on the product detail (Phase 5). Resolves ARCHITECTURE open item 13.

## Open product questions (answered)

All nine questions were answered by the owner on 2026-09-30. The "Previous default assumption" column is kept for history.

| # | Question | Previous default assumption | Status |
|---|---|---|---|
| Q1 | Arabic/RTL and which UI languages ship in V1? | English only; UI is RTL-ready and all strings are in resources. | **Decided (U1):** English + Arabic in V1 |
| Q2 | Do local fiscal rules require gapless receipt numbering? (Also: any fiscal tamper-evidence need, SECURITY §13.4.) | Gaps accepted (sequences); no audit hash chain. | **Decided (U2):** gapless counter; hash chain still out of V1 unless the accountant's go-live review requires it |
| Q3 | Allow returns without the original receipt? | Not allowed; every return references a sale. | **Decided (U3):** not allowed in V1 |
| Q4 | Park/hold sales, and should an unfinished cart survive a crash? | No parked sales; cart in memory only (lost on crash, nothing charged). | **Decided (U4):** no parking; crash-recovery draft |
| Q5 | Cash (coin) rounding of totals; cash-drawer kick via the receipt printer? | No cash rounding; drawer kick recommended as a Phase 13 printer capability. | **Decided (U5):** no rounding; drawer kick + `OpenDrawerCommand` in Phase 13 |
| Q6 | Encrypt backups in V1? | No application encryption; BitLocker / BitLocker To Go guidance and UI warning. | **Decided (U6):** no application encryption in V1 |
| Q7 | Cost method: last purchase cost or moving weighted average? | Last purchase cost; `SaleItem` snapshots unit cost; profit labeled an estimate. | **Decided (U7):** moving weighted average |
| Q8 | Should removing a cart line before payment be audited and/or require a permission (e.g. `sales.line.void`)? | Neither (D17); whole-cart void on user switch/logout is audited. | **Decided (U8):** neither (D17 confirmed); no price override in V1 |
| Q9 | Accept the V1 residual risk that any Windows user on the PC can extract the `yourpos_app` credential and edit mutable data directly? | Accepted for V1 with staff-account guidance and consistency checks; V2 local service holds DB credentials. | **Decided (U9):** accepted; trust model stated in SECURITY §4.2.1 |

## Open owner decisions (Phase 2 review, 2026-10-05)

| # | Question | Recommendation | Needed by |
|---|---|---|---|
| P2-1 | **Disaster-restore numbering.** When the database being replaced cannot be read (disk failure, reinstall), nothing outside PostgreSQL records the highest issued invoice/return/purchase number, so a restored older backup could reissue numbers (DATABASE §6, BACKUP-RESTORE §6 step 7). Where should the out-of-database high-water mark live? | Per-type high-water mark written after each commit into the DPAPI-protected, integrity-checked anti-rollback state (Phase 15 store), plus a manifest next to every backup; restore carries forward to `MAX(replaced DB, protected mark, newest manifest)` and refuses without a source newer than the backup. | Phase 14 (and Phase 15 store) |
| P2-2 | **Database collation.** The DB inherits the Windows/OS locale; `lower()` unique indexes and text ordering can drift after OS/ICU updates. | Create the customer DB with `LOCALE_PROVIDER builtin LOCALE 'C.UTF-8'` (PostgreSQL 17); UI sorting stays culture-aware in the app. | Phase 18 (dev/test bootstrap can switch earlier) |
| P2-3 | **Customer phone lookup.** `ix_customers_phone` cannot serve prefix or digits-only lookups. | Add a normalized `phone_digits` column with a `text_pattern_ops` (or trigram) index — new index/column only, no data loss. | Phase 9 |

**Owner rulings (2026-10-05; owner labels D15–D17, logged as P2-1…P2-3 because D15–D17 already exist in the Phase 0 log):**
- **P2-1 Approved — disaster numbering.** Per-document-type external high-water marks in Windows-protected storage (LICENSING §7 marker pattern) and in every backup manifest. The mark is advanced durably **before** the DB commit of the document that uses the number (inside the allocator, after `UPDATE … RETURNING`; failure aborts the transaction, fail closed). Recovery continues above the maximum known value (replaced DB, protected mark, manifests) and records skipped values as `RESTORE` retired ranges; a mark advanced for a transaction that then rolled back may produce explainable retired numbers after recovery. Implementation: port contract in Phase 7, store in Phase 15, manifest + restore in Phase 14.
  - **P2-1 follow-up approved (2026-10-06) — total machine loss.** Normal restore (protected mark available) reconciles automatically; when the mark is unavailable, the restore never assumes the latest backup holds the highest issued number and runs an explicit Owner-assisted **disaster numbering recovery** per counter (invoice, return, purchase): recovery floor = `MAX(restored DB, newest/highest backup watermark, Owner-supplied last issued number)`, next = floor + 1; the Owner verifies against receipts/accountant/paper records, the backup value is shown as reference only and never pre-filled, a lower entry is refused, a conservatively higher entry is allowed, and Owner confirmation is required. The skipped range is retired with reason `DISASTER_RECOVERY` (no fake documents) and a permanent `document_numbering.disaster_recovered` audit event records every source value, the floor, the first number after recovery, the backup identifier and optional notes. **NEVER REUSE takes priority over NO GAPS.** Schema: `DISASTER_RECOVERY` added to `ck_document_number_retirements_reason` in `InitialSchema` (unreleased). Workflow: BACKUP-RESTORE §6a (Phase 14).
- **P2-2 Approved — collation.** New production databases use the PostgreSQL 17 builtin provider, `C.UTF-8`, UTF-8 encoding; creation and the health check verify it. Implemented in the Phase 2 follow-up (all databases are created with the builtin provider; the libc `LC_CTYPE` must be a UTF-8 locale, never `C`, or pg_trgm drops Arabic letters — DATABASE §15a).
- **P2-3 Approved — phone search.** Digits-only normalized `customers.phone_digits` with an indexed prefix search; the entered number is kept for display. Implemented in the Phase 2 follow-up (schema + Domain normalizer); the search UI is Phase 9.
