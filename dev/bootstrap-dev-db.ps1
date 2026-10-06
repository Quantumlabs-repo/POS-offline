#Requires -Version 7.0
<#
.SYNOPSIS
    YourPOS - bootstrap the local DEVELOPMENT database (PowerShell twin of dev/bootstrap-dev-db.sh).
.DESCRIPTION
    DEVELOPMENT ONLY: customer machines are provisioned by the installer, never by this script or Docker.
    Idempotent; safe to re-run at any time (e.g. after pulling new migrations):
      1. docker compose up the dev PostgreSQL (dev/compose.dev.yaml) and wait until healthy
      2. as superuser:      roles-bootstrap.sql (yourpos_owner / yourpos_app / yourpos_backup, passwords from dev/.env)
      3. as superuser:      CREATE DATABASE yourpos OWNER yourpos_owner (if missing), database-bootstrap.sql
      4. as yourpos_owner:  EF Core migrations (dotnet-ef local tool, password auth over TCP)
      5. as yourpos_owner:  routines.sql, then grants.sql
      6. smoke check:       connect as yourpos_app over TCP and verify it is not privileged
    Passwords are never echoed and never placed on any command line: they reach psql through environment variables
    forwarded by name ('docker compose exec -e NAME') and are bound as query parameters (psql \bind); 'dotnet ef'
    reads the owner connection string from YOURPOS_DESIGN_CONNECTION (DesignTimePosDbContextFactory), set only for
    that command and restored right after it.
.PARAMETER SkipMigrations
    Skip step 4 (for example before the initial migration exists).
#>
[CmdletBinding()]
param(
    [switch] $SkipMigrations
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$sqlDir = Join-Path $repoRoot 'src/YourPOS.Infrastructure/Persistence/Sql'
$envFile = Join-Path $PSScriptRoot '.env'
$compose = @('compose', '-f', (Join-Path $PSScriptRoot 'compose.dev.yaml'), '--env-file', $envFile)
# NOTICEs ("already exists, skipping") are noise on re-runs; WARNINGs (e.g. an unclassified table) still show.
$quiet = @('-e', 'PGOPTIONS=-c client_min_messages=warning')

function Write-Step([string] $text) { Write-Host "`n==> $text" }

function Invoke-Native {
    param([string] $What, [scriptblock] $Command)
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)." }
}

# ---------------------------------------------------------------------------------------------------------------------
# Configuration from dev/.env (parsed, never executed).
# ---------------------------------------------------------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $envFile)) {
    throw 'dev/.env not found. Copy dev/.env.example to dev/.env and set every CHANGE_ME value.'
}

$settings = @{}
foreach ($line in Get-Content -LiteralPath $envFile) {
    if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
        $settings[$Matches[1]] = $Matches[2].Trim().Trim('"').Trim("'")
    }
}

$passwordNames = 'YOURPOS_DB_SUPERUSER_PASSWORD', 'YOURPOS_DB_OWNER_PASSWORD', 'YOURPOS_DB_PASSWORD', 'YOURPOS_DB_BACKUP_PASSWORD'
foreach ($name in $passwordNames) {
    $value = $settings[$name]
    if ([string]::IsNullOrEmpty($value) -or $value.Contains('CHANGE_ME')) { throw "$name is not set in dev/.env." }
    if ($value -cnotmatch '^[A-Za-z0-9_-]{16,}$') { throw "$name must be at least 16 characters from [A-Za-z0-9_-] (see dev/.env.example)." }
}
$port = if ([string]::IsNullOrEmpty($settings['YOURPOS_DEV_DB_PORT'])) { 5432 } else { [int] $settings['YOURPOS_DEV_DB_PORT'] }
if ($port -lt 1 -or $port -gt 65535) { throw 'YOURPOS_DEV_DB_PORT must be a TCP port number.' }

# Forwarded by name to 'docker compose exec -e NAME'; restored in 'finally' so the session does not keep them.
$forwarded = 'YOURPOS_DB_OWNER_PASSWORD', 'YOURPOS_DB_PASSWORD', 'YOURPOS_DB_BACKUP_PASSWORD', 'PGPASSWORD', 'YOURPOS_DESIGN_CONNECTION'
$previous = @{}
foreach ($name in $forwarded) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }

