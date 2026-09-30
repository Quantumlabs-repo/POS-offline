# CLAUDE.md

## 1. Project Mission

Build a production-quality Windows desktop Point of Sale (POS) system.

The application is intended initially for:

- One checkout
- One Windows computer
- One local PostgreSQL database
- Fully local operation
- Yearly offline licensing

The application must not require internet access for normal operation.

There must be:

- No cloud dependency
- No required internet connection
- No remote API dependency
- No SaaS backend
- No external authentication service
- No online license validation requirement

The system must continue operating normally without internet access.

The architecture must remain clean enough to support multiple terminals in a future version, but multi-terminal functionality must NOT be implemented in V1 unless explicitly requested.

---

# 2. Required Technology Stack

Use the following stack unless a documented blocker makes it impossible.

## Desktop

- C#
- Current supported .NET version
- WPF
- MVVM

## Database

- PostgreSQL
- Npgsql
- Entity Framework Core

PostgreSQL runs locally on the customer's Windows machine.

V1 architecture:

```text
Windows PC
│
├── YourPOS.exe
│
└── PostgreSQL Service
    └── yourpos database
```

Default connection target:

```text
Host=localhost
Port=5432
Database=yourpos
```

Do NOT use SQLite.

Do NOT require Docker on customer installations.

Docker may be used for development or automated testing only if useful.

---

# 3. Design System Requirement

All user-interface and user-experience work MUST use the available:

- Taste skill
- Impeccable skill

These skills are mandatory for design work.

Claude must use Taste and Impeccable when:

- Establishing the visual direction
- Designing the POS checkout screen
- Designing dashboards
- Designing forms
- Designing tables
- Designing reports
- Designing dialogs
- Designing navigation
- Designing settings
- Designing authentication screens
- Designing licensing screens
- Reviewing existing UI
- Refining spacing, hierarchy, typography, density, alignment, interaction, and usability
- Performing final visual polish

The UI must NOT be designed as generic default WPF controls placed on a screen without deliberate design work.

## Design Workflow

For every major screen:

1. Determine the screen's primary user goal.
2. Use Taste to define or critique the visual direction.
3. Create the screen structure and interaction flow.
4. Use Impeccable to audit and improve the design.
5. Implement it in WPF.
6. Review the implemented result again with Taste and Impeccable.
7. Fix visual inconsistencies before considering the screen complete.

Do not blindly accept the first generated layout.

Design review is part of implementation.

---

# 4. Product Design Principles

The POS is a professional business tool.

The interface must prioritize:

- Speed
- Clarity
- Reliability
- Low cognitive load
- Keyboard accessibility
- Fast barcode workflows
- Clear financial information
- Strong information hierarchy
- Efficient use of screen space
- Large and obvious primary actions
- Consistent spacing
- Consistent typography
- Consistent component behavior

Avoid:

- Excessive decoration
- Excessive gradients
- Excessive animation
- Tiny click targets
- Unnecessary modal dialogs
- Dense screens with no hierarchy
- Huge empty areas
- Generic admin-dashboard aesthetics
- Mobile-style layouts stretched onto desktop
- Excessive rounded cards
- Inconsistent control sizing
- Random colors

The POS checkout screen must feel fast and operational, not decorative.

---

# 5. Core Architecture

Use clear architectural boundaries.

Recommended solution structure:

```text
YourPOS.sln

src/
├── YourPOS.Desktop
├── YourPOS.Application
├── YourPOS.Domain
├── YourPOS.Infrastructure
└── YourPOS.Licensing

tools/
└── YourPOS.LicenseManager

tests/
├── YourPOS.Domain.Tests
├── YourPOS.Application.Tests
├── YourPOS.Infrastructure.Tests
└── YourPOS.IntegrationTests

docs/
├── ARCHITECTURE.md
├── DATABASE.md
├── LICENSING.md
├── BACKUP-RESTORE.md
├── SECURITY.md
├── DESIGN-SYSTEM.md
└── DEPLOYMENT.md
```

Dependency direction:

