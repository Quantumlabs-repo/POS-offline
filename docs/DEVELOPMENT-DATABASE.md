# YourPOS — Development Database

Status: Phase 2 (PostgreSQL and Persistence). Developer machines and CI only.
Governing specs: `DATABASE.md` §5, §12, §13, §15; `SECURITY.md` §9–§10; `BACKUP-RESTORE.md` §2, §6; `DEPLOYMENT.md` §5.

> **Docker is development and test tooling only.** Customer installations never use Docker or these scripts: the Windows installer provisions a dedicated native PostgreSQL service, the roles, the database and the credentials (`DEPLOYMENT.md` §5, Phase 18). The parent repository's VPS deployment contract does not apply to this project.

---

## 1. What is in the repository

| Path | Purpose | Runs as |
|---|---|---|
| `dev/compose.dev.yaml` | `postgres:17` on `127.0.0.1:${YOURPOS_DEV_DB_PORT:-5432}` only; named volume `yourpos_dev_pgdata`; secrets from `dev/.env`; `pg_isready` healthcheck | — |
| `dev/.env.example` | Placeholder template for `dev/.env` (git-ignored) | — |
| `dev/bootstrap-dev-db.sh` / `.ps1` | Idempotent bootstrap: start, roles, database, migrations, routines, grants, smoke check | — |
| `dev/reset-dev-db.sh` / `.ps1` | Deletes the dev database volume, after typing a confirmation word | — |
| `src/YourPOS.Infrastructure/Persistence/Sql/roles-bootstrap.sql` | Creates/re-asserts `yourpos_owner`, `yourpos_app`, `yourpos_backup` (**dev/test only**) | superuser |
| `src/YourPOS.Infrastructure/Persistence/Sql/database-bootstrap.sql` | Database owner and schemas `pos`, `ext` → `yourpos_owner` (**dev/test only**) | superuser, in the target DB |
| `src/YourPOS.Infrastructure/Persistence/Sql/routines.sql` | The only functions/triggers in `pos` (`DATABASE.md` §13.2) — **shipped** | `yourpos_owner` |
| `src/YourPOS.Infrastructure/Persistence/Sql/grants.sql` | The privilege matrix (`DATABASE.md` §5, §13.1) — **shipped** | `yourpos_owner` |

The same SQL files are used by the dev bootstrap, by the integration-test fixture (Testcontainers) and — for `routines.sql` and `grants.sql` — by the installer, upgrader, `--maintenance upgrade-db`, repair and restore. The installer re-implements the role/database bootstrap natively (it has no `psql`), mirroring `roles-bootstrap.sql` and `database-bootstrap.sql`.

## 2. First run

Prerequisites: Docker with Compose v2, the .NET SDK from `global.json`, `dotnet tool restore` (provides the pinned `dotnet-ef`), and a restored, buildable solution.

```bash
cp dev/.env.example dev/.env      # then replace every CHANGE_ME (see the generator commands in the file)
chmod 600 dev/.env
dev/bootstrap-dev-db.sh           # Windows: pwsh dev/bootstrap-dev-db.ps1
```

Passwords must be at least 16 characters from `[A-Za-z0-9_-]` (safe inside Npgsql connection strings). The scripts refuse placeholder or malformed values.

`--skip-migrations` (`-SkipMigrations`) runs everything except step 4 — useful before the initial migration exists. Without a migrated schema, step 5 is skipped with a warning.

## 3. What the bootstrap does

The order is the same everywhere (installer, test fixture, dev):

| Step | As | What |
|---|---|---|
| 1 | — | `docker compose up -d --wait` |
| 2 | `postgres` (container socket) | `roles-bootstrap.sql`: roles with the `DATABASE.md` §13 attributes, memberships (`pg_signal_backend`, `pg_read_all_data`), `yourpos_app` `search_path = pos`, passwords |
| 3 | `postgres` | `CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0 ENCODING 'UTF8'` if missing (cannot run in a transaction, so the runner issues it), then `database-bootstrap.sql` |
| 4 | `yourpos_owner` (TCP, password) | `dotnet tool run dotnet-ef database update --project src/YourPOS.Infrastructure --startup-project src/YourPOS.Infrastructure` with the owner connection string in `YOURPOS_DESIGN_CONNECTION` (set for that one call, never on the command line) — the initial migration creates the tables and `pg_trgm` in `ext` |
| 5 | `yourpos_owner` | `routines.sql`, then `grants.sql` (each as one transaction) |
| 6 | `yourpos_app` (TCP, password) | Smoke check: connected, not superuser, `search_path = pos` |

Re-run the script after pulling new migrations: every step is idempotent, and steps 4–5 are exactly the production "after every bundle run" sequence.

**Secrets handling.** Passwords are read from `dev/.env` (parsed, never sourced/executed), forwarded to `psql` inside the container by environment-variable *name* (`docker compose exec -e NAME`), and bound as query parameters (`psql \bind`) into `set_config('yourpos.bootstrap_*_password', $1, true)`. `roles-bootstrap.sql` then applies them with `format('… PASSWORD %L')`, with statement and error-statement logging disabled for its session, and clears the settings. Nothing is echoed. `dotnet ef` receives the owner connection string through the `YOURPOS_DESIGN_CONNECTION` environment variable (read by `DesignTimePosDbContextFactory`), set only for that call, so it never appears in a process list. Only the superuser password is passed into the container's environment; the role passwords travel per `exec` call. Dev passwords must still never be reused anywhere else.

**Running the SQL files yourself (e.g. native PostgreSQL on Windows, or a test fixture over Npgsql):**

