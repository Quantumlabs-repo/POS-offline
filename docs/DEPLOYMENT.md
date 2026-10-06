# YourPOS — Deployment Architecture

> **Status: Outline — detailed in Phase 18** (Installer and Deployment, CLAUDE.md §28).
> Owner: Security Architecture subagent (Phase 0). Security requirements referenced here are normative in `SECURITY.md`.
> Related: `DATABASE.md` (schema, migrations, roles SQL), `BACKUP-RESTORE.md` (pre-upgrade backup mechanics), `LICENSING.md` (license import, device fingerprint, anti-rollback state).
> Decisions applied: Phase 0 D1–D17, review fixes R1–R22, owner decisions U1–U9 and the V1 finalization U10–U14 (receipt printer and cash drawer optional, §1/§13) — see `ROADMAP.md`.

---

## 1. Principles

- The customer never configures PostgreSQL manually.
- **No Docker on customer machines.** Docker/Testcontainers are for development and automated testing only.
- **Fully offline install.** The installer carries every prerequisite; nothing is downloaded at install time.
- Install, upgrade and repair **never destroy business data**. Uninstall keeps data by default.
- **No POS hardware is required** (U10). The installer neither requires nor probes a receipt printer or cash drawer; it pre-creates `appsettings.machine.json` with both devices **disabled** (`Hardware.ReceiptPrinter.Enabled = false`, `Hardware.CashDrawer.Enabled = false`). Devices the store has are enabled and tested after install in Settings → Hardware (§13). Upgrade and repair keep the existing machine settings.
- No default or hardcoded production credentials; every secret is generated per installation (`SECURITY.md` §9.4).
- PostgreSQL is reachable only from the local machine (`SECURITY.md` §9.1–9.2).

## 2. Target Platform

- Windows 10 22H2 (x64) and Windows 11 (x64); final list confirmed in Phase 18 against the .NET 10 and PostgreSQL 17 support matrices. x86/ARM64 not supported in V1.
- Installer requires administrator rights (UAC). The app runs as a **standard** Windows user.

## 3. Installer Technology — decision: WiX Toolset (MSI + Burn bundle)

| Option | Assessment |
|---|---|
| **WiX Toolset (v5/v6) MSI + Burn bootstrapper** | **Chosen.** Transactional install with rollback; built-in repair and major-upgrade semantics; native `ServiceInstall`/`ServiceControl` for the PostgreSQL service; `util:PermissionEx` for NTFS ACLs; C# (DTF) custom actions for `initdb`, role provisioning, credential generation and migration bundle execution; Burn chains prerequisites (VC++ runtime needed by PostgreSQL) and multiple MSIs into one `YourPOS-Setup.exe`; standard for IT-managed deployments. Cost: steeper learning curve. |
| Inno Setup | Simpler scripting, single exe; but no MSI transaction/rollback, weaker repair/upgrade model, service and ACL handling via scripts. Acceptable fallback if WiX proves blocking. |
| MSIX | Rejected: service installation is constrained (restricted capabilities), no arbitrary custom actions (initdb/role creation), `%ProgramData%` writes and ACL control do not fit, poor fit for a bundled database server. |

Action for Phase 18: verify current licensing terms of the chosen WiX version (including any Open Source Maintenance Fee requirements for commercial use) and of Inno Setup as the fallback.

**Bundle structure** (`YourPOS-Setup.exe`, signed):

1. Microsoft Visual C++ 2015–2022 Redistributable (x64) — PostgreSQL dependency (skipped if present).
2. `YourPOS.PostgreSQL.msi` — PostgreSQL binaries + Windows service + cluster init + hardening. Separate MSI so PostgreSQL minor updates and YourPOS app updates have independent lifecycles.
3. `YourPOS.msi` — application, EF Core migration bundle, config, ACLs, DB roles/database provisioning, migrations, license/state pre-creation, scheduled backup task.

## 4. .NET Runtime — decision: self-contained publish

- `YourPOS.exe` is published **self-contained for win-x64** (not single-file, not trimmed — WPF trimming is unsupported; ReadyToRun optional for startup time, decided in Phase 18 by measurement).
- Rationale: no runtime prerequisite to install offline; exact tested runtime version; no interference from other apps' runtimes. Trade-off: .NET security patches reach customers only through YourPOS releases → every release is built with the latest patched .NET 10 (`SECURITY.md` §16.2).
- `YourPOS.LicenseManager` is **never** included in any customer artifact (CLAUDE.md §25); the build pipeline asserts this.

## 5. PostgreSQL Provisioning

