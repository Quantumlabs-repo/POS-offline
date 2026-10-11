# YourPOS — Security Architecture

> Status: Phase 0 (planning). Owner: Security Architecture subagent.
> Governing spec: `CLAUDE.md` (§10, §27, §28, §29, §33, §34). Consistent with the Phase 0 shared baseline.
> Related: `ARCHITECTURE.md` (pipeline, layering), `DATABASE.md` (schema, privileges), `LICENSING.md` (license, anti-rollback, private key), `BACKUP-RESTORE.md` (backup mechanics), `DEPLOYMENT.md` (installer, provisioning).
> Decisions applied: Phase 0 D1–D17, review fixes R1–R22, owner decisions U1–U9 and the V1 finalization U10–U14 (optional printer/drawer, drawer reason codes, audited cart cancel, draft ownership, Owner-only cost correction) — see `ROADMAP.md`.

This document is **normative**. "MUST" statements are requirements that later phases implement and test. Where this document places a requirement on a file owned by another agent, it is stated here as a requirement and listed under *Cross-document requirements* (§17) so the owning agent can incorporate it.

---

## 1. Scope

In scope for V1:

- One Windows PC running `YourPOS.exe` (WPF, .NET 10) as a **standard (non-admin) Windows user**.
- One dedicated local PostgreSQL 17+ instance, installed and owned by YourPOS, running as a Windows service.
- Local user accounts (Owner / Manager / Cashier), authorization, sessions, audit.
- Local secrets: database credentials, anti-rollback state (defined in `LICENSING.md`), license file.
- Backups produced by `pg_dump`, stored locally and optionally copied to removable media.
- The installer and upgrader (elevated) described in `DEPLOYMENT.md`.

Out of scope for V1: network services, remote access, cloud, telemetry, multi-terminal, payment-card processing (no card data is captured; card payments are recorded as a payment method only — if PAN data ever enters scope, PCI DSS applies and this document must be revised).

Principle: **no security through obscurity.** Everything below assumes the attacker has the source code and this document.

---

## 2. Assets

| Asset | Where it lives | Why it matters |
|---|---|---|
| Financial records (sales, payments, returns, cash sessions, expenses) | PostgreSQL `yourpos` DB (pgdata) | Integrity is the #1 business requirement; tampering hides theft |
| Inventory and cost data | PostgreSQL | Stock theft concealment; cost/profit is commercially sensitive |
| Audit log | PostgreSQL (`audit_logs`) | Accountability and fraud investigation |
| User credentials (password hashes, recovery-code hash) | PostgreSQL (`users`, `owner_recovery` tables) | Account takeover, privilege escalation |
| Customer / supplier personal data | PostgreSQL | Privacy (names, phone numbers, notes) |
| DB role credentials | `%ProgramData%\YourPOS\config\*.cred` (DPAPI) | Bypass of application authorization |
| PostgreSQL superuser credential | `%ProgramData%\YourPOS\config\db-superuser.cred` (DPAPI, admin-only) | Full control of the DB instance |
| License file + anti-rollback state | `%ProgramData%\YourPOS\{license,state}` (see `LICENSING.md`) | Revenue protection |
| License **private signing key** | Only in the vendor's License Manager environment — never on customer machines | Forging licenses for all customers |
| Backups | `%ProgramData%\YourPOS\backups`, removable media | Complete copy of all business data and password hashes |
| Application binaries | `%ProgramFiles%\YourPOS` | Code integrity; binary replacement = total compromise |

---

## 3. Actors

| Actor | Capabilities assumed | Trust |
|---|---|---|
| **Owner** | Business owner. Full application permissions. Usually (not always) knows the Windows admin password. | Trusted |
| **Manager** | Runs the shop day-to-day, approves overrides, manages cashiers. | Trusted within role; subject to audit |
| **Cashier** | Operates checkout. May attempt small-scale fraud (unauthorized discounts, fake refunds, drawer skimming). | Partially trusted; primary insider-threat actor |
| **Local attacker with standard Windows access** | Can log on to Windows (often a shared shop account), run programs, read files readable by `Users`, attempt to guess app passwords. May be a cashier with technical skill. | Untrusted |
| **Attacker with Windows administrator / SYSTEM** | Full control of the machine. | Untrusted, but **cannot be defended against** (see §4.3) |
| **Thief with the disk or a backup drive** | Offline access to the disk or a USB backup; no running OS. | Untrusted |
| **Remote network attacker** | On the shop LAN/Wi-Fi or the internet. | Untrusted |
| **Supply-chain attacker** | Compromises a NuGet package, PostgreSQL binary, or build pipeline. | Untrusted |

---

## 4. Trust Boundaries

```text
 ┌─────────────────────────── Windows PC ───────────────────────────────┐
 │                                                                      │
 │  [B1] Human ↔ WPF UI (login, override dialogs)                        │
 │        │                                                             │
 │  YourPOS.exe (standard user)                                         │
 │   Desktop ──► Application pipeline [B2: authorization boundary]       │
 │                   │                                                  │
 │   Infrastructure ─┼──[B3: loopback TCP, SCRAM]──► PostgreSQL service  │
 │                   │                              (NT SERVICE\...)    │
 │                   └──[B4: DPAPI + NTFS ACL]──► %ProgramData%\YourPOS  │
 │                                                                      │
 │  [B5] Untrusted input files: license file, backup file, (future)     │
 │       CSV import                                                     │
 │  [B6] Elevation boundary: installer / maintenance verbs (UAC)        │
 └──────────────────────────────────────────────────────────────────────┘
   [B7] Removable media / backup destination (leaves the machine)
   No inbound network listener. PostgreSQL bound to loopback only.
```

- **B2 is the only authorization boundary that the application controls.** The UI only reflects permissions.
- **B3/B4 protect against remote attackers and against bugs in the application**, not against a determined local user who can run the application (see §4.3).
- **B6**: operations requiring the DB owner or superuser credential run elevated (UAC) — see §9.4.

### 4.1 What an OS administrator can do (honest statement)

A Windows administrator (or anyone who obtains SYSTEM) can: decrypt every DPAPI-LocalMachine secret; edit `pg_hba.conf` to `trust` and restart the service; read, modify, or delete any row including the audit log; replace binaries; change the system clock; delete or copy backups; tamper with the anti-rollback state. **YourPOS makes no claim to protect data integrity or licensing against the machine's administrator.** Mitigations are limited to: signed binaries (tamper is noticeable), audit trails that make casual tampering visible, and licensing controls described as "practical commercial protection" in `LICENSING.md`. The Owner should hold the Windows admin password; cashiers must use a **standard** Windows account.

### 4.2 What a standard Windows user can do

The application runs as the logged-in Windows user, and it must be able to decrypt the `yourpos_app` DB credential. **Therefore any standard Windows user on the machine can obtain the `yourpos_app` credential and connect to PostgreSQL directly**, bypassing application-level authorization for everything `yourpos_app` is granted. This is inherent to a two-tier desktop design where the client connects to the DB directly. Consequences and limits:

- They **cannot** UPDATE/DELETE/TRUNCATE append-only history (sales, payments, stock/cash movements, audit log) — enforced by DB privileges (§9.3).
- They **cannot** run DDL, read admin-only credentials, or restore backups.
- They **can** insert rows, change mutable data (e.g. product prices, `InventoryItem.QuantityOnHand` cache, user role assignments / password hashes) without audit.
- Detection: the inventory consistency check (QuantityOnHand vs. sum of StockMovements, Phase 5/12) and cash reconciliation expose cache tampering; user/role changes without matching audit rows are detectable by an audit-consistency report (Phase 17).

Mitigations recommended to customers (documented in the deployment guide): separate Windows accounts for staff, standard accounts only, optionally Windows Assigned Access/kiosk mode or AppLocker for cashier Windows accounts. **The V2 direction** (also needed for multi-terminal) is a local YourPOS Windows service that alone holds DB credentials; the client then authenticates to the service. Not in V1.

### 4.2.1 Accepted V1 trust model (owner decision U9)

The owner **accepts the V1 local-machine trust model** (open product question Q9, decided 2026-09-30). V1 relies on these protections:

- PostgreSQL listens on the local machine only (`listen_addresses = 'localhost'`, loopback-only `pg_hba.conf`, no firewall rule; §9.1–9.2).
- Strong random database credentials, generated per installation (32 random bytes; §9.4).
- A least-privilege application role, `yourpos_app` (append-only history by privileges, no DDL; §9.3).
- Credentials stored with DPAPI plus restrictive NTFS ACLs; owner and superuser credentials are admin-only (§10).
- No hardcoded or default credentials anywhere (§5.3, §9.4).
- Users never need, see or type database credentials; they sign in to the application only.
- Permissions are enforced by the application pipeline for every command and query (§7), not by the UI.

**Stated explicitly:** these are local protections, and **a determined Windows administrator can bypass them** (§4.1). A standard Windows user can also reach mutable data directly with the `yourpos_app` credential (above). The planned V2 privileged local Windows service that alone holds the database credentials is **defense in depth**: it narrows what a standard Windows user can do, but it is **not** a claim that the system is protected against the machine's administrator.

### 4.3 Threat model