```text
Desktop
   ↓
Application
   ↓
Domain

Infrastructure
   ↓
Application / Domain contracts
```

Rules:

- Domain must not depend on WPF.
- Domain must not depend on PostgreSQL.
- Domain must not depend on Entity Framework.
- Domain must not depend on Windows APIs.
- Domain must not depend on printing libraries.
- Domain must not depend on licensing implementation.
- UI must never execute raw SQL.
- UI must never directly manipulate DbContext.
- Business logic must not live in WPF code-behind.
- Infrastructure implements contracts defined by the inner layers.

---

# 6. Required Agent-Based Development Process

Claude must create agents and subagents for this project.

Do NOT build the whole application in one uncontrolled pass.

Create a top-level orchestration agent:

```text
POS Project Lead
```

The Project Lead is responsible for:

- Overall architecture
- Phase order
- Requirement tracking
- Reviewing agent output
- Preventing duplication
- Resolving conflicts
- Enforcing this CLAUDE.md
- Maintaining project documentation
- Running final integration reviews
- Ensuring tests remain green

Every phase must have a dedicated primary agent.

Each phase agent must create specialist subagents where beneficial.

Agents may work in parallel only when they do not modify overlapping architectural areas.

Before modifying code, every agent must:

1. Inspect existing relevant files.
2. Understand the current architecture.
3. Read this CLAUDE.md.
4. Check related documentation.
5. Identify dependencies.
6. Avoid replacing working architecture without documented justification.

At the end of every phase:

1. Integrate the work.
2. Build the solution.
3. Run relevant tests.
4. Run architecture review.
5. Run code-quality review.
6. Run security review where applicable.
7. Run Taste + Impeccable review for any UI work.
8. Fix identified issues.
9. Update documentation.
10. Commit the phase in a coherent state before proceeding.

---

# 7. Phase Structure

## Phase 0 — Planning and Architecture

Primary agent:

```text
Architecture Agent
```

Subagents:

- Requirements Analysis Subagent
- Domain Modeling Subagent
- Security Architecture Subagent
- Licensing Architecture Subagent
- Design-System Subagent

Tasks:

- Refine V1 requirements.
- Define bounded modules.
- Define domain entities.
- Define service boundaries.
- Define repository contracts.
- Define transaction boundaries.
- Define initial database model.
- Define licensing architecture.
- Define backup architecture.
- Define application configuration.
- Define error-handling strategy.
- Define design system using Taste and Impeccable.
- Produce architecture documentation before large-scale implementation.

Required outputs:

```text
docs/ARCHITECTURE.md
docs/DATABASE.md
docs/LICENSING.md
docs/SECURITY.md
docs/DESIGN-SYSTEM.md
```

Do not begin feature implementation until this phase is coherent.

---

## Phase 1 — Solution Foundation

Primary agent:

```text
Foundation Agent
```

Subagents:

- Solution Structure Subagent
- Dependency Injection Subagent
- Configuration Subagent
- Logging Subagent
- Error Handling Subagent
- Test Foundation Subagent

Tasks:

- Create solution/projects.
- Establish project references.
- Configure dependency injection.
- Configure structured logging.
- Configure local application settings.
- Establish error-handling conventions.
- Establish test projects.
- Set up coding conventions.
- Add initial application shell.

The application must build cleanly before proceeding.

---

## Phase 2 — PostgreSQL and Persistence

Primary agent:

```text
Database Agent
```

Subagents:

- PostgreSQL Schema Subagent
- EF Core Subagent
- Migration Subagent
- Database Constraints Subagent
- Integration Testing Subagent
- Backup Strategy Subagent

Tasks:

- Configure Npgsql.
- Configure Entity Framework Core.
- Create DbContext.
- Create entity mappings.
- Add migrations.
- Add database constraints.
- Add indexes.
- Define transaction behavior.
- Create local PostgreSQL bootstrap strategy.
- Implement database-health checks.
- Implement development/test database workflows.

Do not manually modify production schema outside migrations.

---

# 8. Initial Domain Model

The initial architecture should support at least:

