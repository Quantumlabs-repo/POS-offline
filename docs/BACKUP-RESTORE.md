# YourPOS — Backup and Restore

> **Status: Outline — detailed in Phase 14.** This document sets the Phase 0 architecture decisions. The Phase 14 Backup agent will extend it with exact commands, UI flows, error catalogues, and test plans. It must not contradict the decisions below without Project Lead review.

Owner: Database agent (Phase 0) → Backup agent (Phase 14).
Decisions applied: Phase 0 D1–D17, review fixes R1–R22, owner decisions U1–U9 and the V1 finalization U10–U14 (hardware settings are machine-local and outside backups, §7) — see `ROADMAP.md`.
Related: `DATABASE.md` (§11 machine-local config, §12 migrations, §13 roles), `LICENSING.md` (anti-rollback state), `SECURITY.md` (credentials, ACLs), `DEPLOYMENT.md` (installer, bundled binaries, scheduled task registration).

---

## 1. Principles

1. **Use PostgreSQL-native logical backups only:** `pg_dump` / `pg_restore`. Live data-directory files are never copied (§20).
2. **A backup is only trusted if it has been validated.** An unvalidated file is not counted toward retention safety.
3. **Restore never runs in place without a way back.** A safety backup is taken first, and the old database is kept until the restore succeeds.
4. **Business data only.** Licensing and anti-rollback state live outside PostgreSQL. Backups do not contain them, and backup and restore never read or write them (§7, D14).
5. **Every outcome is visible.** Success and failure are logged, audited, and surfaced in the UI. There are no silent failures.

---

## 2. Backup format and tooling

- **Format:** `pg_dump --format=custom` (`-Fc`), compressed. It is restorable selectively and listable with `pg_restore --list`.
- **Invocation:**
  ```
  pg_dump --format=custom --no-owner --no-privileges --schema=pos
          --host=localhost --port=<port> --username=yourpos_backup --dbname=yourpos --file=<tmp>
  ```
  `--no-owner` and `--no-privileges` are used because ownership and grants are re-applied from the canonical `grants.sql` on restore (`DATABASE.md` §13.1). This keeps dumps portable across reinstalls where role OIDs differ.
  - **Only schema `pos` is dumped.** The `pg_trgm` extension lives in schema `ext` (`DATABASE.md` §2.1, R2), so a dump contains no extension objects; the `pos` indexes reference `ext.gin_trgm_ops`, which the restore routine creates before `pg_restore` runs (§6 step 6).
  - `__EFMigrationsHistory` is inside `pos` (EF configured with `MigrationsHistoryTable("__EFMigrationsHistory", "pos")`), so the schema version travels with the data.