| # | Threat | Mitigation | Residual risk |
|---|---|---|---|
| T1 | Remote attacker connects to PostgreSQL | `listen_addresses=localhost`; pg_hba loopback-only, `scram-sha-256`; no firewall rule for the PG port; 32-byte random role passwords | Negligible |
| T2 | Remote attacker attacks the app | App has no listening sockets; no network features in V1 | Negligible |
| T3 | Cashier applies unauthorized discount / refund / reprint / cash-out | Permission matrix (§7); manager override with dual-user audit (§6.5); configured discount ceiling; cash reconciliation at shift close | Collusion between cashier and manager |
| T4 | Password guessing at login screen | PBKDF2 600k; progressive lockout (§5.4); audit of failures | Weak passwords chosen despite blocklist |
| T5 | Offline cracking of stolen password hashes (DB/backup theft) | PBKDF2-HMAC-SHA256 600k iterations, 16-byte salt; blocklist; min length | Short/common passwords remain crackable with effort |
| T6 | Standard Windows user extracts `yourpos_app` credential and edits data directly | Append-only DB privileges; no DDL; consistency checks (inventory, document-number reconciliation); staff Windows accounts guidance | **Accepted V1 residual, confirmed by the owner (U9, §4.2.1)**; mutable data can be changed without audit |
| T7 | SQL injection | EF Core parameterization; raw SQL only via parameterized APIs; analyzer rules as errors (§11) | Low |
| T8 | Tampering with / deleting audit history via the app role | `yourpos_app` has INSERT+SELECT only on `audit_logs` (privileges are the enforcement, D10; CI grant-matrix test) | Admin/owner-role holders can still tamper (§4.1) |
| T9 | Disk or PC theft | Recommend BitLocker (installer warns if system drive unencrypted); pgdata ACLs (only protect a running OS) | **Without BitLocker, all data is readable offline**; DPAPI machine keys are recoverable offline |
| T10 | Backup drive theft | Backups ACL'd locally; recommend BitLocker To Go; V1 has no backup encryption (§14.3) | **Plaintext business data + password hashes** on removable media |
| T11 | Malicious / crafted backup restored to inject an Owner account or code | Restore needs `backup.restore` + Owner re-auth + UAC elevation (`YourPOS.exe --maintenance restore`, D14); manifest validation; restore runs as non-superuser `yourpos_owner` with `--no-owner --no-acl` and a TOC filtered of all functions/triggers; canonical `routines.sql` and `grants.sql` re-applied before the swap (§14.4, R14) | An Owner restoring an attacker-supplied file |
| T12 | Crafted license file (parser attack, forged license) | Size limit, strict parser, signature verification before use (`LICENSING.md`) | Low |
| T13 | Secrets leak via logs, audit, crash dumps | Redaction policy (§12); no `EnableSensitiveDataLogging`; no full user-mode dumps by default | Low |
| T14 | Unattended logged-in terminal abused | Idle auto-lock (§6.2); lock on Windows session lock | Actions within the idle window |
| T15 | Rogue Owner created via re-running first-run setup | First-run only when zero users exist, re-checked under the first-run setup **advisory lock** (`pg_advisory_xact_lock`, `DATABASE.md` §10) by both `CreateInitialOwnerCommand` and `InstallInitialLicenseCommand`; audited (§5.6) | Admin who wipes the DB |
| T16 | Last Owner disabled / locked out → business locked out | Invariant "≥1 active Owner" in app + DB trigger (`trg_users_owner_invariant`, D10); Owner lockout is temporary only; Owner recovery code (§5.5) | Owner loses both password and recovery code → requires vendor-assisted recovery by an OS admin |
| T17 | Binary tampering / DLL hijacking | Binaries in Program Files (admin-write only); Authenticode signing; no DLL/plugin loading from writable paths | Admin attacker (§4.1) |
| T18 | Malicious NuGet or PostgreSQL binary | Central package pinning, lock files, NuGet audit, hash-verified PG binaries (§16) | Zero-day in pinned dependency |
| T19 | Clock manipulation to extend license | `LICENSING.md` anti-rollback | Per `LICENSING.md` |
| T20 | CSV/export formula injection | Export escapes cells starting with `= + - @ \t \r` (§11) | Low |
| T21 | Printer control-sequence injection via product names/footer | Strip C0/C1 control chars from text sent to ESC/POS (§11) | Low |
| T22 | Privilege escalation through Manager editing Owner accounts or roles | Hierarchy rule: Manager can only manage Cashier accounts; `roles.manage` Owner-reserved (§7.3) | Low |

---

## 5. Authentication

### 5.1 Password hashing — decision: PBKDF2-HMAC-SHA256 (built-in)

**Decision:** `Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32)`, **600,000 iterations**, **16-byte** random salt from `RandomNumberGenerator`, **32-byte** output. Comparison with `CryptographicOperations.FixedTimeEquals`.

Justification:
- Built into .NET (no third-party crypto dependency, no native binaries to ship/patch, FIPS-approved algorithm, auditable).
- Argon2id is the stronger KDF against GPU cracking, but in .NET it requires either a pure-managed library (e.g. Konscious — slow, which forces weaker parameters) or native libsodium (another native binary to sign, ship and patch). For an offline single-PC product whose main threat is on-box guessing (already throttled by lockout) plus offline cracking of a stolen DB, PBKDF2 at the OWASP-recommended 600k iterations is an adequate, lower-risk choice.
- The versioned format below allows migration to Argon2id later without a flag day.

Performance requirement: Phase 4 MUST benchmark on representative low-end POS hardware (e.g. Celeron/Pentium Silver class). Target ≤ 1 s per verification. Hashing runs off the UI thread. Lowering the iteration count below 600,000 requires Project Lead approval and a documented reason.

### 5.2 Hash format (versioned, self-describing)

Stored in a single `text` column (`users.password_hash`), PHC-string style:

```text
$pbkdf2-sha256$v=1$i=600000$<salt-base64>$<hash-base64>
```

- `v` = YourPOS hash-format version; `i` = iterations. Base64 without padding.
- Parser rejects unknown schemes/versions (fail closed — cannot log in; logged as configuration failure, not silently accepted).
- **Rehash on login:** after a successful verification, if scheme ≠ current, or `i` < current target, or salt/hash length differs, recompute with current parameters and update the hash in the same transaction as the login bookkeeping. Future schemes (e.g. `$argon2id$...`) plug into the same `IPasswordHasher` with scheme dispatch.
- The same format is used for the Owner recovery code hash (§5.5).

### 5.3 Password policy

Follows NIST SP 800-63B, adapted to a shop:

- **Minimum length 8**, maximum 128 characters. Any Unicode characters allowed; normalized to NFC before hashing. No composition rules (no "must contain a symbol").
- Rejected: passwords on an embedded blocklist (~10,000 most common passwords, shipped as a resource — no network lookup), passwords equal to/containing the username, the store name, or "yourpos".
- **No forced periodic rotation.** Change is required only: after an administrative reset (temporary password → must change at next login), or on suspected compromise.
- **No default passwords anywhere.** No seeded users. No "admin/admin". The DB contains no user accounts until first-run setup (§5.6).
- Usernames: 3–32 chars (canonical for all docs), case-insensitive unique (unique index on `lower(username)`), trimmed; displayed name separate.
- PINs/quick-unlock codes: **not in V1** (D13). The manager-override credential is the approver's password.

### 5.4 Failed attempts, lockout and backoff

Per account, persisted in the DB (`failed_login_count`, `locked_until`, `last_failed_login_at`):

- Failures 1–4: no delay beyond hashing cost.
- From the 5th consecutive failure: account locked for 1 min, doubling for each further failure (1, 2, 4, 8, 15 min cap).
- Successful login resets the counter.
- Lockout is **always temporary** (no permanent lock by failure count) so the Owner can never be permanently locked out by an attacker. Managers (for Cashiers) and Owners (for anyone) can clear a lock via `users.manage` (audited).
- Unknown usernames: perform a dummy PBKDF2 verification to equalize timing; message is always "Username or password is incorrect".
- Failed manager-override attempts count against the **approver's** account.
- **Counters survive the failed command (R4).** `LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand` and (Phase 4) `ChangeOwnPasswordCommand` are `[CommitsOnFailure]` (`ARCHITECTURE.md` §9.2): the counter update and the failure audit row (`user.login_failed`, `override.denied`, and `user.locked_out` when a lockout starts) are committed in their own transaction even though the command returns a failure `Result`. Otherwise an attacker's failed attempts would roll back and the lockout would never trigger.
- Disabling an account (administrative) is distinct from lockout and is permanent until re-enabled.

### 5.5 Owner recovery code

Because there is no online recovery, first-run setup generates an **Owner recovery code** (20 characters, Crockford Base32, 100 bits, grouped `XXXXX-XXXXX-XXXXX-XXXXX`), shown once with instructions to print/write it down and store it away from the PC. Only its hash (§5.2 format) is stored.

- Usable only on the login screen's "Forgot Owner password" flow (`RecoverOwnerPasswordCommand`); lets the holder set a new password for **one Owner account**; subject to the same lockout backoff (keyed on the global recovery counter `owner_recovery.failed_attempt_count`). `RecoverOwnerPasswordCommand` is `[CommitsOnFailure]`: a failed attempt commits the counter and the `recovery_code.use_failed` audit row in its own transaction (R4).
- Single use: on use, a new code is generated and displayed. Owners can regenerate it at any time (re-auth required). All events audited.
- If both the password and recovery code are lost: vendor-assisted recovery by an OS administrator running the elevated maintenance verb `reset-owner` (§9.4), which requires Windows admin (UAC) and is audited. This is an explicit admin trust decision consistent with §4.1.

### 5.6 First-run Owner creation

- The first-run wizard (see `DEPLOYMENT.md` §7) is shown **only while the `users` table is empty**. Its first step is license import through `InstallInitialLicenseCommand` (`[AllowAnonymous]`), whose handler takes the first-run setup advisory lock and rejects unless zero users exist (D5, R11). Outside first run, licenses are installed only with `InstallLicenseCommand` (`license.manage` + step-up).
- `CreateInitialOwnerCommand` (`[AllowAnonymous]`, allowed in every license mode) takes the transaction-level first-run setup advisory lock (`pg_advisory_xact_lock`, `DATABASE.md` §10) and fails if any user exists — prevents a second "first run" from creating a rogue Owner.
- Audited as `user.initial_owner_created` (actor = the new Owner).