```text
Product
Category
Barcode
InventoryItem
StockMovement

Customer
Supplier

Sale
SaleItem
Payment

Purchase
PurchaseItem

Return
ReturnItem

Expense
ExpenseCategory

User
Role
Permission

CashSession
CashMovement

AuditLog

ApplicationSetting

LicenseInformation
```

Entities may evolve during architecture review.

Do not create fields merely because they "might be useful someday."

---

# 9. Phase 3 — Design System and Application Shell

Primary agent:

```text
UI Foundation Agent
```

Mandatory skills:

- Taste
- Impeccable

Subagents:

- Visual Direction Subagent
- Navigation Subagent
- WPF Component Subagent
- Accessibility Subagent
- Design QA Subagent

Tasks:

- Define typography.
- Define spacing scale.
- Define sizing conventions.
- Define buttons.
- Define inputs.
- Define tables.
- Define dialogs.
- Define badges.
- Define alerts.
- Define cards only where appropriate.
- Define navigation.
- Define application shell.
- Define light/dark behavior only if explicitly supported.
- Define reusable WPF styles/resources.

Create:

```text
docs/DESIGN-SYSTEM.md
```

Avoid per-screen ad-hoc styles.

Reusable UI primitives should be established before feature screens multiply.

---

# 10. Phase 4 — Authentication, Users, and Permissions

Primary agent:

```text
Identity Agent
```

Subagents:

- User Domain Subagent
- Password Security Subagent
- Authorization Subagent
- Login UI Subagent
- Audit Subagent

Tasks:

- Local user accounts.
- Secure password hashing.
- Roles.
- Permissions.
- Login/logout.
- Session handling.
- Authorization checks.
- User management.
- Audit important security actions.

Suggested initial roles:

```text
Owner
Manager
Cashier
```

Permissions must be enforced in application logic, not only hidden in the UI.

Taste and Impeccable must review login and user-management screens.

---

# 11. Phase 5 — Products, Categories, and Inventory

Primary agent:

```text
Inventory Agent
```

Subagents:

- Product Domain Subagent
- Category Subagent
- Barcode Subagent
- Stock Movement Subagent
- Product UI Subagent
- Inventory UI Subagent
- Inventory Testing Subagent

Tasks:

- Products.
- Categories.
- SKUs.
- Barcodes.
- Pricing.
- Cost.
- Current stock.
- Minimum stock.
- Stock adjustments.
- Stock movement history.
- Search/filter/sort.
- Product activation/deactivation.

Never alter stock without creating a traceable stock movement.

Taste and Impeccable must review all product and inventory screens.

---

# 12. Phase 6 — Suppliers and Purchases

Primary agent:

```text
Purchasing Agent
```

Subagents:

- Supplier Subagent
- Purchase Domain Subagent
- Purchase Transaction Subagent
- Purchase UI Subagent
- Purchase Testing Subagent

Tasks:

- Supplier management.
- Purchase entry.
- Purchase items.
- Supplier invoice references.
- Cost updates.
- Inventory increases.
- Purchase history.
- Purchase validation.
- Atomic database transaction when receiving stock.

Taste and Impeccable must review purchasing screens.

---

# 13. Phase 7 — POS Checkout

Primary agent:

```text
Checkout Agent
```

This is one of the most important phases.

Subagents:

- Checkout Domain Subagent
- Cart Subagent
- Barcode Workflow Subagent
- Pricing Subagent
- Payment Subagent
- Receipt Subagent
- Checkout UI Subagent
- Keyboard Workflow Subagent
- Checkout Testing Subagent
- Design QA Subagent

Mandatory skills:

- Taste
- Impeccable

V1 supports exactly one checkout.

Required capabilities:

- Scan barcode.
- Search product.
- Add item.
- Change quantity.
- Remove item.
- Display price.
- Apply permitted discount rules.
- Calculate subtotal.
- Calculate tax if configured.
- Calculate total.
- Record payment.
- Complete sale.
- Update inventory.
- Record audit information.
- Print receipt.
- Reprint receipt where authorized.

