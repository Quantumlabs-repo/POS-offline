# YourPOS

YourPOS is a Windows desktop point-of-sale system for small retail stores. It runs one checkout on one PC with a local PostgreSQL database. It works fully offline, uses a yearly offline license, and ships in English and Arabic (right-to-left), switchable at runtime.

> **Status:** Phase 0, Planning and Architecture, is *done*, and the owner answered the open product questions and finalized the V1 decisions on 2026-09-30 (decisions U1–U14). The repository contains documentation only; no code has been written yet. See [`docs/ROADMAP.md`](docs/ROADMAP.md).

## Locked product decisions

These come from `CLAUDE.md` §47, plus the owner decisions of 2026-09-30 (`docs/ROADMAP.md`, U1–U14). Only the owner can change them.

| Decision | Value |
|---|---|
| Platform | Windows desktop |
| Language / framework | C#, .NET + WPF (MVVM) |
| Architecture | Layered / clean architecture |
| Database | PostgreSQL, on the local machine |
| Checkout count | 1 |
| Internet dependency | None |
| Cloud backend | None |
| Licensing | Offline yearly license, with required clock-rollback protection |
| Receipt printing | Supported (80 mm first, 58 mm where practical). The receipt printer and cash drawer are **optional hardware**, enabled per PC under Settings → Hardware; sales work with neither (U10) |
| Barcode support | Required |
| Backup/restore | Required |
| UI languages | English (LTR) and Arabic (RTL) in V1, runtime switch, per-user preference; Western digits in both (U1) |
| Invoice numbering | Strictly sequential and gapless, assigned only when a sale completes (U2); never reused, so a restore of an older backup retires (records) the skipped range instead of reissuing it (U2-R) |
| Cost method | Moving weighted-average cost (U7); Owner-only audited correction (U14) |
| Design skills | Taste + Impeccable, mandatory for all UI work; every screen reviewed in LTR and RTL |
| Implementation | Agent-based, phase by phase |

## Stack

- .NET 10 LTS. WPF with CommunityToolkit.Mvvm. `Microsoft.Extensions.Hosting` for DI, configuration, and logging.
- PostgreSQL 17+, accessed through Npgsql and Entity Framework Core (snake_case naming).
- Serilog for structured logs, written as rolling files under `%ProgramData%\YourPOS\logs`.
- An in-house command/query dispatcher with pipeline behaviors: validation → authorization → license policy → transaction → audit.
- Tests use xUnit. Integration tests run against a disposable PostgreSQL in Docker via Testcontainers. Docker is for development and testing only; customer machines never need it.

## Repository layout

```text
src/
  YourPOS.Domain           Business rules, entities, value objects (no I/O)
  YourPOS.Application      Use cases, pipeline, ports
  YourPOS.Infrastructure   EF Core/PostgreSQL, printing, backup, config, license adapter
  YourPOS.Licensing        Offline license verification and anti-rollback (standalone)
  YourPOS.Desktop          WPF application (composition root)
tools/
  YourPOS.LicenseManager   Owner-only license signing tool (never shipped)
tests/
  YourPOS.Domain.Tests, YourPOS.Application.Tests, YourPOS.Infrastructure.Tests,
  YourPOS.Licensing.Tests, YourPOS.IntegrationTests
docs/                      Architecture and product documentation
```

## Documentation

| Document | Contents |
|---|---|
| [`CLAUDE.md`](CLAUDE.md) | Governing project specification |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Requirements, modules, domain model, transactions, pipeline, MVVM, errors, logging, ADRs |
| [`docs/ROADMAP.md`](docs/ROADMAP.md) | Phases 0–18 and Final Quality, with exit criteria and status; Phase 0 decision log (D1–D17, review fixes R1–R22) and the owner decisions U1–U14 (Q1–Q9 answered, then the V1 finalization U10–U14) |
| [`docs/DATABASE.md`](docs/DATABASE.md) | PostgreSQL schema, constraints, indexes, migrations |
| [`docs/LICENSING.md`](docs/LICENSING.md) | Offline license format, verification, anti-rollback, License Manager |
| [`docs/SECURITY.md`](docs/SECURITY.md) | Threat model, passwords, permissions matrix, secrets, credential storage |
| [`docs/DESIGN-SYSTEM.md`](docs/DESIGN-SYSTEM.md) | Visual language, WPF tokens and components, keyboard rules |
| [`docs/BACKUP-RESTORE.md`](docs/BACKUP-RESTORE.md) | Backup, retention, validation, restore procedure |
| [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) | Installer, PostgreSQL provisioning, upgrade, uninstall |
| [`docs/CONVENTIONS.md`](docs/CONVENTIONS.md) | Coding conventions, build and test commands |

## Development notes

- Development happens on Linux. Everything builds there, and WPF projects compile with `EnableWindowsTargeting`. The UI, printing, scanner, DPAPI, and installer, however, must be run and verified on Windows.
- Unit tests and the PostgreSQL integration tests (which need Docker) run on Linux.
- Never commit secrets or license signing keys (see `.gitignore` and `docs/SECURITY.md`).

## Build and test

Requires the .NET 10 SDK (pinned in `global.json`); integration tests need Docker.

```bash
dotnet restore YourPOS.sln
dotnet build YourPOS.sln -warnaserror
dotnet test --solution YourPOS.sln            # Microsoft.Testing.Platform runner (global.json)
YOURPOS_REQUIRE_DOCKER=1 dotnet test --solution YourPOS.sln   # fail instead of skip when Docker is missing
```

Run a Debug build of the desktop app with `DOTNET_ENVIRONMENT=Development` (on Windows; Release builds ignore it and are always Production). Until Phase 15, a non-Development start fails on purpose (no license adapter yet). In Development, the database password comes from `YOURPOS_DB_PASSWORD`; see `docs/CONVENTIONS.md`.