1. As superuser, in one transaction: `SET log_statement='none'; SET log_min_error_statement='panic'; SET log_error_verbosity='terse';`, then `SELECT set_config('yourpos.bootstrap_owner_password', @p, true)` (and `_app_`, `_backup_`) with bound parameters, then the contents of `roles-bootstrap.sql`.
2. As superuser: `CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0 ENCODING 'UTF8'` (if missing).
3. As superuser connected to `yourpos`: `database-bootstrap.sql`.
4. As `yourpos_owner`: migrations (`MigrateAsync` in the fixture, the bundle in production), then `routines.sql`, then `grants.sql`, each executed as one command/transaction.

The files contain no `psql` meta-commands, so they run unchanged over Npgsql. `routines.sql` and `grants.sql` refuse to run as any role other than `yourpos_owner` (objects must be owned by it); the two bootstrap files refuse to run without superuser.

A native Windows PostgreSQL must listen on `localhost` only; use the `pg_hba.conf` from `SECURITY.md` §9.2.

## 4. Connecting

| Who | How |
|---|---|
| The app (Debug build, Development) | `DOTNET_ENVIRONMENT=Development` and `YOURPOS_DB_PASSWORD=<app password>`; `appsettings.Development.json` targets `localhost:5432/yourpos` as `yourpos_app`. The other credential variables (`YOURPOS_DB_OWNER_PASSWORD`, `YOURPOS_DB_BACKUP_PASSWORD`, `YOURPOS_DB_SUPERUSER_PASSWORD`) are read by `EnvironmentCredentialProvider` only when a dev command needs that role |
| psql as the app | `docker compose -f dev/compose.dev.yaml exec postgres psql -h 127.0.0.1 -U yourpos_app -d yourpos` (prompts for the password) |
| psql as the owner | `docker compose -f dev/compose.dev.yaml exec postgres psql -U yourpos_owner -d yourpos` (container socket) |
| A GUI client | `127.0.0.1:<port>`, database `yourpos`, preferably as `yourpos_app` so privilege bugs show up |

**Port other than 5432.** If 5432 is taken on your machine, set `YOURPOS_DEV_DB_PORT` in `dev/.env`. Configuration sources are deliberately locked down (no environment-variable overrides), so point the app at the port with the installer-owned file it already layers on top: put `{"Database":{"Port":<port>}}` in `<data root>/config/connection.json`, where the data root is `%ProgramData%\YourPOS` on Windows, `~/.local/share/YourPOS-dev` on Linux, or the `Paths:DataRoot` override of the Development configuration (`YourPosPaths`).

## 5. Reset

```bash
dev/reset-dev-db.sh               # Windows: pwsh dev/reset-dev-db.ps1
```

Interactive only; you must type `delete-dev-data`. It runs `docker compose down` for project `yourpos-dev` (containers and network), checks that volume `yourpos_dev_pgdata` carries the `com.docker.compose.project=yourpos-dev` label, and removes only that volume. Then run the bootstrap again. It never touches other containers, volumes or databases. There is no "reset" in any shipped artifact.

**Databases created before 2026-10-05 (P2-2).** The bootstrap now creates `yourpos` with the builtin `C.UTF-8` provider, and `database-bootstrap.sql` and the health check refuse an older libc-collated database (SQLSTATE `22023` / health kind `Collation`). If your dev database predates this, run the reset above and bootstrap again; dev data is disposable.

## 6. Privilege summary (result of `grants.sql`)

| Class | Tables | `yourpos_app` |
|---|---|---|
| Append-only history | `sales`, `sale_items`, `payments`, `returns`, `return_items`, `purchases`, `purchase_items`, `stock_movements`, `cash_movements`, `audit_logs` | `SELECT, INSERT` |
| One-time void | `expenses` | `SELECT, INSERT`, `UPDATE (voided_at, voided_by_user_id, void_reason)` |
| Gapless counters | `document_counters` | `SELECT`, `UPDATE (next_number)` |
| Configuration / transient | `barcodes`, `role_permissions`, `checkout_drafts` | `SELECT, INSERT, UPDATE, DELETE` |
| Read-only | `permissions`, `document_number_retirements`, `__EFMigrationsHistory` | `SELECT` |
| Mutable master/config, never deleted | `categories`, `products`, `inventory_items`, `customers`, `suppliers`, `expense_categories`, `users`, `owner_recovery`, `roles`, `cash_sessions`, `application_settings`, `license_information` | `SELECT, INSERT, UPDATE` |

Also: `CONNECT` on the database (app and backup only; `PUBLIC` revoked), `USAGE` on `pos` and `ext` (no `CREATE`; `public` closed), `USAGE, SELECT` on sequences, no `TRUNCATE`/`REFERENCES`/`TRIGGER`, no `EXECUTE` on `pos` routines. Default privileges for tables `yourpos_owner` creates later in `pos`: `SELECT` only (fail closed). A table in `pos` missing from the matrix keeps `SELECT` only and `grants.sql` raises a `WARNING`; a matrix table missing from the schema makes `grants.sql` fail. `yourpos_backup` has `CONNECT` plus `pg_read_all_data`; `yourpos_owner` owns everything.

Triggers (`routines.sql`): `trg_cash_sessions_guard`, `trg_expenses_void_once`, `trg_users_owner_invariant`. Their errors use the SQLSTATEs `YP001`–`YP005` with the message prefixes documented in the header of `routines.sql`.

## 7. Integration tests

The Testcontainers fixture starts a disposable `postgres:17`, runs the same bootstrap (steps 2–3 over Npgsql as the container superuser), applies the migrations through `MigrateAsync` as `yourpos_owner`, then `routines.sql` and `grants.sql`, and runs tests as `yourpos_app` (`DATABASE.md` §15). It needs Docker, never the dev compose stack.