Completing a sale must use an atomic PostgreSQL transaction.

Conceptually:

```text
Checkout UI
    ↓
CompleteSaleCommand
    ↓
Validate
    ↓
Begin PostgreSQL Transaction
    ↓
Create Sale
Create Sale Items
Create Payment
Create Stock Movements
Update Inventory
Update Cash Session
Create Audit Log
    ↓
COMMIT
    ↓
Print Receipt
```

If the transaction fails, no partial sale may remain.

The checkout screen must be optimized for speed.

Keyboard and barcode-scanner workflow are first-class requirements.

---

# 14. Phase 8 — Cash Register and Shifts

Primary agent:

```text
Cash Management Agent
```

Subagents:

- Cash Session Subagent
- Cash Movement Subagent
- Reconciliation Subagent
- Cash UI Subagent
- Testing Subagent

Required workflow:

```text
Open Shift
→ Starting Cash
→ Sales / Cash Movements
→ Close Shift
→ Expected Cash
→ Actual Cash
→ Difference
```

Track:

- Opening cash
- Cash sales
- Cash refunds
- Cash in
- Cash out
- Expenses paid from drawer
- Expected amount
- Counted amount
- Difference
- Opening/closing user
- Opening/closing time

Closed shifts must not be silently editable.

---

# 15. Phase 9 — Customers

Primary agent:

```text
Customer Agent
```

Subagents:

- Customer Domain Subagent
- Customer Search Subagent
- Customer UI Subagent
- Customer History Subagent

Tasks:

- Customer records.
- Search.
- Contact information.
- Purchase history.
- Attach customer to sale.
- Customer notes where appropriate.

Do not implement loyalty, credit accounts, or advanced CRM unless explicitly requested.

---

# 16. Phase 10 — Returns and Refunds

Primary agent:

```text
Returns Agent
```

Subagents:

- Return Domain Subagent
- Refund Rules Subagent
- Inventory Reversal Subagent
- Return UI Subagent
- Audit Subagent
- Testing Subagent

Returns must reference original sales where possible.

Do not delete the original sale.

Use traceable reversing records.

Track:

- Original sale
- Returned items
- Quantities
- Reason
- User
- Timestamp
- Refund method
- Inventory impact

Use database transactions.

---

# 17. Phase 11 — Expenses

Primary agent:

```text
Expense Agent
```

Subagents:

- Expense Domain Subagent
- Expense Category Subagent
- Expense UI Subagent
- Cash Integration Subagent

Tasks:

- Expense categories.
- Expense entry.
- Date.
- Amount.
- Notes.
- User.
- Payment source.
- Optional relation to cash drawer.

Taste and Impeccable must review expense screens.

---

# 18. Phase 12 — Reports and Dashboard

Primary agent:

```text
Reporting Agent
```

Subagents:

- Sales Reporting Subagent
- Inventory Reporting Subagent
- Profit Reporting Subagent
- Cash Reporting Subagent
- Dashboard Subagent
- Query Performance Subagent
- Report UI Subagent

Mandatory skills:

- Taste
- Impeccable

Initial reports:

- Sales by day.
- Sales by date range.
- Sales by product.
- Sales by category.
- Sales by cashier.
- Payment-method totals.
- Returns.
- Expenses.
- Purchases.
- Gross profit estimate.
- Inventory levels.
- Low-stock items.
- Stock movement history.
- Cash-session summaries.

Do not compute large reports in UI code.

Use efficient PostgreSQL queries.

---

# 19. Phase 13 — Receipt Printing

Primary agent:

```text
Printing Agent
```

Subagents:

- Printer Integration Subagent
- Receipt Layout Subagent
- Print Failure Subagent
- Configuration Subagent

Support common POS receipt printers.

Target:

- 80mm first
- 58mm where practical

Receipt can contain:

- Store name
- Address
- Phone
- Receipt/invoice number
- Date/time
- Cashier
- Items
- Quantity
- Unit price
- Line total
- Subtotal
- Discounts
- Tax
- Total
- Payment
- Change
- Footer message

