#!/usr/bin/env bash
# YourPOS — bootstrap the local DEVELOPMENT database (DATABASE.md §15, docs/DEVELOPMENT-DATABASE.md).
# DEVELOPMENT ONLY: customer machines are provisioned by the installer, never by this script or Docker.
#
# Steps (idempotent; safe to re-run at any time, e.g. after pulling new migrations):
#   1. docker compose up the dev PostgreSQL (dev/compose.dev.yaml) and wait until healthy
#   2. as superuser:      roles-bootstrap.sql (yourpos_owner / yourpos_app / yourpos_backup, passwords from dev/.env)
#   3. as superuser:      CREATE DATABASE yourpos OWNER yourpos_owner (if missing), database-bootstrap.sql
#   4. as yourpos_owner:  EF Core migrations (dotnet-ef local tool, password auth over TCP)
#   5. as yourpos_owner:  routines.sql, then grants.sql
#   6. smoke check:       connect as yourpos_app over TCP and verify it is not privileged
#
# Passwords are never echoed and never placed on any command line: they reach psql through environment variables
# forwarded by name (`docker compose exec -e NAME`) and are bound as query parameters (psql \bind); `dotnet ef` reads
# the owner connection string from YOURPOS_DESIGN_CONNECTION (DesignTimePosDbContextFactory), set for that one
# command only.
#
# Usage: dev/bootstrap-dev-db.sh [--skip-migrations] [--help]

set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd -- "$script_dir/.." && pwd)"
sql_dir="$repo_root/src/YourPOS.Infrastructure/Persistence/Sql"
env_file="$script_dir/.env"
compose=(docker compose -f "$script_dir/compose.dev.yaml" --env-file "$env_file")

skip_migrations=false
for arg in "$@"; do
    case "$arg" in
        --skip-migrations) skip_migrations=true ;;
        -h|--help) sed -n '2,18p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "Unknown argument: $arg (see --help)" >&2; exit 2 ;;
    esac
done

die() { echo "ERROR: $*" >&2; exit 1; }
step() { printf '\n==> %s\n' "$*"; }

# ---------------------------------------------------------------------------------------------------------------------
# Configuration from dev/.env (parsed, not sourced, so the file can never execute code).
# ---------------------------------------------------------------------------------------------------------------------
[[ -f "$env_file" ]] || die "dev/.env not found. Copy dev/.env.example to dev/.env and set every CHANGE_ME value."

read_env() {
    local name="$1" line value=""
    while IFS= read -r line || [[ -n "$line" ]]; do
        line="${line%$'\r'}"
        if [[ "$line" == "$name="* ]]; then
            value="${line#*=}"
            value="${value%\"}"; value="${value#\"}"
            value="${value%\'}"; value="${value#\'}"
        fi
    done < "$env_file"
    printf '%s' "$value"
}

YOURPOS_DB_SUPERUSER_PASSWORD="$(read_env YOURPOS_DB_SUPERUSER_PASSWORD)"
YOURPOS_DB_OWNER_PASSWORD="$(read_env YOURPOS_DB_OWNER_PASSWORD)"
YOURPOS_DB_PASSWORD="$(read_env YOURPOS_DB_PASSWORD)"
YOURPOS_DB_BACKUP_PASSWORD="$(read_env YOURPOS_DB_BACKUP_PASSWORD)"
port="$(read_env YOURPOS_DEV_DB_PORT)"
port="${port:-5432}"

for name in YOURPOS_DB_SUPERUSER_PASSWORD YOURPOS_DB_OWNER_PASSWORD YOURPOS_DB_PASSWORD YOURPOS_DB_BACKUP_PASSWORD; do
    value="${!name}"
    [[ -n "$value" && "$value" != *CHANGE_ME* ]] || die "$name is not set in dev/.env."
    [[ "$value" =~ ^[A-Za-z0-9_-]{16,}$ ]] || die "$name must be at least 16 characters from [A-Za-z0-9_-] (see dev/.env.example)."
done
[[ "$port" =~ ^[0-9]+$ ]] && (( port >= 1 && port <= 65535 )) || die "YOURPOS_DEV_DB_PORT must be a TCP port number."

# Exported only for the `docker compose exec -e NAME` forwarding below (values never appear in argv).
export YOURPOS_DB_OWNER_PASSWORD YOURPOS_DB_PASSWORD YOURPOS_DB_BACKUP_PASSWORD

# NOTICEs ("already exists, skipping") are noise on re-runs; WARNINGs (e.g. an unclassified table in grants.sql) still show.
quiet=(-e "PGOPTIONS=-c client_min_messages=warning")
psql_super() { "${compose[@]}" exec -T "${quiet[@]}" postgres psql -X -q -v ON_ERROR_STOP=1 -U postgres "$@"; }
psql_owner() { "${compose[@]}" exec -T "${quiet[@]}" postgres psql -X -q -v ON_ERROR_STOP=1 -U yourpos_owner -d yourpos "$@"; }

# ---------------------------------------------------------------------------------------------------------------------
step "1/6 Starting the dev PostgreSQL (127.0.0.1:$port)"
"${compose[@]}" up -d --wait postgres