try {
    $env:YOURPOS_DB_OWNER_PASSWORD = $settings['YOURPOS_DB_OWNER_PASSWORD']
    $env:YOURPOS_DB_PASSWORD = $settings['YOURPOS_DB_PASSWORD']
    $env:YOURPOS_DB_BACKUP_PASSWORD = $settings['YOURPOS_DB_BACKUP_PASSWORD']

    # -----------------------------------------------------------------------------------------------------------------
    Write-Step "1/6 Starting the dev PostgreSQL (127.0.0.1:$port)"
    Invoke-Native 'docker compose up' { & docker @compose up -d --wait postgres }

    # -----------------------------------------------------------------------------------------------------------------
    Write-Step '2/6 Roles (superuser): roles-bootstrap.sql'
    $rolesHeader = @'
SET log_statement = 'none';
SET log_min_error_statement = 'panic';
SET log_error_verbosity = 'terse';
\getenv owner_pw YOURPOS_DB_OWNER_PASSWORD
\getenv app_pw YOURPOS_DB_PASSWORD
\getenv backup_pw YOURPOS_DB_BACKUP_PASSWORD
SELECT set_config('yourpos.bootstrap_owner_password', $1, true) \bind :owner_pw \g /dev/null
SELECT set_config('yourpos.bootstrap_app_password', $1, true) \bind :app_pw \g /dev/null
SELECT set_config('yourpos.bootstrap_backup_password', $1, true) \bind :backup_pw \g /dev/null
'@
    $rolesScript = $rolesHeader + "`n" + (Get-Content -LiteralPath (Join-Path $sqlDir 'roles-bootstrap.sql') -Raw)
    Invoke-Native 'roles-bootstrap.sql' {
        $rolesScript | & docker @compose exec -T @quiet `
            -e YOURPOS_DB_OWNER_PASSWORD -e YOURPOS_DB_PASSWORD -e YOURPOS_DB_BACKUP_PASSWORD `
            postgres psql -X -q -v ON_ERROR_STOP=1 -U postgres -d postgres -1
    }

    # -----------------------------------------------------------------------------------------------------------------
    Write-Step '3/6 Database and schemas (superuser): yourpos, database-bootstrap.sql'
    $createDb = @'
SELECT 'CREATE DATABASE yourpos OWNER yourpos_owner TEMPLATE template0 ENCODING ''UTF8'' LOCALE_PROVIDER builtin BUILTIN_LOCALE ''C.UTF-8'' LC_COLLATE ''C.UTF-8'' LC_CTYPE ''C.UTF-8'''
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'yourpos') \gexec
'@
    Invoke-Native 'CREATE DATABASE' {
        $createDb | & docker @compose exec -T @quiet postgres psql -X -q -v ON_ERROR_STOP=1 -U postgres -d postgres
    }
    Invoke-Native 'database-bootstrap.sql' {
        Get-Content -LiteralPath (Join-Path $sqlDir 'database-bootstrap.sql') -Raw |
            & docker @compose exec -T @quiet postgres psql -X -q -v ON_ERROR_STOP=1 -U postgres -d yourpos -1
    }

    # -----------------------------------------------------------------------------------------------------------------
    if ($SkipMigrations) {
        Write-Step '4/6 Migrations: skipped (-SkipMigrations)'
    }
    else {
        Write-Step '4/6 Migrations (yourpos_owner): dotnet ef database update'
        Push-Location $repoRoot
        try {
            # In the process environment of dotnet-ef only for this command; never in argv.
            $env:YOURPOS_DESIGN_CONNECTION = "Host=127.0.0.1;Port=$port;Database=yourpos;Username=yourpos_owner;Password=$($settings['YOURPOS_DB_OWNER_PASSWORD']);SSL Mode=Disable;Include Error Detail=false"
            & dotnet tool run dotnet-ef database update `
                --project src/YourPOS.Infrastructure `
                --startup-project src/YourPOS.Infrastructure
            if ($LASTEXITCODE -ne 0) {
                throw "Migrations failed. Run 'dotnet tool restore' and build the solution first, or use -SkipMigrations."
            }
        }
        finally {
            [Environment]::SetEnvironmentVariable('YOURPOS_DESIGN_CONNECTION', $previous['YOURPOS_DESIGN_CONNECTION'])
            Pop-Location
        }
    }

    # -----------------------------------------------------------------------------------------------------------------
    Write-Step '5/6 Routines and grants (yourpos_owner): routines.sql, grants.sql'
    $migrated = & docker @compose exec -T @quiet postgres psql -X -q -v ON_ERROR_STOP=1 -U yourpos_owner -d yourpos -At -c `
        "SELECT to_regclass('pos.users') IS NOT NULL AND to_regclass('pos.cash_sessions') IS NOT NULL AND to_regclass('pos.expenses') IS NOT NULL"
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect schema pos.' }
    if (($migrated | Out-String).Trim() -eq 't') {
        foreach ($file in 'routines.sql', 'grants.sql') {
            Invoke-Native $file {
                Get-Content -LiteralPath (Join-Path $sqlDir $file) -Raw |
                    & docker @compose exec -T @quiet postgres psql -X -q -v ON_ERROR_STOP=1 -U yourpos_owner -d yourpos -1
            }
        }
    }
    else {
        Write-Warning 'Schema pos is not migrated yet; routines.sql and grants.sql were NOT applied. Re-run this script once the initial migration exists.'
    }

    # -----------------------------------------------------------------------------------------------------------------
    Write-Step '6/6 Smoke check: yourpos_app over TCP (password auth)'
    $env:PGPASSWORD = $settings['YOURPOS_DB_PASSWORD']
    Invoke-Native 'yourpos_app smoke check' {
        & docker @compose exec -T -e PGPASSWORD postgres psql -X -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -U yourpos_app -d yourpos -At -c `
            "SELECT 'connected as ' || current_user || ', superuser=' || (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) || ', search_path=' || current_setting('search_path')"
    }
}
finally {
    foreach ($name in $forwarded) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
}

Write-Host @"

Development database ready: Host=localhost Port=$port Database=yourpos (127.0.0.1 only).

Next steps
  - Run the app in Development (Debug build) with the app credential from dev/.env:
        `$env:DOTNET_ENVIRONMENT = 'Development'
        `$env:YOURPOS_DB_PASSWORD = '<value of YOURPOS_DB_PASSWORD in dev/.env>'
    Owner / backup / superuser credentials, when a dev command needs them:
        YOURPOS_DB_OWNER_PASSWORD, YOURPOS_DB_BACKUP_PASSWORD, YOURPOS_DB_SUPERUSER_PASSWORD
  - Port ${port}: appsettings.Development.json uses 5432; for another port see docs/DEVELOPMENT-DATABASE.md.
  - psql as the app role:   docker compose -f dev/compose.dev.yaml exec postgres psql -h 127.0.0.1 -U yourpos_app -d yourpos
  - After pulling new migrations, re-run: dev/bootstrap-dev-db.ps1
  - Start over (deletes ALL dev data):   dev/reset-dev-db.ps1
"@