Printing failure must NOT undo a successfully completed sale.

The user must be able to reprint according to permissions.

---

# 20. Phase 14 — Backup and Restore

Primary agent:

```text
Backup Agent
```

Subagents:

- PostgreSQL Backup Subagent
- Restore Subagent
- Backup Scheduling Subagent
- Backup Validation Subagent
- Backup UI Subagent

Use PostgreSQL-safe backup mechanisms.

Do not copy live PostgreSQL database files.

Use tools such as:

```text
pg_dump
pg_restore
```

where appropriate.

Support:

- Manual backup.
- Automatic scheduled backup.
- Backup retention.
- Restore workflow.
- Backup validation.
- Clear error reporting.

Business-data backups must not reset anti-rollback licensing state.

Document everything in:

```text
docs/BACKUP-RESTORE.md
```

---

# 21. Phase 15 — Offline Licensing

Primary agent:

```text
Licensing Agent
```

Subagents:

- Cryptography Subagent
- Device Fingerprint Subagent
- Clock Rollback Subagent
- License Storage Subagent
- License UI Subagent
- License Generator Subagent
- Licensing Security Review Subagent

The POS uses a yearly license.

No internet is required.

The POS application receives only the public verification key.

The private signing key must NEVER exist in:

- Customer application
- Customer installer
- Customer database
- Public repository
- Logs

The private key belongs only to the owner's License Manager environment.

License information may contain:

```text
License ID
Customer
Business
Device ID
Issued At
Valid From
Expires At
Edition
Allowed Checkout Count
Signature
```

For V1:

```text
Allowed Checkout Count = 1
```

Use modern asymmetric digital signatures.

Do not invent custom cryptography.

---

# 22. License Validation Flow

On application startup:

```text
Load License
    ↓
Verify Signature
    ↓
Verify Device Binding
    ↓
Read Protected Anti-Rollback State
    ↓
Validate Clock
    ↓
Validate Expiration
    ↓
Allow Full / Restricted Mode
```

Never trust expiry information stored only in PostgreSQL.

License validation must be separate from POS business data.

---

# 23. Clock Rollback Protection

The system is fully offline.

Therefore implement practical anti-rollback protection.

Track the latest trusted local date/time observed by the application.

If:

```text
Current System Time < Latest Trusted Time
```

beyond an allowed tolerance, treat it as suspected clock rollback.

Protected state must not exist only inside PostgreSQL.

Use Windows-protected storage such as DPAPI where appropriate.

Use integrity protection.

Consider multiple independent local markers where justified.

Normal database restore must NOT restore the anti-rollback state to an older value.

During a running session, also detect major backward wall-clock jumps using monotonic elapsed-time measurements where practical.

Do not claim that fully offline licensing is impossible to bypass.

The goal is practical commercial protection, not impossible DRM.

---

# 24. License Expiration Behavior

Do not destroy or hide customer data.

When a license approaches expiration:

- Show advance warnings.
- Clearly display expiry date.
- Allow renewal.

After the configured grace period, enter restricted mode.

Restricted mode should allow, at minimum:

- View historical sales.
- View products.
- View reports.
- Export allowed business data.
- Create backups.
- Access license renewal.

Restricted mode may prevent:

- New sales.
- New purchases.
- Stock modifications.
- Other write operations defined by licensing policy.

Never delete business data because a license expired.

---

# 25. License Manager Tool

Build a separate tool:

```text
YourPOS.LicenseManager
```

This is for the software owner only.

It must NOT ship with customer installations.

Capabilities:

- Create customer.
- Record business name.
- Record device fingerprint.
- Generate new license.
- Generate renewal.
- Extend expiration.
- Replace device binding.
- View license metadata.
- Export signed license file.

Keep signing keys separate from normal application data.

Protect the private key carefully.

---

# 26. Phase 16 — Settings

Primary agent:

```text
Settings Agent
```

Subagents:

- Store Settings Subagent
- Currency Subagent
- Tax Subagent
- Printer Settings Subagent
- Database Settings Subagent
- UI Settings Subagent