### 5.1 Binaries
- Official EDB Windows binaries (zip distribution) of a pinned PostgreSQL 17.x, SHA-256-verified at build time, installed to `%ProgramFiles%\YourPOS\pgsql\`. Only required executables and DLLs are shipped (`SECURITY.md` §15 — no `psql.exe`); `pg_dump.exe`/`pg_restore.exe` in `pgsql\bin\` are the backup tools (`BACKUP-RESTORE.md` §2).
- YourPOS always installs its **own dedicated instance**; it never reuses or modifies a PostgreSQL already present on the machine.

### 5.2 Cluster and service
- Data directory: `%ProgramData%\YourPOS\pgdata`; server logs: `%ProgramData%\YourPOS\pglog`.
- `initdb` with `--auth=scram-sha-256`, `-U postgres`, `--pwfile=<temp file>` (temp file ACL'd to Administrators, deleted immediately), `-E UTF8`; locale provider/collation per `DATABASE.md`.
- `postgresql.conf` and `pg_hba.conf` written from the hardened templates in `SECURITY.md` §9.1–9.2.
- Windows service `YourPOS-PostgreSQL`, running as the **virtual service account `NT SERVICE\YourPOS-PostgreSQL`** (least privilege, unique SID, no password to manage). Start type Automatic; recovery: restart on failure. ACLs on `pgdata`/`pglog` grant the service SID access and deny Users (`SECURITY.md` §15).
- No Windows Firewall rule is created.

### 5.3 Port selection
- Prefer 5432. If 5432 is in use (another PostgreSQL or any process), select the first free port in 5433–5499 (probe by binding `127.0.0.1`). The chosen port is written to `postgresql.conf` and `%ProgramData%\YourPOS\config\connection.json`.
- The app always reads the port from `connection.json`; nothing hardcodes 5432.
- Upgrades keep the existing port; repair re-validates it.

### 5.4 Roles, database and credentials
Executed by an elevated custom action as `postgres` (SQL owned by `DATABASE.md`):
1. Generate four 32-byte random passwords (`postgres`, `yourpos_owner`, `yourpos_app`, `yourpos_backup`).
2. `CREATE ROLE` for the three YourPOS roles with the attributes in `DATABASE.md` §13 (D8): `yourpos_owner` (`CREATEDB`, member of `pg_signal_backend`), `yourpos_app` (least-privilege DML), **`yourpos_backup` (member of `pg_read_all_data`)**; `CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8' LC_COLLATE '<UTF-8 Windows locale, e.g. en-US>' LC_CTYPE '<same>'` (P2-2; never `C`/`POSIX` for `LC_CTYPE`, which breaks Arabic trigram search; `DATABASE.md` §15a), then `database-bootstrap.sql`, which refuses a database that violates this; public privileges revoked.
3. Write DPAPI-LocalMachine credential files and ACLs (`SECURITY.md` §10).
4. `postgres` is not used again except by maintenance verbs.

### 5.5 Migrations
- Schema applied by `DatabaseSchemaDeployer` (migrations → `routines.sql` → `grants.sql`, `DATABASE.md` §12), run by the installer through the app's elevated maintenance mode as `yourpos_owner` (Phase 18 decides whether it is packaged as the app's `--maintenance` path or a wrapper around an EF bundle; a bare bundle would skip routines and grants), reading the connection from the protected config (never passing the password on the command line).
- Requirement: pending migrations are applied **atomically** (PostgreSQL transactional DDL; no non-transactional operations such as `CREATE INDEX CONCURRENTLY` in migrations), so a failed upgrade leaves the schema unchanged.
- **After every bundle run** (install, upgrade, repair, `--maintenance upgrade-db`) the same elevated step runs, as `yourpos_owner` over Npgsql, the shipped `%ProgramFiles%\YourPOS\sql\routines.sql` and then `grants.sql` (`DATABASE.md` §13.1–13.2, R7/R14). Migrations themselves issue no grants; `grants.sql` is the single idempotent source of the privilege model (`SECURITY.md` §9.3). The initial migration creates schema `ext` and `pg_trgm` in it (`DATABASE.md` §2.1).
- The app never auto-migrates (D16). At startup it checks the schema version: **older** (pending migrations) → blocking maintenance screen; the Owner either confirms "Upgrade database", which relaunches `YourPOS.exe --maintenance upgrade-db` elevated (pre-upgrade backup, then the bundle; `DATABASE.md` §12), or runs installer Repair; **newer than the app knows** (downgrade) → refuses to run.

### 5.6 Licensing state and scheduled backup task (D15)