---

## 6. Session Handling (desktop)

### 6.1 Session context

- On login, the Application layer creates an immutable `UserSession` { `SessionId` (UUIDv7), `UserId`, `Username`, `RoleId`, `Permissions` (snapshot set of codes), `AuthenticatedAtUtc`, `LastActivityUtc` } exposed through `ICurrentUser` (`ARCHITECTURE.md` §9.3). Exactly one active session per app instance in V1.
- Permission checks use the snapshot. A change to a user's role/permissions takes effect at their next login; **disabling a user or changing their role forcibly ends that user's session** if it is the active one.
- The session is in-memory only; nothing is persisted that would allow resuming a session after restart. App restart = login required.
- Passwords are never stored in ViewModels or any long-lived object. The WPF `PasswordBox` value is read at submit time, passed to the command, and dropped. No password binding properties.

### 6.2 Idle auto-lock

- Default **10 minutes**, configurable **1–60 minutes** (`settings.manage`; stored in the `security` settings section, `DATABASE.md` §11). No "never" option.
- Activity = keyboard, mouse, touch, barcode scanner input to the app (via `InputManager` pre-processing).
- The app also locks immediately when Windows locks (`SystemEvents.SessionSwitch`) or the user presses the lock shortcut.
- Locking never interrupts an in-flight command: a running command (e.g. `CompleteSale`) completes, then the lock screen appears.
- The lock screen shows who is locked. Unlocking as the **same user** (password) resumes the session, including the cart (which is also mirrored to the crash-recovery draft, §6.6).

**Phase 4 implementation.** The idle timer (`IdleLockService`) measures idle time with the monotonic timestamp, so a wall-clock change neither triggers nor defers the lock; any keyboard, mouse or scanner input restarts it (Desktop `WpfUserActivityMonitor`); it is armed at sign-in with `security.idleLockMinutes` (clamped 1 to 60) and disarmed when the session ends. Locking (manual `Ctrl+L`, idle, or later the Windows session lock) calls `LockSessionCommand`, cancels every open and queued dialog (`DialogHostViewModel.CancelAll`), disables the shell's window shortcuts and replaces the window content with the unlock screen; the page behind it keeps its state. The unlock screen has no language toggle and offers "Sign in as someone else", which ends the session (`user.logged_out`) and returns to the sign-in screen. **[Win]:** the Windows session-lock trigger (`SystemEvents.SessionSwitch`) is not wired yet; the unlock screen's visual and focus behaviour and the activity monitor need Windows verification.

### 6.3 Explicit logout

Ends the session, clears the in-memory `UserSession`, discards UI state (a non-empty cart must first be completed or explicitly voided by its owner with `VoidCartCommand`, audited as `cart.voided` with the U12 metadata, §13.1, which also deletes the checkout draft). Audited as `user.logged_out`. An open `CashSession` is **not** closed by logout — it belongs to the drawer (see Cash module).

### 6.4 Switch cashier

- From the lock screen or a "Switch user" command, another user logs in; the previous session ends (audited `user.logged_out` reason=`switch_user`, then `user.logged_in`).
- If the previous user left a non-empty cart (it persists as their checkout draft, §6.6), the new user sees that it exists (owner, line count, approximate total, time) and cannot sell until it is resolved: the owner returns and continues it, or it is voided with `VoidCheckoutDraftCommand` (`sales.draft.void`, U13). It is never transferred to another cashier, so every sale's `cashier` is the person who rang it.
- The open CashSession continues; subsequent sales record the new cashier. Cash reconciliation remains per session; per-cashier breakdown comes from Sale.cashier.

### 6.5 Manager override and step-up re-authentication

**Manager override** (a user lacking a permission gets one-time approval from a user who has it):

1. The Application pipeline's Authorization behavior returns `AuthorizationResult.OverrideRequired(permission)` when the current user lacks the permission **and** the permission is in the *override-eligible* set (§7.2).
2. The UI shows the override dialog (approver username + password — no PIN in V1, D13 — and a reason field where configured).
3. `RequestOverrideCommand(permission, approverUsername, password, contextId)` (`[CommitsOnFailure]`, allowed in every license mode, `LICENSING.md` §6.2) verifies the approver's credentials (same hashing, lockout counts against the approver), checks the approver is active and holds the permission, and returns an in-memory **OverrideGrant** { GrantId, Permission, ApproverUserId, ContextId, ExpiresAt = now + 60 s, single-use }.
4. The original command is re-submitted carrying the `GrantId`. The Authorization behavior consumes the grant (must match permission and context, unexpired, unused).
5. The audit record of the command stores **both** `actor_user_id` (requester) and `approver_user_id`. Both the granted and the denied override attempts are audited (`override.granted` / `override.denied`).

Grants are never persisted, never reusable, and bound to one command instance (e.g. one discount on one line / one refund). An approver cannot approve for themselves via the override path (they would simply hold the permission).

**Phase 4 implementation.** `RequestOverrideCommand(permission, requestName, approverUsername, approverPassword)` returns `{grantId, kind, expiresAt}`. A grant is bound to its id, the permission, the requester and the **type name of the target command**; the target command implements `IGrantBearer` and is re-submitted with that `GrantId` (an architecture test requires `IGrantBearer` on every `[RequiresStepUp]` command and every command whose permission is override-eligible). A grant whose approver is the requester is a **step-up** grant and only satisfies `[RequiresStepUp]`; any other grant is an **override** grant and only admits a missing override-eligible permission. `AuthorizationBehavior` does not consume a grant for a command the license gate is about to block, and every grant is dropped when the session ends (logout or switch user). A missing step-up returns `Forbidden` `Auth.StepUpRequired` {Permission} (not a `permission.denied` row; the step-up attempt itself is audited `override.granted`/`override.denied`). Session gates: a locked session admits only `[AllowedWhileLocked]` requests (`Auth.SessionLocked`), and a user with a temporary password only `[AllowedBeforePasswordChange]` requests (`Auth.PasswordChangeRequired`) until `ChangeOwnPasswordCommand` succeeds.

**Step-up re-authentication** (current user holds the permission, but the action is high-impact): the user re-enters **their own** password; implemented with the same OverrideGrant mechanism with approver = current user. Required for:

| Action | Permission |
|---|---|
| Restore backup | `backup.restore` (+ UAC elevation, §9.4) |
| Create/disable/enable user, change role, reset another user's password | `users.manage` |
| Rebuild the inventory cache (`RebuildInventoryCacheCommand`) | `inventory.reconcile` |
| Change role permission sets | `roles.manage` |
| Import/replace license (`InstallLicenseCommand`; the first-run `InstallInitialLicenseCommand` has no user to re-authenticate, D5/R11) | `license.manage` |
| Change business/security settings (idle lock timeout, discount ceiling, currency, tax) | `settings.manage` |
| Change the backup destination (primary or secondary) | `settings.device.manage` |
| Regenerate Owner recovery code | `settings.manage` (Owner-reserved) |
| Bulk data export | `data.export` |
| Correct a product's average cost (`CorrectAverageCostCommand`, U14) | `inventory.cost.correct` (Owner-reserved) |

### 6.6 Checkout draft (crash recovery, U4; ownership U13; cancel audit U12)

- The active cart is mirrored to one `checkout_drafts` row (`ARCHITECTURE.md` §11.4, `DATABASE.md` §3.4). The draft contains product ids, quantities, entered discounts, the customer id, the cashier id and the session id. It contains **no payments, no tendered amounts, no prices or totals as truth, and no secrets**; it has no financial, stock or cash effect and no document number.
- **Ownership (U13):** a draft belongs to the cashier who created it. Only its owner can save, restore, continue or clear it; `SaveCheckoutDraftCommand` rejects a save over another user's draft. Any other signed-in user who opens the Register sees that the draft exists (owner name, line count, approximate total, time) and **cannot sell** until it is resolved. No ownership transfer and no "continue with approval" in V1.
- **Authorization** (one declaration per command, `ARCHITECTURE.md` §9.2):
  - `SaveCheckoutDraftCommand` and `GetCheckoutDraftQuery` require `sales.create` (only users who can sell build carts).
  - `ClearCartCommand` ("Cancel sale", F9) and `VoidCartCommand` are `[RequiresAuthenticatedUser]`, so discarding one's own cart is never blocked. Both act **only on the caller's own cart/draft** (`VoidCartCommand`: logout, switch user, own draft from a closed shift).
  - `VoidCheckoutDraftCommand` voids **another user's** draft and requires `sales.draft.void` (Owner, Manager; Cashier only through the manager-override dialog, which records the Manager as approver, §6.5).
- **Audit (U12, U13):** saving a draft and removing a single line are not audited (D17/U8). Cancelling a **non-empty** cart (`ClearCartCommand`) writes `cart.cancelled` in the same transaction that deletes the draft; clearing an empty cart is a no-op with no audit row. `VoidCartCommand` and `VoidCheckoutDraftCommand` write `cart.voided` (metadata §13.1).
- `yourpos_app` has full DML on `checkout_drafts` only because the table is not history (§9.3). Tampering with it directly (T6) can at most change what the next restored cart contains, which the cashier sees and `CompleteSale` re-prices.

---

## 7. Authorization

### 7.1 Enforcement