Settings may include:

- Business name.
- Address.
- Phone.
- Currency.
- Tax configuration.
- Receipt footer.
- Printer.
- Backup location.
- Low-stock threshold defaults.
- Application behavior.

Do not hardcode Lebanon-specific currency behavior.

Keep currency configurable.

---

# 27. Phase 17 — Audit Logging

Primary agent:

```text
Audit Agent
```

Subagents:

- Audit Domain Subagent
- Security Event Subagent
- Audit UI Subagent
- Integrity Review Subagent

Important actions must be auditable.

Examples:

```text
User logged in
Product price changed
Stock adjusted
Sale completed
Sale refunded
Receipt reprinted
Expense created
Shift opened
Shift closed
Settings changed
User created
User disabled
License changed
Backup restored
```

Audit records should contain:

- Event type
- Timestamp
- User
- Entity
- Entity identifier
- Relevant metadata

Do not expose sensitive secrets in audit logs.

---

# 28. Phase 18 — Installer and Deployment

Primary agent:

```text
Deployment Agent
```

Subagents:

- Windows Installer Subagent
- PostgreSQL Provisioning Subagent
- Migration Subagent
- Upgrade Subagent
- Uninstall Subagent
- Deployment Testing Subagent

The customer should not need to manually configure PostgreSQL.

Target installation flow:

```text
Run Installer
    ↓
Install POS prerequisites
    ↓
Install/configure local PostgreSQL if needed
    ↓
Create application DB user
    ↓
Create database
    ↓
Apply migrations
    ↓
Configure POS
    ↓
Launch
```

Requirements:

- Generate strong DB credentials.
- Do not hardcode default production passwords.
- Restrict PostgreSQL network exposure.
- V1 should bind locally unless future requirements explicitly change.
- Store credentials securely.
- Handle upgrades without destroying data.
- Backup before risky schema upgrades.
- Test clean install.
- Test upgrade.
- Test repair.
- Test uninstall behavior.

Uninstalling the application must not casually destroy business data.

---

# 29. Security Requirements

Create and maintain:

```text
docs/SECURITY.md
```

Minimum requirements:

- Strong local password hashing.
- Parameterized queries / EF Core.
- Least-privilege PostgreSQL user.
- No default weak production credentials.
- No secrets in source control.
- No private licensing key in customer app.
- Input validation.
- Authorization at application-service level.
- Safe logs.
- Safe backup handling.
- Defensive restore validation.
- Atomic financial transactions.
- Audit important operations.
- Minimize writable filesystem locations.
- Protect local sensitive configuration using suitable Windows mechanisms.

Do not build security through obscurity alone.

---

# 30. PostgreSQL Rules

Use PostgreSQL intentionally.

Create:

- Primary keys.
- Foreign keys.
- Unique constraints.
- Check constraints where appropriate.
- Indexes based on actual query requirements.
- Proper decimal/numeric types for money.
- UTC or clearly documented time strategy.
- Database migrations.

Never use floating-point types for money.

Use an appropriate fixed precision type.

Concurrency-sensitive operations must be transactionally correct even though V1 has one checkout.

This keeps the domain ready for future multi-terminal support.

---

# 31. Financial Data Rules

Financial data must be treated as immutable history whenever practical.

Never "fix" a completed sale by silently editing history.

Prefer:

```text
Original Transaction
+
Correction / Return / Reversal
```

over destructive modification.

Important financial actions must be traceable.

Money calculations must use decimal arithmetic.

Rounding strategy must be explicit and tested.

---

# 32. Inventory Rules

Inventory changes must be traceable through stock movements.

Examples:

```text
PURCHASE
SALE
RETURN
ADJUSTMENT
DAMAGE
INITIAL_STOCK
```

Never merely overwrite stock quantity without a corresponding recorded reason.

Current stock may be maintained efficiently, but movement history remains authoritative for auditing.

---

# 33. Error Handling

The application must fail safely.

Users should receive understandable messages.

Logs should contain technical details.

Never show raw database stack traces to end users.