# ---------------------------------------------------------------------------------------------------------------------
step "2/6 Roles (superuser): roles-bootstrap.sql"
{
    cat <<'PSQL'
SET log_statement = 'none';
SET log_min_error_statement = 'panic';
SET log_error_verbosity = 'terse';
\getenv owner_pw YOURPOS_DB_OWNER_PASSWORD
\getenv app_pw YOURPOS_DB_PASSWORD
\getenv backup_pw YOURPOS_DB_BACKUP_PASSWORD
SELECT set_config('yourpos.bootstrap_owner_password', $1, true) \bind :owner_pw \g /dev/null
SELECT set_config('yourpos.bootstrap_app_password', $1, true) \bind :app_pw \g /dev/null
SELECT set_config('yourpos.bootstrap_backup_password', $1, true) \bind :backup_pw \g /dev/null
PSQL
    cat "$sql_dir/roles-bootstrap.sql"
} | "${compose[@]}" exec -T "${quiet[@]}" \
        -e YOURPOS_DB_OWNER_PASSWORD -e YOURPOS_DB_PASSWORD -e YOURPOS_DB_BACKUP_PASSWORD \
        postgres psql -X -q -v ON_ERROR_STOP=1 -U postgres -d postgres -1

# ---------------------------------------------------------------------------------------------------------------------
step "3/6 Database and schemas (superuser): yourpos, database-bootstrap.sql"
psql_super -d postgres <<'PSQL'
SELECT 'CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0 ENCODING ''UTF8'' LOCALE_PROVIDER builtin BUILTIN_LOCALE ''C.UTF-8'' LC_COLLATE ''C.UTF-8'' LC_CTYPE ''C.UTF-8'''
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'yourpos') \gexec
PSQL
psql_super -d yourpos -1 < "$sql_dir/database-bootstrap.sql"

# ---------------------------------------------------------------------------------------------------------------------
if [[ "$skip_migrations" == true ]]; then
    step "4/6 Migrations: skipped (--skip-migrations)"
else
    step "4/6 Migrations (yourpos_owner): dotnet ef database update"
    (
        cd "$repo_root"
        # Exported in this subshell only, so the secret is in the environment of dotnet-ef alone, never in argv.
        export YOURPOS_DESIGN_CONNECTION="Host=127.0.0.1;Port=$port;Database=yourpos;Username=yourpos_owner;Password=$YOURPOS_DB_OWNER_PASSWORD;SSL Mode=Disable;Include Error Detail=false"
        dotnet tool run dotnet-ef database update \
            --project src/YourPOS.Infrastructure \
            --startup-project src/YourPOS.Infrastructure
    ) || die "Migrations failed. Run 'dotnet tool restore' and build the solution first, or use --skip-migrations."
fi

# ---------------------------------------------------------------------------------------------------------------------
step "5/6 Routines and grants (yourpos_owner): routines.sql, grants.sql"
migrated="$(psql_owner -At -c "SELECT to_regclass('pos.users') IS NOT NULL AND to_regclass('pos.cash_sessions') IS NOT NULL AND to_regclass('pos.expenses') IS NOT NULL")"
if [[ "$migrated" == "t" ]]; then
    psql_owner -1 < "$sql_dir/routines.sql"
    psql_owner -1 < "$sql_dir/grants.sql"
else
    echo "WARNING: schema pos is not migrated yet; routines.sql and grants.sql were NOT applied." >&2
    echo "         Re-run this script once the initial migration exists." >&2
fi

# ---------------------------------------------------------------------------------------------------------------------
step "6/6 Smoke check: yourpos_app over TCP (password auth)"
PGPASSWORD="$YOURPOS_DB_PASSWORD" "${compose[@]}" exec -T -e PGPASSWORD postgres \
    psql -X -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -U yourpos_app -d yourpos -At -c \
    "SELECT 'connected as ' || current_user || ', superuser=' || (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) || ', search_path=' || current_setting('search_path')"

cat <<EOF

Development database ready: Host=localhost Port=$port Database=yourpos (127.0.0.1 only).

Next steps
  - Run the app in Development (Debug build) with the app credential from dev/.env:
        export DOTNET_ENVIRONMENT=Development
        export YOURPOS_DB_PASSWORD=<value of YOURPOS_DB_PASSWORD in dev/.env>
    Owner / backup / superuser credentials, when a dev command needs them:
        YOURPOS_DB_OWNER_PASSWORD, YOURPOS_DB_BACKUP_PASSWORD, YOURPOS_DB_SUPERUSER_PASSWORD
  - Port $port: appsettings.Development.json uses 5432; for another port see docs/DEVELOPMENT-DATABASE.md.
  - psql as the app role:   docker compose -f dev/compose.dev.yaml exec postgres psql -h 127.0.0.1 -U yourpos_app -d yourpos
  - After pulling new migrations, re-run: dev/bootstrap-dev-db.sh
  - Start over (deletes ALL dev data):   dev/reset-dev-db.sh
EOF
