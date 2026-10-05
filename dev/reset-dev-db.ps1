#Requires -Version 7.0
<#
.SYNOPSIS
    YourPOS - DELETE the local DEVELOPMENT database (PowerShell twin of dev/reset-dev-db.sh).
.DESCRIPTION
    DEVELOPMENT ONLY. Scope: exactly the dev compose project 'yourpos-dev' and its named volume 'yourpos_dev_pgdata'.
    It never touches any other container, volume or database, and has nothing to do with customer machines.
    After you type the confirmation word: 'docker compose down' (volumes kept), then verify that the volume belongs
    to compose project 'yourpos-dev' and remove only that volume. Run dev/bootstrap-dev-db.ps1 afterwards.
    Interactive only; there is no non-interactive bypass.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$project = 'yourpos-dev'
$volume = 'yourpos_dev_pgdata'
$confirmWord = 'delete-dev-data'
$envFile = Join-Path $PSScriptRoot '.env'
$compose = @('compose', '-f', (Join-Path $PSScriptRoot 'compose.dev.yaml'))
if (Test-Path -LiteralPath $envFile) {
    $compose += @('--env-file', $envFile)
}
else {
    # compose.dev.yaml requires the superuser password variable even for 'down'; any value works here.
    $env:YOURPOS_DB_SUPERUSER_PASSWORD = 'unused-for-down'
}

if ([Console]::IsInputRedirected) {
    throw 'reset-dev-db.ps1 must be run interactively (it deletes data).'
}

Write-Host @"
This permanently deletes the YourPOS DEVELOPMENT database:
  compose project : $project
  docker volume   : $volume  (all dev data: schema, users, sales, ...)
Nothing else is touched.
"@
$answer = Read-Host "Type '$confirmWord' to continue"
if ($answer -cne $confirmWord) {
    Write-Host 'Aborted; nothing was changed.'
    exit 1
}

& docker @compose down
if ($LASTEXITCODE -ne 0) { throw 'docker compose down failed.' }

& docker volume inspect $volume *> $null
if ($LASTEXITCODE -eq 0) {
    $ownerProject = & docker volume inspect --format '{{ index .Labels "com.docker.compose.project" }}' $volume
    if ($ownerProject -ne $project) {
        throw "Volume $volume is not owned by compose project $project (label: '$ownerProject'); refusing to delete it."
    }
    & docker volume rm $volume | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not remove volume $volume." }
    Write-Host "Removed volume $volume."
}
else {
    Write-Host "Volume $volume does not exist; nothing to delete."
}

Write-Host 'Done. Run dev/bootstrap-dev-db.ps1 to create a fresh development database.'