Do not silently swallow exceptions.

Categorize failures where useful:

- Validation error
- Database unavailable
- Printer unavailable
- Backup failure
- License failure
- Configuration failure
- Unexpected application error

A printer failure must not corrupt a completed sale.

A reporting failure must not corrupt transactional data.

---

# 34. Logging

Use structured logging.

Logs should include:

- Timestamp
- Severity
- Component
- Event
- Correlation/context where useful
- Safe technical details

Never log:

- Passwords
- Private cryptographic keys
- Sensitive secrets
- Full connection-string credentials

Support log rotation or retention.

---

# 35. Testing Strategy

Every significant business rule requires tests.

At minimum:

## Unit Tests

- Sale calculations.
- Discounts.
- Taxes.
- Stock changes.
- Returns.
- Cash calculations.
- License validation.
- Date rollback logic.
- Permissions.
- Money rounding.

## Integration Tests

- PostgreSQL persistence.
- Transactions.
- Migrations.
- Sale completion.
- Purchase receiving.
- Return processing.
- Backup/restore where practical.

## UI / Workflow Testing

Test critical workflows:

```text
Login
Open Shift
Scan Product
Complete Sale
Print/Reprint Receipt
Return Item
Close Shift
Backup
Restore
Renew License
```

No phase is complete because "it compiles."

---

# 36. Performance

The POS must feel immediate during checkout.

Prioritize:

- Fast barcode lookup.
- Fast product search.
- Efficient indexes.
- Minimal unnecessary database round trips.
- Async I/O where appropriate.
- No expensive report work on UI thread.
- Responsive WPF UI.

Do not prematurely optimize unrelated code.

Measure meaningful performance bottlenecks.

---

# 37. Accessibility and Keyboard Operation

The POS should support keyboard-heavy operation.

Important checkout operations should have sensible shortcuts.

Barcode scanner input should work naturally.

Requirements:

- Logical tab order.
- Visible focus states.
- Keyboard-accessible actions.
- Adequate contrast.
- Readable type sizes.
- Clear status messages.

Taste and Impeccable must include accessibility/usability review in design phases.

---

# 38. Naming and Code Quality

Use clear domain naming.

Avoid:

```text
Helper
Manager
Utils
Common
Misc
Data2
TempService
```

unless the name precisely reflects responsibility.

Prefer explicit names:

```text
SaleService
InventoryAdjustmentService
ReceiptPrinter
LicenseValidator
CashSessionService
```

Methods should remain focused.

Avoid giant service classes.

Avoid giant ViewModels.

Avoid giant code-behind files.

---

# 39. Documentation Requirement

Documentation is part of the product.

Keep these current:

```text
README.md
docs/ARCHITECTURE.md
docs/DATABASE.md
docs/LICENSING.md
docs/BACKUP-RESTORE.md
docs/SECURITY.md
docs/DESIGN-SYSTEM.md
docs/DEPLOYMENT.md
```

If architecture changes, update documentation in the same phase.

---

# 40. V1 Scope

V1 should focus on a reliable single-checkout POS.

Required areas:

- Local authentication.
- Users/roles/permissions.
- Products.
- Categories.
- Barcodes.
- Inventory.
- Suppliers.
- Purchases.
- Customers.
- Checkout.
- Payments.
- Receipts.
- Returns/refunds.
- Expenses.
- Cash sessions.
- Reports.
- Dashboard.
- Audit logs.
- Settings.
- Backup/restore.
- Offline yearly licensing.
- License Manager.
- Installer.
- Local PostgreSQL provisioning.

---

# 41. Explicitly Out of Scope for V1

Do not implement unless explicitly requested:

- Cloud synchronization.
- Remote web dashboard.
- Mobile application.
- Multi-branch synchronization.
- Multiple checkout terminals.
- E-commerce integration.
- Online payments.
- Advanced accounting package.
- Payroll.
- Employee scheduling.
- Loyalty system.
- Customer mobile app.
- Remote telemetry.
- Online license server.
- Subscription SaaS backend.