- **Binaries:** `pg_dump.exe`, `pg_restore.exe`, and their DLLs are the ones shipped with the bundled PostgreSQL in `%ProgramFiles%\YourPOS\pgsql\bin\` (`DEPLOYMENT.md` §5.1). Their major version is ≥ the server's major version. The app never relies on `PATH`. The startup health check verifies the bundled tool version against the server's.
- **Credentials:**
  - They are passed to the child process through the `PGPASSWORD` environment variable, set only on that `ProcessStartInfo`, and never on the command line or in logs.
  - Backups run as **`yourpos_backup`** (member of `pg_read_all_data`, nothing else; D8), whose credential `db-backup.cred` is readable by standard users so the app and the scheduled task can back up. The audit row of a backup is written by the normal app connection as `yourpos_app` (`db-app.cred`); the headless scheduled run therefore reads both credentials (§3.1).
  - Restores and test restores run as `yourpos_owner`, whose credential (`db-owner.cred`) is admin-only and is therefore read only by the **elevated maintenance mode** (`YourPOS.exe --maintenance …`, D14; `SECURITY.md` §9.4, §10).
- **Write-then-rename:** the dump is written to `<name>.dump.partial`, validated, and then renamed. A crash never leaves a file that looks complete.
- **File naming:** `yourpos_<yyyyMMdd-HHmmss>Z_<kind>.dump`, where kind is `manual`, `scheduled`, `session-close`, `pre-upgrade`, or `pre-restore`.
- **Manifest sidecar:** `<same>.manifest.json` records:
  - app version
  - last applied migration id
  - PostgreSQL server version
  - `pg_dump` version
  - UTC creation time
  - kind
  - byte size
  - **SHA-256** of the dump
  - per document type (`SALE`, `RETURN`, `PURCHASE`): the dumped `document_counters.next_number` and the protected external high-water mark read at dump time (P2-1, `LICENSING.md` §7.11)
  - validation result

---

## 3. When backups run

### 3.1 Scheduling decision: Windows Task Scheduler (primary) plus app-triggered backups

The POS app is often closed overnight, or even for days, while the PC stays on. The owner also expects backups to happen "by themselves". An in-app timer only runs while the app is open, which is precisely when the business is busiest and least likely to be idle.

**Decision:**
- **Scheduled backups** use a **Windows Task Scheduler** task registered by the installer. The task fires on a fixed cadence and at startup ("Run task as soon as possible after a scheduled start is missed"); the headless run reads the configured schedule (default daily at 23:00) from the machine settings and backs up when one is due, so a schedule change never requires editing the task (`DEPLOYMENT.md` §5.6).
  - It runs a headless entry point of the same executable, `YourPOS.exe --backup scheduled` (no separate backup tool, consistent with D14).
  - It works whether or not the POS UI is running. It runs as `NT AUTHORITY\LOCAL SERVICE` (least privilege, no stored password, no interactive desktop; `DEPLOYMENT.md` §5.6). That identity can read `db-backup.cred` (for `pg_dump`) and `db-app.cred` (to INSERT its audit row), and can write the backup folder (all granted to Users), and cannot read the owner/superuser credentials.
  - It dispatches `CreateBackupCommand` under the **`SystemPrincipal`** (`ARCHITECTURE.md` §9.2, R5): no user is logged in, `AuthorizationBehavior` admits the system principal only for `[SystemOperation]` commands, and the audit row has `user_id = NULL` with `metadata.actor = "system"`. `CreateBackupCommand` is allowed in every license mode (`LICENSING.md` §6.2).
- **App-triggered backups** use the same engine:
  - **Manual** "Back up now" (`backup.create`).
  - **session-close** (default ON): after a cash session is closed, which is the natural end-of-day checkpoint. It runs under `SystemPrincipal` (not the closing user, who may be a Cashier without `backup.create`).
  - **pre-upgrade** (installer or upgrade path, `DATABASE.md` §12).
  - **pre-restore** (§5).
- **Mutual exclusion (R15):** an exclusive **lock file** `%ProgramData%\YourPOS\backups\.backup.lock` serialises all backup, validation and restore operations across processes and Windows identities (interactive user, `LOCAL SERVICE`, elevated maintenance mode). The holder opens (or creates) it with `FileShare.None` and keeps the handle open for the whole operation; a second opener gets a sharing violation and reports "operation already in progress" (a scheduled run reports "skipped"). **Stale locks cannot occur:** the lock is the open handle, not the file's existence, and Windows releases the handle when the process exits or crashes; a leftover file with no open handle is simply reopened by the next operation. The file is never deleted (the directory ACL lets Users create it; §10). A file-based lock was chosen over a machine-wide named mutex because it needs no cross-session kernel-object namespace or per-identity object ACLs, and its location is covered by the existing backup-folder ACL.
- **Rejected alternative:** a Windows service was rejected as unnecessary privileged, always-on complexity for one daily job.

### 3.2 Status hand-off from headless runs
Headless runs write the outcome to `%ProgramData%\YourPOS\backups\backup-status.json`: last attempt, last success, error category, and file. (It is deliberately **not** under `state\`, which is reserved for licensing and is never read or written by backup/restore, D14.) The app reads it at startup and on the dashboard. If the last validated backup is older than the threshold (default 2 days), the app shows a persistent warning banner.

---

## 4. Retention

- The configuration is machine-local (`%ProgramData%\YourPOS\config\`, not the DB, see `DATABASE.md` §11).
- Default policy:
  - keep the **14 most recent `scheduled`/`session-close`** backups,
  - plus the **first valid backup of each of the last 12 months**,
  - plus the **5 most recent `pre-upgrade`** and **5 most recent `pre-restore`**.
  - **`manual`** backups are never auto-deleted.
- Retention runs **only after a new backup has been validated successfully**. It never deletes the newest valid backup of any kind, and never leaves fewer than 3 valid backups.
- Every deletion is logged, including the file name and the reason.

---

## 5. Validation

| Level | When | What |
|---|---|---|
| **Basic** (always) | After every backup, and before any restore | `pg_restore --list` exits 0 and lists the expected core tables (`sales`, `stock_movements`, `__EFMigrationsHistory`, …). SHA-256 matches the manifest. The file is non-empty. |
| **Test restore** (on demand via `ValidateBackupCommand`; the app reminds the Owner when the last test restore is older than 30 days) | Elevated maintenance mode (`YourPOS.exe --maintenance verify-backup`, UAC), because it needs `yourpos_owner` | Restore into a scratch database `yourpos_verify_<ts>` as `yourpos_owner` with the same preparation and flags as §6 step 6 (schema `ext` + `pg_trgm` first, filtered TOC, `--no-owner --no-acl`), then run the sanity queries: migration id matches the manifest, row counts are non-zero where expected, and the `DATABASE.md` §14 deep integrity checks pass. Then **drop** the scratch database. The result is recorded in the manifest and in status. |

A backup that fails basic validation is renamed `.invalid` (kept for diagnosis, excluded from retention counts) and reported as a failure.

---

## 6. Restore workflow

Restore requires the `backup.restore` permission (Owner-reserved) plus step-up re-authentication, and is **blocked in Restricted and Invalid license modes** (D7, `LICENSING.md` §6.3).

**Execution model (D14):** the unelevated app performs the permission check, step-up and file selection, then relaunches the same signed executable elevated through UAC as `YourPOS.exe --maintenance restore <file>`. The elevated process **re-authenticates the Owner itself** (it never trusts the unelevated caller), reads the `yourpos_owner` credential, and performs steps 2–9 below. There is no separate restore tool.

1. **Select** a backup file (from the list, or browse to an external drive).
2. **Pre-flight validation:**
   - checksum
   - `pg_restore --list`
   - manifest migration id **known to this app version** (a backup from a newer schema is refused, because downgrades are not supported)
   - enough free disk space (at least 2× the dump's estimated size)
3. **Explicit confirmation:** the dialog shows the backup date, kind, and app version, and states that current data will be replaced. It also shows the **last sale, return and purchase numbers** in the current database and in the backup (from `document_counters`, U2), and explains that documents issued after the backup will not be in the restored data, that their numbers will **never be reused** (numbering continues after the highest number ever issued, U2-R), and that printed receipts from that period should be set aside for the accountant. The user must type a confirmation word.
4. **Exclusive access:**
   - Acquire the backup lock file (§3.1).
   - The app enters maintenance mode: it closes its own pooled connections and blocks commands.
   - `pg_terminate_backend` ends any leftover `yourpos_app`/`yourpos_backup` sessions (`yourpos_owner` is a member of `pg_signal_backend`, `DATABASE.md` §13).
5. **Safety backup** of the current database (kind `pre-restore`). **If it fails, the restore is aborted.**
6. **Restore into a new database** `yourpos_restore_<ts>` as `yourpos_owner`:
   - `CREATE DATABASE yourpos_restore_<ts>` (owned by `yourpos_owner`, so it has `CREATE` there).
   - **Before `pg_restore`:** `CREATE SCHEMA ext; CREATE EXTENSION pg_trgm SCHEMA ext;` in the scratch DB (`pg_trgm` is trusted, so the database owner may create it; R2). The `pos` indexes in the dump reference `ext.gin_trgm_ops` and would otherwise fail.
   - Build a filtered TOC with `pg_restore --list`, omitting every `FUNCTION`, `PROCEDURE` and `TRIGGER` entry (R14), then:
   ```
   pg_restore --exit-on-error --single-transaction --no-owner --no-acl --role=yourpos_owner
              --use-list=<filtered.toc> --dbname=yourpos_restore_<ts> <file>
   ```
   Any object in the dump that depends on an omitted function fails the restore (fail closed).
7. **Migrate to the current schema** by running the bundled migrations against the restored DB (older backups are brought forward). Then `TRUNCATE pos.checkout_drafts` (as `yourpos_owner`; a crash-recovery draft from the backup's point in time is meaningless, U4, `DATABASE.md` §3.4; the truncation writes no `cart.voided`/`cart.cancelled` rows, since `backup.restored` is the record). **Document counters carry forward, never back (U2-R):** for each `document_type`, set `next_number = GREATEST(restored.next_number, replaced.next_number)` using the values read from the replaced database in step 4. **Owner ruling P2-1 (approved 2026-10-05):** the carry-forward source is `MAX(replaced DB if readable, the protected per-type high-water mark, the highest counter/mark in any available backup manifest)`. When the protected mark is available (normal restore, same machine), this reconciliation is automatic even if the replaced database cannot be read. When the protected mark is **unavailable** (total machine loss, or the marker record is missing or invalid), the restore never assumes the newest backup holds the highest issued number: it switches to the Owner-assisted **disaster numbering recovery** of §6a and cannot complete without it (`DATABASE.md` §6, `LICENSING.md` §7.11, `ROADMAP.md`). Numbers in the range `[restored.next_number, replaced.next_number)` belonged to documents lost by the restore; they are **retired, never reissued** (owner rule "never reuse a completed invoice number"). When the range is non-empty, insert one row per type into `pos.document_number_retirements` (reason `RESTORE`) in the same transaction as the counter update, so the numbering reconciliation check treats it as an *explained* gap (`DATABASE.md` §6); the `backup.restored` audit event (step 9) also records it. Then run `routines.sql` (drops every function and trigger in `pos` and re-creates the canonical definitions shipped with the app, `DATABASE.md` §13.2), then `grants.sql` (`DATABASE.md` §13.1), then the health checks (`DATABASE.md` §14). All of this happens **before** the swap.
8. **Swap:**
   - `ALTER DATABASE yourpos RENAME TO yourpos_prev_<ts>`
   - `ALTER DATABASE yourpos_restore_<ts> RENAME TO yourpos`

   If anything fails before this step, the original DB is untouched and the scratch DB is dropped.
9. **Restart** the app. On startup:
   - A **license re-evaluation is forced** (D14), and `license_information` is refreshed from the authoritative license (`DATABASE.md` §3.12).
   - The audit event `backup.restored` is written **into the restored database**, together with the backup file, the pre-restore file name, and, per document counter, the `next_number` in the replaced database, in the backup, and after carry-forward — i.e. the exact **retired number range** (U2-R). The event is also written to the file log, because the restored DB's history predates the restore.
10. **Cleanup:** `yourpos_prev_<ts>` is kept until the next successful validated backup and 7 days have passed. The Owner can drop it earlier from the UI (`DiscardPreviousDatabaseCommand`, `backup.restore` + step-up, which hands off to the elevated `--maintenance drop-previous-db` verb). Disk space is checked.

### 6a. Normal restore vs. total machine loss (owner ruling P2-1, 2026-10-06)

Restoring a backup and recovering from the loss of the whole machine are **different operations** for document numbering:

| | Normal restore | Total machine loss |
|---|---|---|
| Protected watermark (`LICENSING.md` §7.11) | Available on this machine | Unavailable: lost with the machine (DPAPI-LocalMachine data does not survive), or missing/invalid |
| Counter reconciliation | Automatic and safe: `MAX(replaced DB, protected mark, manifests)` (§6 step 7) | Explicit **Owner-assisted disaster numbering recovery** (below) |
| Retired range reason | `RESTORE` | `DISASTER_RECOVERY` |
| Audit | `backup.restored` | `backup.restored` **and** `document_numbering.disaster_recovered` |

The governing rule is **NEVER REUSE takes priority over NO GAPS**: reusing a possibly issued number is worse than a documented gap.

**Disaster numbering recovery** runs inside step 7, before the swap, whenever the protected mark is unavailable. For each counter (invoice/`SALE`, `RETURN`, `PURCHASE`):

1. **Gather the known sources:**
   - the restored database's last issued number (`restored.next_number − 1`);
   - the highest backup watermark: the largest per-type counter or protected mark recorded in **any** available backup manifest (primary folder and secondary copy, §9), not only the backup being restored;
   - the replaced database's counter, if it happens to be readable (it can only raise the floor).
2. **Ask the Owner** for each type, e.g. *"What is the last invoice number that was issued before the machine was lost?"*, and explain that it should be verified against the last printed customer receipt/invoice, accountant records, paper records, exported reports or other authoritative business records. The highest number found in the backups is shown **as a reference only**; the input field is **never pre-filled** or pre-confirmed with an uncertain value. Example:
   ```text
   Highest number found in restored backup:   INV-001842
   Last issued invoice number:                [ INV-001857 ]
   Next invoice will be:                      INV-001858
   ```
   (The owner's example uses `INV-`; the app displays numbers through `DocumentNumber`, e.g. `S-001842`, `R-…`, `P-…`, `ARCHITECTURE.md` §4.1; the stored value is the integer.)
3. **Never lower.** An entry below the highest number from step 1 is refused. If the Owner is unsure, they may enter a **conservatively higher** number (e.g. backup says 1842, invoices may have reached 1855–1860, the Owner enters 1865, next issued is 1866).
4. **Compute** `recovery floor = MAX(restored DB value, highest backup watermark, readable replaced DB, Owner-entered value)` and `next_number = recovery floor + 1`. The screen shows, per type, every source value, the floor, the first number after recovery and the range that will be retired, and requires explicit **Owner confirmation** (typed confirmation, same step-up as the restore) before anything is written.
5. **Retire the gap.** If `[restored.next_number, recovery floor]` is non-empty, insert one `pos.document_number_retirements` row per type with reason `DISASTER_RECOVERY`, in the same transaction as the counter update, e.g. *Retired INV-001843 → INV-001865, reason: disaster recovery after machine loss*. No fake sales, returns or purchases are ever created to consume numbers; the reconciliation check (`DATABASE.md` §6) treats the range as an explained gap.
6. **Audit permanently.** Write `document_numbering.disaster_recovered` into the restored database (and the file log), with: date/time (UTC), the Owner performing the recovery, the restore source/backup identifier (file name and manifest SHA-256), and per type the restored DB counter, the highest backup watermark (and the manifest it came from), the readable replaced-DB value if any, the Owner-entered value, the selected recovery floor, the first number available after recovery and the retired range; reason `machine_loss_disaster_recovery`; optional Owner notes. Audit rows are append-only (`DATABASE.md` §3.10).
7. **Re-seed the protected mark.** After the swap, the new machine's `docNumbers` record (`LICENSING.md` §7.11) is written max-only with the recovery floors, so later restores on this machine are normal restores again.

Cancelling at any point leaves the original state untouched (the scratch DB is dropped, step 8). The recovery needs the `backup.restore` permission and runs in the elevated maintenance mode like every restore (D14). On replacement hardware the license must be rebound first (`DeviceMismatch` blocks restore, `LICENSING.md` §6.3); the rebind and the numbering recovery are separate steps.

**Open-cash-session caveat:** a restored database may contain a session that was OPEN at backup time. After a restore, the app flags this and requires a Manager or Owner to close it with a note, before any new session can be opened.

---

## 7. Licensing isolation

- Licensing and anti-rollback state (trusted-time markers, license file, DPAPI-protected state) live under `%ProgramData%\YourPOS\license` and `\state`, plus the registry marker defined in `LICENSING.md` §7.3. **They are never included in a backup, and backup and restore never read or write them** (D14).
- Restoring an older database therefore **cannot lower the trusted time** or bring back an expired or older license. After a restore, a license re-check is forced and the license is re-validated from its authoritative source.
- `license_information` inside the dump is a non-authoritative display copy. It is overwritten on the next startup.
- Backups also exclude machine-local config (`appsettings.machine.json` and the credential files: connection credentials, backup settings, and the **Settings → Hardware** section — receipt printer and cash drawer enable flags, printer name, drawer connection and pulse; U10). A restore does not change where backups go, which credentials are used, or which devices are enabled; restoring onto a replacement PC therefore requires configuring Settings → Hardware on that PC (both devices start disabled).
- **Restore never rolls back numbering or licensing:** document counters only carry forward and no number is ever reused (U2-R, §6 step 7), and anti-rollback state is never lowered (above).

---

## 8. Auditing and error reporting

- **Audit events** (in `audit_logs`, same catalogue as other events):
  - `backup.created` (kind, file, size, validation)
  - `backup.failed` (category, no secrets)
  - `backup.validated` (test-restore result)
  - `backup.deleted` (retention)
  - `backup.restore_started`
  - `backup.restored`
  - `backup.restore_failed`
  - `document_numbering.disaster_recovered` (Owner-assisted numbering recovery after total machine loss, §6a; permanent, with all source values, the floor and the retired range)
  - `backup.skipped` (scheduled run found another backup/restore holding the lock)
  - `database.previous_dropped` (`yourpos_prev_<ts>` dropped early)

  All names follow the `<entity>.<past_tense_action>` convention (`DATABASE.md` §3.10). Headless scheduled runs and the session-close backup audit through the same engine under `SystemPrincipal` (`user_id = NULL`, `metadata.actor = "system"`; the row is inserted over the `yourpos_app` connection). If the DB is unreachable, the event goes to the file log and the status file only.
- **Error categories** follow the `Backup failure` family (§33), with actionable user messages:
  - database unavailable
  - `pg_dump`/`pg_restore` failed (exit code plus stderr summary in logs only)
  - destination not writable or disk full
  - destination missing (external drive disconnected)
  - validation failed
  - incompatible backup version
  - operation already in progress
- Raw tool output and stack traces go to the Serilog logs, never to the UI. Output is scrubbed of connection strings and passwords.

---

## 9. Backup location and external drives

- **Primary location:** `%ProgramData%\YourPOS\backups` by default. It is configurable in Settings → Backup (`settings.device.manage`, Owner/Manager, with step-up for a destination change; D12, `SECURITY.md` §7.2). The setting is machine-local (`appsettings.machine.json`).
- **Secondary copy (recommended):** an optional second path (R16). Allowed forms: a path on a **local fixed or removable drive** (e.g. `E:\YourPOS-Backups` on a USB disk) or a **UNC path** (`\\server\share\…`). **Mapped drive letters are rejected**, because mappings exist only in the interactive user's logon session and are invisible to the scheduled task.
  - When the destination is saved, the settings screen validates that the scheduled-task identity (`LOCAL SERVICE`) can write there: for a local path it evaluates the destination's effective access for the `LOCAL SERVICE` SID; if it cannot write, the screen offers to fix the folder ACL (elevated) or keeps the setting with a warning. The screen states the limitation plainly: `LOCAL SERVICE` reaches the network **anonymously**, so a UNC destination normally receives only app-triggered copies (manual backups, run as the logged-in Windows user), not scheduled ones, unless the share allows anonymous writes.
  - After a validated primary backup, the dump and manifest are copied there and the checksum is verified.
  - A missing or disconnected drive, or a destination the current identity cannot write, is a **warning**, not a failure. The primary backup still counts, and the dashboard shows "external copy not updated since X".
- **Operator guidance** (shown in the UI and in the user manual):
  - A backup on the same disk does not protect against disk failure, theft, or ransomware. Keep a copy on an external drive, and rotate at least two drives, keeping one off-site.
  - Dumps contain all business data, including customer contacts and password hashes. Use BitLocker on the system drive and an encrypted external drive (BitLocker To Go), and keep external drives in secure storage. V1 dumps are **not** encrypted by the application, and no custom cryptography is used (owner decision U6, `SECURITY.md` §14.3); encrypted portable backups are future work.
  - Periodically run "Verify backup (test restore)" on a backup taken from the external drive.

---

## 10. File permissions

- The backup directory ACL (`SECURITY.md` §14.2, §15):
  - grants full control to `SYSTEM` and `Administrators`,
  - grants **Modify to `Users`**, because the POS app runs as whichever standard Windows user is logged on and the scheduled task runs as `LOCAL SERVICE`, and both must write dumps.

  Known, accepted limit: any Windows user can copy backups (consistent with `SECURITY.md` §4.2).
- `.partial`, `.dump`, and `.manifest.json` files inherit the directory ACL. Scratch and restore files are never written to `%TEMP%` locations readable by other users.
- The status file (`backups\backup-status.json`) contains no secrets.

---

## 11. Phase 14 to-do (detail to be produced)

- [ ] Exact CLI flags, exit-code mapping, and timeout handling for `pg_dump`/`pg_restore`.
- [ ] Headless entry point (`--backup scheduled`) and Task Scheduler registration details (with `DEPLOYMENT.md` §5.6).
- [ ] Elevated maintenance verbs `restore` and `verify-backup` (UAC relaunch, Owner re-authentication; D14).
- [ ] Backup and Restore UI screens (Taste + Impeccable review).
- [ ] Retention algorithm with unit tests.
- [ ] Integration tests: backup → validate → restore → migrate → integrity checks, against Testcontainers PostgreSQL. Also a restore of an older-schema dump, and a refusal of a newer-schema dump.
- [ ] Round-trip test for the `ext` schema (R2): a `--schema=pos` dump contains no extension objects, restores into a fresh scratch DB after the routine creates `ext` + `pg_trgm` (running as `yourpos_owner`, not superuser), and the trigram indexes and search work afterwards.
- [ ] Restore hardening tests (R14): a dump carrying an extra function/trigger is rejected by the structure check or restored without it; after restore the routines equal `routines.sql` and the grants equal the `grants.sql` matrix.
- [ ] Lock-file tests (R15): concurrent backup vs. restore; a crashed holder leaves no stale lock.
- [ ] Failure-injection tests: disk full, tool missing, DB down mid-dump, drive removed during the secondary copy.
- [ ] Confirm that the anti-rollback markers are unchanged after a restore (test with `LICENSING.md` fixtures).
- [ ] Confirm that `appsettings.machine.json` (including the `Hardware` section, U10) is neither in the dump nor changed by a restore.
- [ ] Restore tests for the owner decisions: `checkout_drafts` is empty after restore; after restoring an older backup, each document counter equals `GREATEST(restored, replaced)`, the skipped range is in `document_number_retirements`, no number is ever reissued, and the reconciliation check (`DATABASE.md` §6) passes; `backup.restored` records the replaced, backup and carried-forward counter values.
- [ ] Disaster numbering recovery tests (P2-1, §6a): with the protected mark unavailable the restore cannot complete without Owner input; an entry below the highest backup watermark is refused; the field is never pre-filled; the floor is `MAX(restored, highest manifest watermark, readable replaced DB, Owner value)`; the gap is retired with reason `DISASTER_RECOVERY`; `document_numbering.disaster_recovered` records every source value; the protected mark is re-seeded max-only; with the mark available, reconciliation stays automatic.