- Enforced in the Application pipeline: **Validation → Authorization → License policy → Unit of work → Handler → Audit** (baseline). Queries also pass Authorization.
- Every command/query declares its required permission(s) statically (attribute or interface member). A startup self-test (and a unit test) fails if any registered command/query lacks a declaration — **deny by default**.
- Data-scope rules (e.g. "Cashier sees own session's sales") are enforced in handlers/query filters, not in the UI.
- The UI hides or disables controls based on `ICurrentUser` permissions for usability only.
- Denials return a typed `Forbidden` result (no exception-driven flow); they are audited as `permission.denied` (rate-limited to one record per user+permission per minute to prevent log flooding).

### 7.2 Final role → permission matrix (V1)

Legend: **✓** granted · **O** not granted, but manager override available (§6.5) · **—** not granted, no override · **S** requires step-up re-auth even when granted.

| Permission | Owner | Manager | Cashier | Notes |
|---|:-:|:-:|:-:|---|
| `sales.create` | ✓ | ✓ | ✓ | |
| `sales.discount.apply` | ✓ | ✓ | ✓ | Up to the configured discount ceiling (default 10% per line / per sale; setting) |
| `sales.discount.override` | ✓ | ✓ | O | Discount above the ceiling. There is **no manual unit-price override** in V1 (U8); if one is added later it gets its own permission and audit event |
| `sales.receipt.reprint` | ✓ | ✓ | O | Retrying a receipt that **failed** to print right after sale completion is not a reprint (`PrintReceiptCommand`, audited `sale.receipt_print_retried`); a reprint is audited `sale.receipt_reprinted` |
| `sales.view` | ✓ | ✓ | ✓ | Cashier scope: sales of the current CashSession only |
| `sales.draft.void` | ✓ | ✓ | O | Void **another user's** checkout draft (`VoidCheckoutDraftCommand`, U13); audited `cart.voided` with `draftOwnerId` and `approverId`; allowed in every license mode. Voiding or cancelling one's **own** cart (`VoidCartCommand`, `ClearCartCommand`) needs no permission (§6.6) |
| `returns.create` | ✓ | ✓ | O | Refund = financial reversal; always audited with approver |
| `returns.view` | ✓ | ✓ | — | |
| `products.view` | ✓ | ✓ | ✓ | Cashier view excludes cost price |
| `products.manage` | ✓ | ✓ | — | Includes price changes and barcodes. The average cost is system-maintained (U7); its only manual path is the Owner-only correction `inventory.cost.correct` (U14) |
| `categories.manage` | ✓ | ✓ | — | |
| `inventory.view` | ✓ | ✓ | ✓ | Stock levels only |
| `inventory.adjust` | ✓ | ✓ | — | |
| `inventory.cost.correct` | ✓ S | — | — | Owner-reserved, not override-eligible. `CorrectAverageCostCommand` (U14): sets `products.average_cost` with a required reason; audited `product.cost_corrected`; writes no stock movement and never changes historical sale-line or movement cost; blocked in Restricted/Invalid |
| `inventory.reconcile` | ✓ S | — | — | Owner-reserved. `RebuildInventoryCacheCommand`: resets the stock cache to the ledger sum (`DATABASE.md` §7.4, R12); audited `inventory.cache_rebuilt`; blocked in Restricted |
| `suppliers.manage` | ✓ | ✓ | — | |
| `purchases.create` | ✓ | ✓ | — | |
| `purchases.view` | ✓ | ✓ | — | |
| `customers.view` | ✓ | ✓ | ✓ | |
| `customers.manage` | ✓ | ✓ | ✓ | Cashier can add/edit a customer at checkout; deactivation Manager+ (handler rule) |
| `expenses.create` | ✓ | ✓ | — | |
| `expenses.view` | ✓ | ✓ | — | |
| `expenses.void` | ✓ | ✓ | — | One-time void of a recorded expense (`VoidExpenseCommand`, D9); drawer-paid → `EXPENSE_VOID` cash movement |
| `expenses.categories.manage` | ✓ | ✓ | — | |
| `cash.session.open` | ✓ | ✓ | ✓ | |
| `cash.session.close` | ✓ | ✓ | ✓ | Cashier: sessions they opened; Manager/Owner: any |
| `cash.movement.create` | ✓ | ✓ | O | Cash in / cash out (drawer expense payouts go through `expenses.create`) |
| `cash.drawer.open` | ✓ | ✓ | O | Manual Open drawer (F11, `OpenDrawerCommand`, U5/U11) with a reason code (`GIVE_CHANGE`, `CASH_CHECK`, `CORRECTION`, `OTHER`; `OTHER` requires a note); audited `cash_drawer.opened`. Available **only while the cash drawer is enabled** (U10; otherwise hidden and `Hardware.CashDrawerDisabled`); allowed in Restricted only while the drawer is enabled. The automatic post-commit opening after a cash sale or cash refund (`TriggerCashDrawerCommand`, `[RequiresAuthenticatedUser]`) needs no separate permission and writes no audit row: the `sale.completed` / `sale.refunded` record covers it |
| `cash.session.view` | ✓ | ✓ | ✓ | Cashier scope: current session; expected-cash figure hidden until counted (blind close) |
| `reports.view` | ✓ | ✓ | — | |
| `reports.profit.view` | ✓ | ✓ | — | Cost/profit figures |
| `dashboard.view` | ✓ | ✓ | — | |
| `users.manage` | ✓ S | ✓ S | — | Manager: **Cashier accounts only** (§7.3) |
| `roles.manage` | ✓ S | — | — | Owner-reserved |
| `settings.manage` | ✓ S | — | — | Business settings stored in the DB (store profile, currency, tax, receipt header/footer, discount ceiling, idle lock, inventory defaults incl. `inventory.allow_negative_stock`) (D12) |
| `settings.device.manage` | ✓ | ✓ | — | Machine-local settings (D12): **Settings → Hardware** (receipt printer and cash drawer enable switches, printer name/paper width, drawer connection `ThroughReceiptPrinter`/`Direct` and pulse, scanner timing, sounds, diagnostics `TestPrintCommand` / `TestCashDrawerCommand`; U10), receipt layout, backup folder/schedule/retention; allowed in Restricted. Backup-destination change requires step-up |
| `audit.view` | ✓ | ✓ | — | |
| `backup.create` | ✓ | ✓ | — | Also `ValidateBackupCommand`. The scheduled and the automatic session-close backups run under `SystemPrincipal` (`[SystemOperation]`, `ARCHITECTURE.md` §9.2, R5), regardless of who is logged in |
| `backup.restore` | ✓ S | — | — | Owner-reserved; + UAC |
| `license.view` | ✓ | ✓ | — | Expiry banners are shown to all users regardless |
| `license.manage` | ✓ S | — | — | Owner-reserved |
| `data.export` | ✓ S | ✓ S | — | |