Performed by elevated custom actions on install and re-asserted by repair and upgrade:

1. Create `%ProgramData%\YourPOS\license\` and `\state\` and **pre-create** `license.yplic`, `license.pending.yplic`, `trust.m3` (in `license\`) and `trust.m1`, `install.key` (in `state\`) as empty files **owned by Administrators**, then apply the explicit, non-inherited ACLs in `LICENSING.md` §8.2 (no `CREATOR OWNER`; an `OWNER RIGHTS` ACE limited to read/write; Users may create/write but not delete). Existing files are never overwritten or deleted (upgrade/repair keep the anti-rollback state). **The app treats these zero-length files as Missing** (`LICENSING.md` §5.2, §7.4, §7.5; R8): an empty license file gives `Invalid(NoLicense)`, and empty markers plus an empty `install.key` take the first-run seed path.
2. Create `HKLM\SOFTWARE\YourPOS\State` (64-bit view) with the `LICENSING.md` §8.2 ACL (Users: Query value, Set value; no Delete, no WRITE_DAC).
3. Pre-create `config\appsettings.machine.json` with Users: Modify (`SECURITY.md` §10).
4. Register the Windows Task Scheduler task `YourPOS Scheduled Backup` (`BACKUP-RESTORE.md` §3.1): action `"%ProgramFiles%\YourPOS\YourPOS.exe" --backup scheduled`, principal `NT AUTHORITY\LOCAL SERVICE`, "run as soon as possible after a missed start", no interactive desktop. The task fires on a fixed cadence (e.g. hourly and at startup) and the headless run reads the schedule (default daily 23:00) from `appsettings.machine.json` to decide whether a backup is due, so changing the schedule with `settings.device.manage` never requires modifying the task as a standard user. Phase 14/18 finalize the cadence.
5. Create the `yourpos_backup` role and `db-backup.cred` (§5.4) before the task's first run.

## 6. Directory Layout

```text
%ProgramFiles%\YourPOS\            app (self-contained), sql\ (grants.sql, routines.sql), pgsql\, licenses\ (third-party notices incl. font OFL)
%ProgramData%\YourPOS\config\      connection.json, appsettings.machine.json, *.cred  (SECURITY.md §10)
%ProgramData%\YourPOS\logs\        app logs
%ProgramData%\YourPOS\backups\     pg_dump backups + manifests, backup-status.json   (BACKUP-RESTORE.md)
%ProgramData%\YourPOS\license\     license file, marker M3         (LICENSING.md)
%ProgramData%\YourPOS\state\       marker M1, install.key          (LICENSING.md)
HKLM\SOFTWARE\YourPOS\State        marker M2                       (LICENSING.md)
%ProgramData%\YourPOS\pgdata\      PostgreSQL cluster
%ProgramData%\YourPOS\pglog\       PostgreSQL server logs
```

ACLs per `SECURITY.md` §15. The installer also checks whether the system drive is BitLocker-protected and, if not, shows a recommendation (non-blocking).

**Bundled Arabic font (U1, `DESIGN-SYSTEM.md` §13).** Noto Sans Arabic UI (Regular/SemiBold/Bold, SIL OFL 1.1) ships embedded in the application as a WPF resource referenced by `YourPOS.CompositeFont`; its OFL licence text ships in `%ProgramFiles%\YourPOS\licenses\` and is shown in the About screen's third-party notices. Fallback if the Phase 3 test shows the composite font cannot reference the embedded face: the installer installs the three font files per machine (`%WINDIR%\Fonts`, registered under HKLM) and removes them on uninstall. Arabic Narrator support requires a Windows Arabic speech voice; it is documented as a recommended optional Windows feature, not an installer prerequisite (best effort).

## 7. First-Run Setup (in the application, not the installer)

Shown only while the database has no users (`SECURITY.md` §5.6):
1. **License:** display device ID and request code (`GetDeviceRequestCodeQuery`, anonymous) and import the license file with `InstallInitialLicenseCommand` (anonymous; its handler rejects unless no users exist, checked under the first-run setup advisory lock — D5, R11; `LICENSING.md` §9.1). After first run, licenses are installed with `InstallLicenseCommand` (`license.manage` + step-up). Behavior without a license is defined in `LICENSING.md` §6.2.
2. **Store information:** business name, address, phone, currency, time zone, default UI language and receipt language (English or Arabic, U1) (Settings module). The wizard itself has the same language toggle as the login screen.
3. **Owner account:** username + password (policy in `SECURITY.md` §5.3); display the **Owner recovery code** once with a "I have saved it" confirmation (`SECURITY.md` §5.5). Steps 2–3 commit together in `CreateInitialOwnerCommand` (`DATABASE.md` §10).
4. Offer to configure backup schedule and an external backup destination (`BACKUP-RESTORE.md`).

The first-run wizard does not ask for a printer or cash drawer; both stay disabled until configured in Settings → Hardware (U10, §13 item 5).

## 8. Upgrade Flow

1. Bundle detects the existing installation (MSI `MajorUpgrade` / upgrade code).
2. Pre-checks: disk space, service healthy, schema version readable, app not running (close it gracefully).
3. **Mandatory pre-upgrade backup** via `pg_dump` as `yourpos_backup` into `backups\` (kind `pre-upgrade`, naming and manifest per `BACKUP-RESTORE.md` §2). Failure aborts the upgrade before any change.
4. Replace binaries (MSI).
5. Run migration bundle (atomic, §5.5), then `routines.sql` and `grants.sql`.
6. Re-assert hardened `pg_hba.conf`/`postgresql.conf`, ACLs, credential files, license/state ACLs and the scheduled backup task (§5.6).
7. Start service, run health check, audit `system.upgraded` (from/to versions).

**Rollback considerations:** if step 5 fails, the schema is unchanged (atomic migrations) and MSI rollback restores the previous binaries, which remain compatible. If a failure is discovered after commit, recovery is restoring the pre-upgrade backup with the previous version — documented operator procedure in Phase 18; never automatic. Upgrades never lower the anti-rollback state or touch the license.

PostgreSQL **minor** updates: replace binaries in `YourPOS.PostgreSQL.msi` with service stop/start. **Major** PostgreSQL upgrades (e.g. 17 → 18) are out of scope for V1; strategy (`pg_upgrade` vs dump/restore) decided when first needed.

## 9. Repair

Restores missing/corrupted files; re-registers the service and the scheduled backup task; re-applies ACLs (including `license\`, `state\` and the HKLM state key, without touching their contents); rewrites `pg_hba.conf`/security-relevant `postgresql.conf` settings from templates; verifies no firewall rule exists; optionally rotates DB credentials; runs pending migrations (with pre-migration backup) and always re-runs `routines.sql` and `grants.sql` (idempotent), which also repairs privilege drift. **Never** reinitializes `pgdata` or regenerates data. If the credential files are missing but `pgdata` exists, repair resets role passwords as `postgres` (requires `db-superuser.cred`; if that is also lost, a documented admin procedure restarts PostgreSQL with a temporary local-only recovery configuration — Phase 18 detail).

## 10. Uninstall

- Default uninstall removes: application binaries, PostgreSQL binaries, the `YourPOS-PostgreSQL` service (stopped and unregistered), the scheduled backup task, Start-menu entries.
- Default uninstall **keeps**: `pgdata`, `backups`, `config` (credentials, so a reinstall can reattach to the data), `license`, `state`, `logs`. Reinstall detects existing data and reattaches (validates credentials and schema version, then upgrades if needed).
- Anti-rollback markers (files and `HKLM\SOFTWARE\YourPOS\State`) are never removed by any uninstall path (`LICENSING.md`).
- **"Remove all data"** is a separate, explicit operation — not a checkbox in the normal uninstall. It is offered by the elevated maintenance mode of the same executable (`YourPOS.exe --maintenance remove-data`, D14), shows a strong warning listing exactly what will be deleted, offers (default on) a final backup to a user-chosen location, and requires typing a confirmation phrase. It deletes `pgdata`, `config`, `logs` and — only if separately confirmed — `backups`.

## 11. Test Matrix (Phase 18)

| Scenario | Variants / checks |
|---|---|
| Clean install | Win10 22H2, Win11; offline machine (no network); non-English Windows locale, including an Arabic Windows display language and Arabic regional format (the app still shows Western digits and Gregorian dates, U1); Windows user name with non-ASCII characters; paths with spaces |
| Port conflict | Existing PostgreSQL on 5432; arbitrary process on 5432 → YourPOS picks next port and runs |
| Standard user runtime | App works as a standard user; cannot read `db-owner.cred`/`db-superuser.cred`/`pgdata`; can write `appsettings.machine.json`, license/marker files (no delete) |
| Licensing provisioning | License/state files pre-created and Administrators-owned; ACLs match `LICENSING.md` §8.2; HKLM state key ACL; upgrade/repair/uninstall leave marker contents unchanged |
| Scheduled backup | Task registered as `LOCAL SERVICE`; runs with the app closed; missed run executes at next start; writes a valid dump + status file + a `backup.created` audit row with `user_id = NULL` (system principal); secondary copy to a local drive works, mapped drive letters are rejected |
| Security posture | `pg_hba.conf`/`postgresql.conf` equal templates; PG port unreachable from another host; no firewall rule; per-directory ACL script check; unique generated passwords across two installs; no default passwords; all binaries signed |
| Upgrade | N-1 → N and N-2 → N with populated data; data and counts preserved; pre-upgrade backup created; `appsettings.machine.json` (incl. `Hardware`) preserved |
| Optional hardware (U10) | Clean install on a PC with no printer: both devices disabled, a sale completes, no print or drawer attempt; printer only; drawer through printer; direct drawer with printer disabled; drawer `ThroughReceiptPrinter` with printer disabled rejected in Settings → Hardware; U15: a hand-edited invalid or syntactically broken `Hardware` section (e.g. `Pin: 7`) still starts the POS with the affected device in `ConfigurationError` and a visible warning |
| Failed upgrade | Injected migration failure → schema unchanged, previous version runs; injected failure after file copy → MSI rollback |
| Repair | Deleted app files; deleted/tampered `pg_hba.conf`; ACLs loosened; stopped/removed service; missing credential files |
| Uninstall | Default keeps data; reinstall reattaches to existing data and license |
| Remove all data | Warning, confirmation phrase, final backup produced and restorable |
| Resilience | Reboot → service and app start normally; power loss during upgrade (VM snapshot test); low disk space pre-check |
| Artifacts | LicenseManager and private key absent from bundle/MSIs (automated scan); no Docker dependency |

## 12. Deferred to Phase 18

Exact WiX authoring, custom-action code, service recovery parameters, silent-install command line for technicians, logging of the installer itself (MSI log with secret redaction — custom actions must mark properties holding passwords as `Hidden`), release signing pipeline, and the operator runbook for manual recovery.

## 13. Go-live Checklist (per customer installation)

Completed by the installer technician with the Owner before the first real sale. Items marked **(accountant)** need the customer's accountant or tax adviser.

1. **(accountant) Tax and invoice configuration verified** (owner decision U2): tax mode (prices include/exclude tax or disabled), default and per-product tax rates, currency and minor units, receipt header (legal business name, address, tax registration details if required) and footer, receipt language, and the invoice numbering (sale numbers are strictly sequential from the `document_counters` start value, gapless, never reused; returns have their own sequence and reference the original invoice). The accountant also confirms whether the target market requires fiscal tamper evidence beyond V1's audit log (`SECURITY.md` §13.4); if it does, the Project Lead is informed before go-live.
2. Currency is correct, because it locks after the first transaction (D16, `DATABASE.md` §11).
3. License installed and in Full mode; the Owner recovery code is printed and stored away from the PC (`SECURITY.md` §5.5).
4. Staff accounts created (Owner, Manager, Cashier roles) with separate standard Windows accounts where possible (`SECURITY.md` §4.2.1).
5. **Hardware (optional, U10)** — Settings → Hardware (`settings.device.manage`). A fresh install has the receipt printer and cash drawer both **disabled**; enable and test **only the devices the store actually has**:
   - *Receipt printer:* enable it, select the printer and paper width, and run **Test print**; the test receipt prints in the receipt language (an Arabic receipt prints with correct shaping via the raster path, `ARCHITECTURE.md` §15).
   - *Cash drawer:* enable it and choose the connection. `ThroughReceiptPrinter` requires the receipt printer to be enabled (the screen rejects the combination otherwise); `Direct` needs no printer. Run **Test drawer** (audited `cash_drawer.opened`, reason `HARDWARE_TEST`) and confirm that Open drawer (F11) asks for a reason (U11).
   - *No printer / no drawer:* leave them disabled; Reprint, Retry print and Open drawer are then hidden, which is expected.
   - The first real sale (item 9) confirms the configuration: it completes normally with the store's devices, or with both devices disabled if it has none; a cash sale opens an enabled drawer once.
6. Scanner passes the Scanner test (`ARCHITECTURE.md` §11.5).
7. Scheduled backup configured and an external backup destination set; one manual backup taken and a test restore run; BitLocker on the system drive and BitLocker To Go on backup drives recommended (U6, `SECURITY.md` §14.3).
8. Opening stock entered with `INITIAL_STOCK` **including unit costs**, so the weighted-average cost starts correct (U7, `DATABASE.md` §7.5).
9. No training or test sales on the production database: sale numbers are gapless and a completed sale can never be removed (U2). Use a separate training installation.