The architecture may leave room for future expansion, but V1 must remain focused.

---

# 42. Future Multi-Terminal Readiness

V1 has one checkout.

However, avoid architectural decisions that make future LAN-based multiple terminals unnecessarily difficult.

Future architecture might become:

```text
POS 1 ─┐
POS 2 ─┼── Local PostgreSQL Server
POS 3 ─┘
```

Do not implement this now.

Only preserve clean transactional and domain architecture.

---

# 43. UI Completion Standard

A UI feature is NOT complete when it merely functions.

Before marking any screen complete:

1. Verify business flow.
2. Verify empty states.
3. Verify loading states.
4. Verify error states.
5. Verify validation states.
6. Verify keyboard navigation.
7. Verify scaling/layout.
8. Verify typography.
9. Verify spacing.
10. Verify alignment.
11. Verify component consistency.
12. Run Taste review.
13. Run Impeccable review.
14. Apply necessary refinements.

Do not ship visibly unfinished screens.

---

# 44. Final Quality Phase

After all implementation phases, create:

```text
Final Quality Agent
```

Subagents:

- Architecture Review Subagent
- Security Review Subagent
- Database Review Subagent
- Licensing Review Subagent
- Performance Review Subagent
- UX Review Subagent
- Taste Design Review Subagent
- Impeccable Design Review Subagent
- Test Coverage Review Subagent
- Deployment Review Subagent

The final quality phase must:

- Build from clean state.
- Run all tests.
- Review architecture.
- Review PostgreSQL schema.
- Review migrations.
- Review transactions.
- Review permissions.
- Review licensing.
- Review clock rollback logic.
- Review backups.
- Review restore.
- Review installer.
- Review error handling.
- Review logs.
- Review every major screen.
- Use Taste and Impeccable to perform a full design audit.
- Fix discovered issues.

Do not merely produce a report.

Fix issues that can reasonably be fixed.

---

# 45. Agent Coordination Rules

When using agents/subagents:

- Do not let two agents unknowingly edit the same files.
- Give each agent a clearly bounded task.
- Require agents to inspect relevant existing code first.
- Require agents to report assumptions.
- Prefer small, reviewable changes.
- Integrate work after each logical batch.
- Run tests after integration.
- Resolve conflicts centrally through the Project Lead.
- Do not accept generated code without review.

For design tasks:

- Taste is responsible for aesthetic/product-design critique and direction.
- Impeccable is responsible for refinement, polish, consistency, and design-quality review.
- Implementation agents must apply their recommendations rather than merely documenting them.

---

# 46. Implementation Discipline

Before writing code for a feature:

```text
Understand
→ Model
→ Design
→ Implement
→ Test
→ Review
→ Refine
→ Document
```

Do not use:

```text
Generate everything
→ Hope it works
```

The system handles financial and inventory data and must be treated accordingly.

---

# 47. Current Product Decisions

These decisions are locked unless explicitly changed by the owner:

```text
Platform: Windows Desktop
Language: C#
Framework: .NET + WPF
Architecture: Layered / Clean Architecture principles
Database: PostgreSQL
Database location: Local machine
Checkout count: 1
Internet dependency: None
Cloud backend: None
Licensing: Offline yearly license
Clock rollback protection: Required
Receipt printing: Required
Barcode support: Required
Backup/restore: Required
Design skills: Taste + Impeccable
Agent-based implementation: Required
```

If another instruction conflicts with these decisions, stop and reconcile the conflict instead of silently changing architecture.

---

# 48. First Action When Starting the Project

Before implementing features:

1. Read this entire file.
2. Inspect the repository.
3. Create the POS Project Lead agent.
4. Create the Phase 0 Architecture Agent.
5. Have the Architecture Agent create its required subagents.
6. Produce the architecture, database, security, licensing, and design-system documents.
7. Use Taste and Impeccable for the initial product/design direction.
8. Review the outputs.
9. Establish a tracked implementation roadmap.
10. Begin Phase 1 only after the foundation is coherent.

The goal is a maintainable commercial POS product, not a prototype.