**Additions to the baseline permission codes (Phase 0 decisions and owner decisions):** `expenses.void` (D9), `settings.device.manage` (D12), `inventory.reconcile` (R12), `cash.drawer.open` (U5), `sales.draft.void` (U13) and `inventory.cost.correct` (U14). This matrix is the **single canonical permission list**; every code used in any document must appear here, and `DATABASE.md` §10 seeds exactly these codes. Data-scope rules are expressed as handler rules above, not as new codes. **Cost visibility (Phase 5):** average cost, movement unit cost and stock value are returned by the Application queries only to users holding `products.manage` or `reports.profit.view` (Owner and Manager by default); for everyone else (the Cashier) the queries return no cost at all (`CostVisibility`, enforced in the query handlers, never only in the UI). Anonymous (no permission, pre-login) operations: `LoginCommand`, `CreateInitialOwnerCommand` (only while no users exist), `RecoverOwnerPasswordCommand` (Owner recovery-code flow), `InstallInitialLicenseCommand` (only while no users exist, checked by its handler under the setup lock; R11), `GetLicenseStatusQuery`, `GetDeviceRequestCodeQuery`, `GetSignInContextQuery` (Phase 4: whether first-run setup is required, the store's default UI language and the store name; needed by the login screen before anyone signs in), `CheckDatabaseHealthQuery` (the startup database check, before any user exists; returns check categories only, never connection details) and `GetDisplaySettingsQuery` (store name, default language and money format, needed to draw the startup and login screens; read-only, non-sensitive). An architecture test keeps the anonymous set to this list. `InstallLicenseCommand` always requires `license.manage` + step-up. The **system principal** is not an anonymous path: it exists only for `[SystemOperation]` commands started by the scheduler or by the session-close hook, never from UI input (`ARCHITECTURE.md` §9.2).

### 7.3 Role and account invariants

- V1 roles are the three seeded system roles. `roles.manage` lets the Owner adjust the permission sets of **Manager** and **Cashier** only.
- The **Owner role is immutable**: always has every permission; cannot be deleted, renamed or edited.
- **Owner-reserved permissions** (`roles.manage`, `backup.restore`, `license.manage`, `settings.manage`, `inventory.reconcile`, `inventory.cost.correct`) can never be granted to another role.
- **At least one active Owner must always exist.** Disabling, demoting, or locking-by-admin the last active Owner is rejected by the handler **and** by a DB constraint trigger (defense in depth; see §17).
- Users are never hard-deleted (history references them); they are disabled.
- **Manager hierarchy rule:** a Manager with `users.manage` may create, disable, enable, unlock and reset passwords of **Cashier** accounts only, and may not assign any role other than Cashier. Only an Owner manages Manager and Owner accounts.
- A user cannot disable themselves or change their own role.
- Password resets by an admin issue a temporary password that must be changed at next login.
- **Restricted (and Invalid) license mode** (D6): `users.manage` is limited to **reset password, unlock, and disable** (`ResetUserPasswordCommand`, `UnlockUserCommand`, `DisableUserCommand`; security hygiene and incident response). Create user (`CreateUserCommand`), enable user (`EnableUserCommand`) and role changes (`UpdateUserCommand`) are blocked. `roles.manage` is blocked. The full Restricted allow/block list is `LICENSING.md` §6.2. Login is always possible, so the Owner can always renew; a forgotten Owner password uses the recovery code (§5.5).

---

## 8. Input Validation

- Every command has an Application-layer validator run by the Validation pipeline behavior (library choice per `ARCHITECTURE.md`). Validators enforce: required fields, string length ≤ DB column length, trimming and NFC normalization, numeric ranges (quantity > 0, prices ≥ 0, discount ≤ line amount, money scale ≤ currency minor units), enum membership, barcode character set/length, date ranges.
- Domain invariants are additionally enforced by Domain entities; DB constraints (`CHECK`, FK, unique) are the last line (`DATABASE.md`).
- **Untrusted files** (B5): license file, backup file/manifest, any future import. Hard size limits, strict parsers (no permissive fallback), reject unknown versions, no deserialization of arbitrary types (System.Text.Json with explicit types only; never `BinaryFormatter`/type-name handling).
- **Export (CSV)**: values starting with `=`, `+`, `-`, `@`, tab or CR are prefixed with `'` to prevent spreadsheet formula injection. Exported files are written only to a user-chosen location.
- **Receipt printing**: all user-controlled text (product names, store info, footer, customer names) is stripped of C0/C1 control characters before being embedded in ESC/POS output.

## 9. PostgreSQL Hardening

### 9.1 Instance

YourPOS installs and owns a **dedicated PostgreSQL instance** (it never reuses a customer's existing PostgreSQL). Settings written by the installer and re-asserted by repair:

```text
listen_addresses = 'localhost'        # 127.0.0.1 and ::1 only
port = <5432 or first free port>      # see DEPLOYMENT.md §5.3
password_encryption = scram-sha-256
unix_socket_directories = ''          # no Unix-socket connections on Windows
ssl = off                             # loopback only; see note
log_connections = on
log_disconnections = on
log_min_error_statement = error
log_parameter_max_length_on_error = 0 # never log bind values
```

`ssl = off` is acceptable because traffic never leaves the loopback interface; enabling TLS would add certificate management without protecting against any in-scope threat (a local attacker able to sniff loopback already has the credential file). Revisit for multi-terminal.

### 9.2 pg_hba.conf (complete file)

```text
# TYPE  DATABASE   USER                                       ADDRESS        METHOD
host    yourpos    yourpos_app,yourpos_backup                 127.0.0.1/32   scram-sha-256
host    yourpos    yourpos_app,yourpos_backup                 ::1/128        scram-sha-256
host    all        yourpos_owner                              127.0.0.1/32   scram-sha-256
host    all        yourpos_owner                              ::1/128        scram-sha-256
host    all        postgres                                   127.0.0.1/32   scram-sha-256
host    all        postgres                                   ::1/128        scram-sha-256
```

`yourpos_owner` is allowed on `all` databases because restore and test restore work in scratch databases (`yourpos_restore_<ts>`, `yourpos_verify_<ts>`, `BACKUP-RESTORE.md`); its credential is admin-only (§10). No `trust`, `password`, `md5`, `local`, `replication`, `samenet` or `0.0.0.0/0` entries. Repair overwrites this file with the template. A startup health check (Infrastructure) warns the Owner if it detects non-template settings it can read.

### 9.3 Roles and privileges

| Role | Login | Purpose | Privileges | Used by |
|---|---|---|---|---|
| `postgres` (superuser) | yes | Instance administration only | superuser | Installer / maintenance verbs only. **Never by the app.** |
| `yourpos_owner` | yes | Owns DB and all objects; runs migrations; restore | Owner of `yourpos` DB and schema `pos`; not superuser, `NOCREATEROLE`, `CREATEDB` (restore into a new database / test restores), member of `pg_signal_backend` (restore ends leftover app sessions) | Installer, upgrader (migration bundle), elevated maintenance mode (restore, `upgrade-db`, test restore) |
| `yourpos_app` | yes | Runtime DML (least privilege) | `CONNECT`; `USAGE` on schemas `pos` and `ext` (`ext` holds `pg_trgm`, `DATABASE.md` §2.1); per-table DML exactly as in `DATABASE.md` §5 (append-only tables `SELECT, INSERT`; master data `SELECT, INSERT, UPDATE`, no DELETE; `DELETE` only on `barcodes`, `role_permissions`, `checkout_drafts`; `document_counters`: `SELECT` + column-level `UPDATE (next_number)` only); `USAGE, SELECT` on sequences; **no DDL, no TRUNCATE, no REFERENCES/TRIGGER** | `YourPOS.exe` runtime |
| `yourpos_backup` | yes | `pg_dump` | member of `pg_read_all_data`; nothing else | Every backup kind (manual, scheduled task, session-close, pre-upgrade, pre-restore) (D8) |

Requirements on `DATABASE.md` (Database agent owns the exact SQL):

- `REVOKE ALL ON DATABASE yourpos FROM PUBLIC`; `REVOKE ALL ON SCHEMA pos FROM PUBLIC` (and on `public`).
- **Append-only tables** — `yourpos_app` gets `SELECT, INSERT` only (no `UPDATE`, `DELETE`, `TRUNCATE`): `sales`, `sale_items`, `payments`, `stock_movements`, `cash_movements`, `audit_logs`, `returns`, `return_items`, `purchases`, `purchase_items`. Prefer a design where completed sales are inserted once, complete, in the `CompleteSale` transaction (no UPDATE needed). If any column on these tables genuinely needs updating, grant **column-level** `UPDATE` on that column only and document why.
- `expenses`: `SELECT, INSERT` plus column-level `UPDATE` on the three void columns only; trigger `trg_expenses_void_once` allows one void (D9, D10).
- `cash_sessions`: UPDATE allowed while open; trigger `trg_cash_sessions_guard` (BEFORE UPDATE OR DELETE) rejects any change once the session is closed.
- `users`: no `DELETE` for `yourpos_app`.
- `document_counters` (gapless numbering, U2): `SELECT` plus **column-level** `UPDATE (next_number)` only; no `INSERT`/`DELETE`. The app cannot create, delete or re-prefix a counter; moving `next_number` backwards directly (T6) would make a new document collide with the unique number constraint, and any mismatch is reported by the document-number reconciliation check (`DATABASE.md` §6).
- `checkout_drafts` (crash-recovery cart, U4): `SELECT, INSERT, UPDATE, DELETE`. It is transient state, not financial history (§6.6).
- `document_number_retirements` (U2-R): `SELECT` only for `yourpos_app`; rows are inserted solely by the elevated restore routine as `yourpos_owner` (`BACKUP-RESTORE.md` §6). The app cannot fabricate an "explained" gap.
- **Enforcement model (D10):** append-only rules are enforced **by privileges**, verified by the CI grant-matrix test below. Triggers are used **only** for state-dependent rules: closed CashSession frozen, expense void-once, and at-least-one-active-Owner. There are no UPDATE/DELETE-rejecting triggers on append-only tables; `yourpos_owner` (admin-only credential) can modify them, consistent with §4.1.
- Owner invariant trigger `trg_users_owner_invariant`: after any change to `users` role assignment or active flag, `≥ 1` active Owner must exist (deferred constraint trigger).
- **Default privileges fail closed (R6):** `ALTER DEFAULT PRIVILEGES FOR ROLE yourpos_owner IN SCHEMA pos` grants `yourpos_app` **`SELECT` only** on new tables (and `USAGE, SELECT` on new sequences). Every write privilege (`INSERT`, `UPDATE`, column-level `UPDATE`, `DELETE`) is granted explicitly per table. A table whose grants were forgotten is therefore read-only for the app, never writable. This matches `DATABASE.md` §13.
- **Canonical grants (R7):** all of the above lives in one versioned, idempotent `grants.sql` (`DATABASE.md` §13.1), run as `yourpos_owner` after every migration bundle and after every restore (before the swap). Migrations do not issue grants themselves.
- An integration test enumerates all tables with `has_table_privilege('yourpos_app', ...)` and asserts the expected privilege matrix — a new table without a declared classification fails the test.

### 9.4 Credentials

- All three YourPOS role passwords and the `postgres` superuser password: **32 random bytes from `RandomNumberGenerator`, Base64url-encoded**, generated at install; never displayed, never logged, never hardcoded, different per installation.
- Operations requiring `yourpos_owner` or `postgres` run **elevated**: install, upgrade/migrations, repair, credential rotation, restore, `reset-owner`. For restore, the unelevated app performs the permission check + step-up, then relaunches the same signed executable elevated with a maintenance verb (`YourPOS.exe --maintenance restore`); the elevated process re-authenticates the Owner itself (it never trusts the unelevated caller) before proceeding. **Resolved (D14):** it is a maintenance mode of the same executable; there is no separate tool. The same mechanism serves `upgrade-db`, `rotate-credentials` and `reset-owner`.
- **Windows Firewall**: the installer creates no inbound rule for the PostgreSQL port or the app. Repair verifies no YourPOS-created inbound rule exists.

---

## 10. Credential Storage (DPAPI)

**Decision: DPAPI with `DataProtectionScope.LocalMachine` + restrictive NTFS ACLs.**

- `CurrentUser` scope is unworkable: the installer runs elevated (often as a different, admin account) and must write the credentials; the app may run under any of several standard Windows accounts; a Windows profile reset would lose the key.
- `LocalMachine` means any process on the machine can decrypt the blob, so **the NTFS ACL is the real access control**; DPAPI adds protection against casual copying to another machine. Additional optional entropy is a fixed app-specific constant (domain separation, not a secret).
- Honest limit: DPAPI LocalMachine keys can be recovered offline from a stolen disk (SYSTEM hive + LSA secrets). Only BitLocker protects the disk at rest.

Files under `%ProgramData%\YourPOS\config\`:

| File | Content | ACL |
|---|---|---|
| `connection.json` | Host, port, database name — **no secrets** (installer-owned) | SYSTEM, Administrators: Full; Users: Read |
| `appsettings.machine.json` | Machine-local settings (`Hardware` section: receipt printer and cash drawer enable flags and connection, U10; receipt layout, scanner timing, backup folder/schedule/retention, log level) — **no secrets** | SYSTEM, Administrators: Full; Users: Modify (the app writes it via `UpdateMachineSettingsCommand`, `settings.device.manage`). Installer pre-creates it; the app overwrites it in place (flush + fsync) because Users cannot create files in `config\` |
| `db-app.cred` | `yourpos_app` password (DPAPI blob) | SYSTEM, Administrators: Full; Users: Read |
| `db-backup.cred` | `yourpos_backup` password | SYSTEM, Administrators: Full; Users: Read |
| `db-owner.cred` | `yourpos_owner` password | SYSTEM, Administrators: Full only |
| `db-superuser.cred` | `postgres` password | SYSTEM, Administrators: Full only |

The `config` directory has inheritance disabled; Users cannot create files in it and can modify only `appsettings.machine.json`. Blobs carry a small versioned header (format version, created-at) so rotation and format changes are detectable.

**Rotation:** the elevated maintenance verb `rotate-credentials` (also offered by installer repair) generates new passwords, runs `ALTER ROLE ... PASSWORD` as `postgres`, then atomically replaces the blobs (write temp + `File.Replace`). Recommended after a technician had admin access, after suspected compromise, or after restoring the machine from an image. Rotation is logged (file log) and audited when the DB is reachable. No scheduled automatic rotation in V1 (no benefit against in-scope threats).

Connection strings are assembled in memory by Infrastructure from `connection.json` + the decrypted password; they are never written to disk or logs.

---

## 11. Data Access Safety

- All data access through EF Core (parameterized). The UI never touches `DbContext` or SQL (CLAUDE.md §5).
- Raw SQL (reports, bulk queries) only via `FromSql`/`SqlQuery`/`ExecuteSql` with **interpolated parameters** (EF converts to parameters) or `NpgsqlCommand` with `NpgsqlParameter`. `FromSqlRaw`/`ExecuteSqlRaw` with concatenated or interpolated user input is forbidden; EF analyzer diagnostics (e.g. EF1002) are **errors** in the build.
- Dynamic sort/filter columns use a whitelist mapping from an enum to column expressions — never user-supplied identifiers.
- EF Core `EnableSensitiveDataLogging()` and `EnableDetailedErrors()` are **never** enabled in Release builds (compile-time guarded). Npgsql `Include Error Detail` is off in Release.
- Financial commands run in a single transaction (baseline transaction boundaries).

## 12. Logging Safety

Serilog, structured, rolling files in `%ProgramData%\YourPOS\logs` (baseline).

**Never logged:** passwords (including failed-login input and override passwords), recovery codes, password hashes, DB passwords or full connection strings, DPAPI plaintext, license signatures/keys and anti-rollback internals beyond status, full request/command payloads.

Mechanisms:
- Sensitive values are carried in a `SensitiveString`-style wrapper whose `ToString()` and Serilog destructuring return `"***"`; `Destructure.ByTransforming<...>` rules registered for credential-bearing types.
- Commands are logged by **type name + correlation id + entity ids**, never by destructuring the command object (`{@Command}` is prohibited; enforced by code review and a unit test that serializes each command type through the logging configuration and asserts no marked property appears).
- Connection strings are logged only via a sanitizer (NpgsqlConnectionStringBuilder with Password removed).
- Personal data (customer names, phones) is logged by id only.
- Exceptions: stack traces go to logs, never to the UI (CLAUDE.md §33). Exception messages from Npgsql may contain SQL but not parameter values (settings above).
- Crash handling: do not enable full user-mode memory dumps by default (they contain decrypted credentials).

**Retention & ACL:** daily rolling, 20 MB per-file cap, 30 files retained (≈30 days). `logs` directory: SYSTEM/Administrators Full; Users: Modify (the app must write). Logs are diagnostic, not evidence; the authoritative trail is the audit log in the DB.

## 13. Audit

### 13.1 Security-relevant events (in addition to business events in CLAUDE.md §27)

All audit event types follow one convention, `<entity>.<past_tense_action>`: singular lower-snake entity, one dot, lower-snake past-tense action (`DATABASE.md` §3.10 enforces the shape with a CHECK).

| Event type | When |
|---|---|
| `user.logged_in` / `user.login_failed` | Every attempt. Failed attempts record the attempted username **only if it matches an existing user**; otherwise `unknown_user` with no text (users sometimes type passwords into the username field). `user.login_failed` is committed even though the command fails (R4) |
| `user.logged_out` (reason: explicit/switch_user/idle/forced) | |
| `session.locked` / `session.unlocked` (app lock screen, `LockSessionCommand` / `UnlockSessionCommand`) | |
| `user.locked_out` / `user.unlocked` | Lockout triggered by failed attempts; lockout cleared by `UnlockUserCommand` |
| `user.password_changed` / `user.password_reset` | |
| `recovery_code.used` / `recovery_code.use_failed` / `recovery_code.regenerated` | |
| `user.initial_owner_created` | |
| `user.created` / `user.disabled` / `user.enabled` / `user.role_changed` | |
| `user.updated` | Display name / preferred language changed by user management (`UpdateUserCommand`); metadata lists the changed fields (Phase 4) |
| `role.permissions_changed` | old/new permission sets |
| `permission.denied` | rate-limited (§7.1) |
| `override.granted` / `override.denied` | requester + approver + permission |
| `setting.changed` | key, old/new value (secrets excluded) |
| `license.imported` / `license.mode_changed` / `license.clock_rollback_suspected` / … | full list in `LICENSING.md` §12 |
| `backup.created` / `backup.failed` / `backup.restored` / … | full list in `BACKUP-RESTORE.md` §8 |
| `data.exported` | export type, row count, destination file name (not full path contents) |
| `credential.rotated` / `user.owner_reset` | maintenance verbs `rotate-credentials` / `reset-owner`, when DB reachable |
| `cart.cancelled` | Cancel sale on a **non-empty** cart (`ClearCartCommand`, U12), in the transaction that deletes the draft; actor = the cashier, timestamp from `IClock`. Metadata `{cartId, itemCount (lines), quantityTotal, approxTotal, currency, reasonCode?}`; `approxTotal` is the cart total as displayed (not re-priced). An empty cart writes nothing. Removing a single line is not audited (D17/U8) |
| `cart.voided` | Own cart voided on logout/switch user (`VoidCartCommand`) or another user's draft voided (`VoidCheckoutDraftCommand`, `sales.draft.void`, U13). Metadata: the `cart.cancelled` fields plus `draftOwnerId` and `approverId?` (Manager when voided through override) |
| `sale.receipt_reprinted`, `sale.receipt_print_retried`, `return.receipt_print_retried` | |
| `cash_drawer.opened` | Manual Open drawer (`OpenDrawerCommand`, `cash.drawer.open`, U5/U11) and Test drawer (`TestCashDrawerCommand`, `settings.device.manage`, U10). Metadata `{reasonCode, note?, sessionId?, outcome, approverId?}`; `reasonCode` ∈ `GIVE_CHANGE`, `CASH_CHECK`, `CORRECTION`, `OTHER` (note required, 3–200 characters) or the system-only `HARDWARE_TEST` (Test drawer; never offered in the dialog). The automatic post-sale opening (`TriggerCashDrawerCommand`) is not audited separately; Test print is not audited |
| `product.cost_corrected` | Owner-only average-cost correction (`CorrectAverageCostCommand`, `inventory.cost.correct`, U14). Metadata `{productId, oldAverageCost, newAverageCost, quantityOnHand, reason}` |
| `inventory.cache_rebuilt` | `RebuildInventoryCacheCommand` (R12) |

System-initiated events (scheduled and session-close backups) are written with `user_id = NULL` and `metadata.actor = "system"` under `SystemPrincipal` (`ARCHITECTURE.md` §9.2, R5).

### 13.2 Fields

`id` (UUIDv7), `occurred_at` (timestamptz UTC, from `IClock`), `event_type` (dotted lower-snake code), `outcome` (`SUCCESS`/`FAILURE`/`DENIED`), `user_id` (the actor; nullable for pre-login/system), `approver_user_id` (nullable), `session_id`, `entity_type`, `entity_id`, `metadata` (jsonb, redacted — no secrets, no passwords, no full personal data blobs; keys matching the logging redaction vocabulary or containing `Hash` are masked at every nesting depth by `AuditMetadataSerializer`), `correlation_id`. Exact schema in `DATABASE.md` §3.10. (A `machine_name`/terminal column is a multi-terminal addition, not V1.)

### 13.3 Write rules

- Successful commands: audit row in the **same transaction** as the change (baseline).
- Failures/denials (login failed, permission denied, override denied, command failed after validation): written in a **separate short transaction** so the rollback of the business transaction does not erase the evidence.
- **Security counters and their failure audit** (`LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand`, `RecoverOwnerPasswordCommand`, all `[CommitsOnFailure]`): the counter update and the failure row are written together through `ISecurityCounterWriter` in their own committed transaction, regardless of the command's `Result` (`ARCHITECTURE.md` §9.2, R4).
- Audit writes happen via the Application-layer `IAuditTrail` port (`ARCHITECTURE.md` §9.3); handlers do not hand-craft audit SQL.

### 13.4 Integrity — decision: no hash chain in V1

`audit_logs` is protected by: `yourpos_app` INSERT/SELECT-only privileges (verified by the CI grant-matrix test, D10) and UUIDv7 ordering. **A cryptographic hash chain is not implemented in V1**: the only actors able to bypass the privilege model (holders of `yourpos_owner`/superuser, i.e. OS admins) could also recompute an unkeyed chain, and any chain key would have to live on the same machine, readable by the same admin. The chain would add complexity and a false sense of tamper-evidence without defending against an in-scope actor. Revisit when (a) multi-terminal introduces a server that could hold a key out of the client's reach, or (b) a regulatory requirement for fiscal tamper-evidence applies to a target market. Gapless invoice numbering (U2, `DATABASE.md` §6) is in V1; fiscal tamper evidence is not, unless the accountant's go-live review (`DEPLOYMENT.md` §13) finds the target market requires it.

Audit rows are stored language-neutral (event codes and raw values) and displayed in the viewer's language (U1).

`audit.view` provides read-only viewing and filtering; there is no audit edit/delete function in the application.

## 14. Backup Security

(Mechanics are owned by `BACKUP-RESTORE.md`; this section states the security requirements.)

### 14.1 What a backup contains
All business data, customer personal data, the audit log and **user password hashes**. Treat every backup as the most sensitive file on the machine.

### 14.2 Location and ACLs
- Default: `%ProgramData%\YourPOS\backups`. ACL: SYSTEM/Administrators Full; Users: Modify (the app, running as the Windows user, writes the dump). Known limit: any Windows user can copy backups (consistent with §4.2).
- Configurable primary and secondary destination (USB/external drive) — `settings.device.manage` (Owner, Manager; D12), step-up.
- `pg_dump` runs as `yourpos_backup`; password supplied via the `PGPASSWORD` environment variable **of the child process only** (never on the command line, where it would be visible in process listings), or a temp `pgpass` file with a user-only ACL deleted immediately after use.

### 14.3 Encryption — decision: deferred beyond V1 (confirmed by the owner, U6)
V1 backups are **not encrypted by the application**, and no custom cryptography is added for them. Reason: in an offline product the only key options are (a) a user passphrase — a forgotten passphrase makes every backup unrecoverable, which for a small shop is a worse and more likely outcome than backup theft; or (b) a DPAPI/machine key — useless precisely when a backup is needed (dead or replaced PC). Mitigation in V1: recommend BitLocker on the system drive and BitLocker To Go on backup drives, and keep external backup drives in secure storage (locked away, one copy off-site); the installer checks BitLocker on the system drive (`DEPLOYMENT.md` §6) and the backup UI shows a one-line warning that backups contain all business data. Future (after V1): optional passphrase-encrypted *export copy* (AES-256-GCM, key via PBKDF2-SHA256 600k) with explicit "if you lose this passphrase the backup cannot be restored" confirmation.

### 14.4 Restore validation (defensive)
Restore requires `backup.restore` (Owner-reserved), step-up re-auth, and UAC elevation (§9.4, D14). It is blocked in Restricted/Invalid license modes (D7, `LICENSING.md` §6.3). Before touching the live DB:
1. **Manifest check:** a YourPOS backup is a dump plus a manifest (format marker `YourPOS-Backup`, manifest version, app version, EF migration id / schema version, created-at UTC, SHA-256 of the dump). Missing/unknown manifest → reject.
2. **Integrity:** recompute SHA-256 (detects corruption; not tamper-proof — any party able to write the file can recompute it; authenticity rests on the Owner choosing the file).
3. **Compatibility:** backup schema version must be ≤ the app's latest known migration; a backup from a newer app version is rejected. Older backups are restored then migrated forward.
4. **Structure:** `pg_restore --list` must succeed and contain only expected object types (no `CREATE EXTENSION` — the dump is `--schema=pos` only, and `pg_trgm` in schema `ext` is created by the restore routine itself, never taken from the dump; no `FUNCTION ... LANGUAGE c`, no roles, no objects outside schema `pos`).
5. **Safety backup:** a fresh backup of the current DB is taken first; restore proceeds into a new temporary database, is validated, then swapped (details in `BACKUP-RESTORE.md`).
6. Restore runs as `yourpos_owner` (never `postgres`) with `--no-owner --no-acl` and a TOC list that omits every function, procedure and trigger in the dump (R14). Before `pg_restore`, the routine creates schema `ext` and `pg_trgm` in the scratch DB (R2). After the migrations have brought the schema forward, and **before the swap**, it runs `routines.sql` (drops all functions/triggers in `pos`, re-creates the canonical ones shipped with the app) and `grants.sql` (§9.3, `DATABASE.md` §13.1–13.2).
7. **Anti-rollback state is never lowered by a restore** (`LICENSING.md`): restore never reads or writes `%ProgramData%\YourPOS\license` or `\state` and forces a license re-check afterwards (D14).
8. After restore: all sessions end; everyone logs in again (the user table may have changed); `backup.restored` is audited into the restored DB and written to the file log.

## 15. Filesystem

| Location | Contents | ACL (non-inherited from parent where noted) |
|---|---|---|
| `%ProgramFiles%\YourPOS\` | App binaries, PostgreSQL binaries incl. `pg_dump`/`pg_restore` (`pgsql\`), EF migration bundle | Default Program Files ACL: Users Read & Execute; admin write only |
| `%ProgramData%\YourPOS\config\` | §10 | Inheritance disabled; per-file ACLs in §10 |
| `%ProgramData%\YourPOS\logs\` | App logs | SYSTEM/Admins Full; Users Modify |
| `%ProgramData%\YourPOS\backups\` | Dumps + manifests | SYSTEM/Admins Full; Users Modify |
| `%ProgramData%\YourPOS\license\` | License file, marker M3 | Per `LICENSING.md` §8.2 (installer pre-creates files, Administrators-owned; Users: create/write, no delete) |
| `%ProgramData%\YourPOS\state\` | Anti-rollback marker M1, `install.key` | Per `LICENSING.md` §8.2 (same pattern) |
| `HKLM\SOFTWARE\YourPOS\State` (registry) | Anti-rollback marker M2 | Per `LICENSING.md` §8.2 (Users: Query/Set value; no delete, no WRITE_DAC); created by the installer (D15) |
| `%ProgramData%\YourPOS\pgdata\` | PostgreSQL cluster | SYSTEM/Admins Full; PostgreSQL service SID Full; **no Users access** |
| `%ProgramData%\YourPOS\pglog\` | PostgreSQL server logs | SYSTEM/Admins Full; service SID Modify |

Rules: the app never writes to its install directory; no plugin/DLL loading from writable locations; `%ProgramData%` subfolders are never on the DLL search path; `psql.exe` and other unneeded client tools are **not shipped** (only `postgres`, `pg_ctl`, `initdb`, `pg_dump`, `pg_restore`, required DLLs) — this does not stop a determined user (§4.2) but removes the convenient tool. Per-user settings (window layout) may use `%LocalAppData%\YourPOS` and must contain no secrets.

**Code signing (recommendation, strongly advised before first customer release):** Authenticode-sign all shipped `.exe`/`.dll` produced by us, the MSI(s) and the bootstrapper, with SHA-256 digests and RFC 3161 timestamping, using an OV/EV certificate or Azure Trusted Signing. Signing keys live in the vendor's build/signing environment, never in the repository. Signature makes UAC prompts trustworthy for the maintenance elevation (§9.4) and reduces SmartScreen friction.

## 16. Secrets in Source Control and Supply Chain

### 16.1 Secrets
- The repository contains **no secrets**: no passwords, connection strings with passwords, certificates with private keys, signing keys, or real license files. Dev/test credentials are generated per run (Testcontainers) or come from user secrets / environment variables.
- The license **private signing key** never exists in the repository, the customer app, the installer, the customer DB, or logs (`LICENSING.md` owns key handling).
- `.gitignore` MUST include at least:
  ```gitignore
  *.pfx
  *.p12
  *.pem
  *.key
  *.snk
  *.cred
  *.lic
  **/secrets/
  **/*.private.*
  appsettings.*.local.json
  .env
  .env.*
  !.env.example
  *.backup
  *.dump
  pgdata/
  ```
- CI runs a secret scanner (e.g. gitleaks) on every push; findings fail the build.

### 16.2 Dependencies
- NuGet **Central Package Management** (`Directory.Packages.props`) with exact versions; `RestorePackagesWithLockFile=true` and `packages.lock.json` committed; CI restores with `--locked-mode`.
- **Package source mapping** to nuget.org only.
- NuGet Audit enabled (`NuGetAudit=true`, `NuGetAuditMode=all`); vulnerability warnings NU1901–NU1904 treated as errors for moderate and above. Quality gate also runs `dotnet list package --vulnerable --include-transitive` and fails on any finding.
- New dependencies require: license check (no copyleft/commercial surprises — cf. MediatR decision), maintenance status, and Project Lead approval.
- PostgreSQL binaries: pinned version, downloaded from the official EDB distribution, **SHA-256 verified** against a hash committed in the repo during the installer build. Track PostgreSQL minor releases (quarterly) and security advisories; ship minor updates via YourPOS updates.
- .NET is published self-contained (`DEPLOYMENT.md`), so .NET security patches reach customers only through our releases: each release uses the latest patched .NET 10 SDK/runtime.
- Optional (recommended): CycloneDX SBOM generated per release.

## 17. Cross-document Requirements

| To | Requirement |
|---|---|
| `DATABASE.md` | Role model and privilege matrix (§9.3); append-only table list; triggers only for closed cash sessions, expense void-once, ≥1 active Owner (D10); `users` columns `password_hash text`, `failed_login_count`, `locked_until`, `last_failed_login_at`, `must_change_password`, `is_active`; case-insensitive username uniqueness; recovery-code hash storage (`owner_recovery`); audit columns (§13.2); privilege integration test; seed `sales.draft.void` and `inventory.cost.correct` (§7.2); audit event types `cart.cancelled` and `product.cost_corrected` (§13.1) |
| `BACKUP-RESTORE.md` | `yourpos_backup` role for dumps (D8); password not on command line; manifest fields; restore validation steps and elevated maintenance mode (§14.4, D14); `--no-owner --no-acl`, function/trigger-free TOC, `routines.sql` + `grants.sql` before swap (R14, R7); `ext` + `pg_trgm` created before `pg_restore` (R2); system-principal audit of scheduled backups (R5) |
| `ARCHITECTURE.md` | Pipeline order, deny-by-default permission declaration, OverrideGrant mechanism, `ICurrentUser`, `IPasswordHasher`, `IAuditTrail`; maintenance verbs requiring elevation (§9.4); draft ownership and `VoidCheckoutDraftCommand` (§6.6, U13); optional hardware (`IHardwareProfile`, `ICashDrawer`, `TriggerCashDrawerCommand` authorization, U10) |
| `LICENSING.md` | Restricted-mode behavior of `users.manage` (§7.3, D6); `InstallLicenseCommand` authorization (D5); ACLs of `license\` and `state\`; anti-rollback never lowered by restore |
| `DESIGN-SYSTEM.md` | Login, lock screen, override dialog, step-up dialog, recovery-code display screens; other-user draft prompt (U13); Open drawer reason dialog (U11) |
| `DEPLOYMENT.md` | Provisioning of roles/credentials/ACLs/pg_hba, license/state pre-creation, HKLM state key, scheduled backup task (D15) (written by this agent) |

## 18. Security Testing Checklist per Phase

| Phase | Checks |
|---|---|
| 1 Foundation | `.gitignore` present; secret scanner in CI; CPM + lock files + NuGet audit as errors; Serilog redaction wrapper + unit test; Release build guard against `EnableSensitiveDataLogging` |
| 2 Persistence | Privilege matrix integration test (§9.3) over migrations + `grants.sql`, including `document_counters` (column-level `UPDATE (next_number)` only) and `checkout_drafts` (full DML); default privileges grant `SELECT` only (fail closed); UPDATE/DELETE on append-only tables denied to `yourpos_app` by privileges; state-dependent triggers (closed session, expense void-once, ≥1 active Owner); app connects as `yourpos_app` only; connection string never logged; raw SQL analyzer errors on |
| 3 Shell | Idle-lock timer and Windows-lock hook; no password properties in ViewModels |
| 4 Identity | Hash format round-trip; lockout counters and failure audit committed when login/unlock/override/recovery fails (R4); rehash-on-login; unknown scheme fails closed; FixedTimeEquals used; lockout/backoff timings (with fake `IClock`); dummy hash on unknown user; blocklist; first-run cannot be re-run (concurrency test); last-Owner invariant (app + DB); Manager hierarchy rule; every command/query declares a permission (reflection test); matrix unit tests for all 3 roles × all codes; override grant single-use, expiry, context binding, approver lockout; step-up required list; audit rows for all identity events; login benchmark on low-end hardware |
| 5 Inventory | `inventory.adjust`/`products.manage` denied for Cashier; cost hidden from Cashier queries; consistency check QuantityOnHand vs movements; `CorrectAverageCostCommand` (U14): denied to Manager and Cashier with no override path, step-up required, reason required, blocked in Restricted/Invalid, writes `product.cost_corrected` with old/new cost and quantity on hand, changes no `sale_items.unit_cost` / `stock_movements.unit_cost` and writes no stock movement |
| 6 Purchasing | Authorization tests; validation bounds |
| 7 Checkout | Discount ceiling and override path; no price-override path exists (U8); reprint vs print-retry distinction; Cancel sale on a non-empty cart writes `cart.cancelled` (U12 metadata), an empty cart writes nothing, line removal writes nothing; draft ownership (U13): another user's draft cannot be saved over, continued or cleared, blocks selling until resolved, and is voided only via `VoidCheckoutDraftCommand` (`sales.draft.void`, Cashier via override with the Manager recorded as approver), audited `cart.voided` with `draftOwnerId`/`approverId`; `VoidCartCommand` rejects another user's cart; draft never contains payments or secrets; a sale completes with printer and drawer both disabled (U10); ESC/POS control-char stripping |
| 8 Cash | Cash movement override; closed session immutable (DB trigger test); blind close hides expected cash from Cashier; close allowed in Restricted mode |
| 13 Printing / cash drawer | Printer and drawer are optional (U10): disabled devices need no configuration and print/drawer commands return `Hardware.PrinterDisabled` / `Hardware.CashDrawerDisabled` without side effects; drawer `ThroughReceiptPrinter` with printer disabled is rejected by `UpdateMachineSettingsCommand` (`Hardware.DrawerRequiresPrinter`) and a hand-edited or malformed hardware configuration yields a per-device `ConfigurationError` without failing startup (U15); `OpenDrawerCommand` requires `cash.drawer.open` (Cashier via override), a valid reason code (`OTHER` requires a note) and writes `cash_drawer.opened`; `TriggerCashDrawerCommand` fires at most once per cash document of the current open session, never on card-only documents, print retries or reprints, and writes no audit row; `TestCashDrawerCommand` audits `HARDWARE_TEST`; a printer or drawer failure (`PrinterUnavailable`, `CashDrawerUnavailable`) never undoes or alters a committed sale, return or its number; control-char stripping before raster and text rendering |
| 9 Customers | PII not in logs |
| 10 Returns | Refund override with dual-user audit; return cannot exceed sold quantity |
| 11 Expenses | Authorization incl. `expenses.void` (Cashier denied; blocked in Restricted); drawer-paid expense and void atomicity; void-once trigger |
| 12 Reports | All report queries parameterized; whitelisted sorting; `reports.profit.view` enforced; CSV formula-injection escaping |
| 14 Backup/Restore | Password not visible in process command line; manifest/version/hash validation; newer-version backup rejected; malicious dump (extra role/function/trigger/extension) rejected or stripped; restore as non-superuser; `routines.sql` and `grants.sql` re-applied before swap; scheduled backup runs only as `SystemPrincipal` for `[SystemOperation]` commands; anti-rollback not lowered; sessions ended |
| 15 Licensing | Per `LICENSING.md`; license parser fuzz/size limits; private key absent from all shipped artifacts (automated scan of build output) |
| 16 Settings | `settings.manage` (Owner, step-up) vs `settings.device.manage` (Owner/Manager) split; Settings → Hardware and diagnostics require `settings.device.manage`; backup-destination change requires step-up; setting changes audited with old/new |
| 17 Audit | Coverage of §13.1 list; failure/denial audit survives business rollback; no secrets in metadata (test) |
| 18 Deployment | pg_hba/postgresql.conf match template; PG port not reachable from another host; no firewall rule; ACLs on every directory (§15) verified by script; credential files unreadable to Users where required; no default passwords; generated passwords unique per install; uninstall keeps data; signed binaries |
| Final | Full review against this document; threat table re-validated; `dotnet list package --vulnerable` clean; secret scan clean; penetration-style session: as a standard Windows user, attempt direct DB access and document exactly what is possible (must match §4.2) |

---

## Open Questions / Objections for Project Lead

1. **Direct-DB residual (§4.2).** **Decided by the owner (U9):** the V1 local-machine trust model is accepted with the protections listed in §4.2.1; a determined Windows administrator can bypass local protections; the V2 local service is defense in depth.
2. **Elevated maintenance path for restore.** **Resolved (D14):** `YourPOS.exe --maintenance restore`, launched via UAC; the elevated process re-authenticates the Owner. No separate tool. Consequence (accepted): restore needs a Windows admin password.
3. **`settings.manage` split.** **Resolved (D12):** `settings.device.manage` (Owner, Manager) added for machine-local settings; `settings.manage` stays Owner-only with step-up.
4. **Quick PIN unlock.** **Resolved (D13):** no PIN in V1; override and unlock use passwords.
5. **Backup encryption.** **Decided by the owner (U6):** no application-level backup encryption in V1 (§14.3); BitLocker / BitLocker To Go and secure external storage guidance. Encrypted portable backups are future work.
6. **Audit hash chain not in V1** (§13.4). Gapless numbering is decided (U2); fiscal tamper evidence stays out of V1 **unless the accountant's go-live review** (`DEPLOYMENT.md` §13) requires it for the target market.
7. **Cashier line-void inside an open cart.** **Decided by the owner (U8), confirming D17:** not permissioned, not audited. Cancelling a whole non-empty cart is audited `cart.cancelled` (U12); voiding one's own cart on logout/switch user, or another user's draft (`sales.draft.void`, U13), is audited `cart.voided` (§6.6). A completed sale is never modified; corrections go through an audited return/refund. There is no manual unit-price override in V1.
8. **`users.manage` in Restricted mode.** **Resolved (D6):** reset password, unlock, disable allowed; create user, enable user and role changes blocked.
9. **Phase 0 reconciliation changes (for review).** `yourpos_owner` is now `CREATEDB` and a member of `pg_signal_backend`, and `pg_hba.conf` lets it reach `all` databases, because restore and test restore use scratch databases (`BACKUP-RESTORE.md` §5–6). `appsettings.machine.json` is the one Users-modifiable file in `config\` (D12 needs Managers to save device settings as a standard Windows user).
10. **"Cancel sale" audit.** **Reversed by the owner (U12):** `ClearCartCommand` on a non-empty cart writes `cart.cancelled` (§13.1) with item count and approximate total, so the "ring up, take cash, cancel" pattern leaves a record; single-line removal stays unaudited (D17/U8). Whether a reason is collected is a Phase 7 UX decision (the schema carries `reasonCode?`).
