# YourPOS — Coding Conventions

Derived from the checked-in build files (`Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `global.json`) and `CLAUDE.md`. Where this file and `docs/ARCHITECTURE.md` disagree, ARCHITECTURE wins; fix this file.

## 1. Build settings (`Directory.Build.props`)

Every project gets:

- `Nullable` enabled, `ImplicitUsings` enabled, `LangVersion` latest.
- `TreatWarningsAsErrors` — a warning is a build failure. `AnalysisLevel` latest, `EnforceCodeStyleInBuild` (the `.editorconfig` rules marked `warning` break the build).
- `GenerateDocumentationFile` (needed so IDE0005 "unused using" runs at build time). CS1591 (missing XML doc) is suppressed, but **an XML doc that exists must be complete** (for example CS1573: a `<param>` for every parameter once one is documented).
- `CA1416` (platform compatibility) is an error: Windows-only APIs are allowed only inside `[SupportedOSPlatform("windows")]` classes that sit behind an interface (ARCHITECTURE §2.2).
- `EnableWindowsTargeting` so the WPF projects compile on Linux.
- Test projects (name ends in `Tests`) are executables for Microsoft.Testing.Platform and suppress CA1707 (underscores in test names), CA1515 and CA2007.

## 2. Packages and references

- **Central package management:** versions live only in `Directory.Packages.props`; a `PackageReference` never carries a `Version`.
- **Adding a package or a project reference needs Project Lead approval.** New packages must respect the layer table in ARCHITECTURE §2.2, which the architecture tests enforce:
  - Domain: BCL only, no package or project references.
  - Application: Domain + `Microsoft.Extensions.DependencyInjection.Abstractions` + `Microsoft.Extensions.Logging.Abstractions`.
  - Licensing: BCL, `System.Security.Cryptography.ProtectedData`, `BouncyCastle.Cryptography` (verify only); no YourPOS project (D4).
  - Presentation: Application (+ Domain transitively) + `CommunityToolkit.Mvvm` + the DI/Logging abstractions; never Infrastructure, Licensing, Desktop, EF Core, Npgsql, Serilog or WPF assemblies.
  - Desktop: Application + Presentation + Infrastructure (Infrastructure types only in `App.xaml.cs` / `CompositionRoot.cs`).
  - LicenseManager: Licensing only.
- NuGet restore needs network access. Restore once (`dotnet restore YourPOS.sln`), then build and test with `--no-restore`.

## 3. Naming and layout

- Domain names that state the responsibility (`SaleService`, `ReceiptPrinter`, `LicenseValidator`). No `Helper`, `Manager`, `Utils`, `Common`, `Misc`, `Data2`, `TempService` unless the name is precisely right (CLAUDE.md §38). `YourPOS.LicenseManager` and the `Common` folder of Application (Result/Error types) are the reviewed exceptions.
- File-scoped namespaces; `using` directives outside the namespace, `System` first.
- Private fields `_camelCase`; private constants `PascalCase`; interfaces `I`-prefixed.
- Async methods end in `Async` and take a `CancellationToken` (named `ct`) where the call can be cancelled.
- Braces are always required. `readonly` wherever a field is never reassigned.
- One public type per file, except small closely related declarations (attribute sets, contract interfaces, partial classes split by concern such as `RestrictedModePolicy.Table.cs`).
- Commands end in `Command`, queries in `Query`, handlers in `Handler`. Command names are the canonical names in `LICENSING.md` §6.2 (the policy table is keyed by type name).

## 4. Application code

- **Expected failures return `Result`/`Result<T>` with an `Error`; they never throw** (ARCHITECTURE §13.1). Exceptions are for programming errors and infrastructure failures; the latter are caught once, in `CorrelationBehavior`.
- **Errors are codes, not text.** `Error.Code` is a stable constant (`ErrorCodes` or a module error class), `MessageKey` defaults to `Error.{Code}`, and arguments go in `Args`. Application and Domain never produce user-facing strings (ARCHITECTURE §11.6).
- Every command and query carries **exactly one** of `[RequiresPermission]`, `[RequiresAuthenticatedUser]`, `[AllowAnonymous]`, and has exactly one handler. `[SystemOperation]` only with `[RequiresPermission]`; `[CommitsOnFailure]` only on `LoginCommand`, `UnlockSessionCommand`, `RequestOverrideCommand`, `RecoverOwnerPasswordCommand`. Commands that change financial or stock data carry `[Transactional]`.
- Every new command is added to `RestrictedModePolicy` **and** the `LICENSING.md` §6.2 table in the same change.
- Money and quantities are `decimal` (fixed-precision `numeric` in PostgreSQL). No `float`/`double` in Domain or Application.
- Time comes from `IClock` (Domain receives `now` as an argument); never `DateTime.Now`.
- **`ConfigureAwait(false)`** on every `await` in Application, Infrastructure and Licensing (CA2007 is a warning, therefore an error, in those projects). Presentation (ViewModels and presentation services) and Desktop do **not** use it, so continuations return to the UI thread; CA2007 stays off for both in `.editorconfig`. Never block with `.Result` or `.Wait()`.

## 5. Presentation and Desktop (MVVM)

- **Where code goes.** ViewModels, presentation-service contracts and implementations, localization logic (`LocalizationService`, `LocalizedText`, plural rules), formatting/parsing (`MoneyFormatter`, `NumericInputParser`) and error text (`ErrorText`) live in `YourPOS.Presentation` (net10.0, WPF-free, unit-tested in `YourPOS.Presentation.Tests`). `YourPOS.Desktop` holds only views/XAML, resource dictionaries, WPF adapters (markup extensions, converters, attached properties, windows, `ResxStringTable`) and the composition root. If a class does not need a WPF type, it belongs in Presentation.
- Presentation never uses `System.Windows`, `MessageBox`, Infrastructure or `DbContext` (source scan + assembly-reference tests).
- ViewModels call only `IDispatcher`, `INavigationService`, `IDialogService` and presentation services. No `DbContext`, repositories, EF Core or Infrastructure types (tested by source scan).
- **No business logic in code-behind.** Code-behind is limited to focus, scanner listener attachment and animations.
- No `MessageBox` in ViewModels; dialogs go through `IDialogService`.
- Styles and resources come from the shared design-system dictionaries (`docs/DESIGN-SYSTEM.md`); no per-screen ad-hoc styles.

## 6. Localization (ARCHITECTURE §11.6)

- All UI text lives in `src/YourPOS.Desktop/Resources/Strings.resx` (English, neutral) and `Strings.ar.resx` (Arabic). Receipt text lives in `ReceiptStrings.resx` / `ReceiptStrings.ar.resx`.
- XAML uses `{loc:Tr Key}` (or a binding) for every text-bearing property. No literal text, no `x:Static`/`StaticResource` for text. Glyph-only values (icon font characters, separators) are allowed.
- Keys are stable and area-scoped: `Checkout.Pay`, `Error.{Code}`, `Enum.{EnumName}.{Member}`, `Audit.{event_type}`.
- Every key exists in both files with a non-empty value and the same `{n}` placeholders. Every error code and every displayed enum value has a key.
- ViewModel messages are `LocalizedText` (key + args), formatted at render time. Counts in sentences use `LocalizedText.Plural(baseKey, count)` with a `<Key>.<cldr-category>` family (en: one/other; ar: zero/one/two/few/many/other).
- Money uses `MoneyFormatter` with the store `CurrencyFormat`; quantities use `QuantityFormatter`; typed numbers go through `NumericInputParser`. Numbers and dates use Western digits and the app-built formatting culture, never the Windows culture; no `StringFormat` for money/quantities/dates in bindings.
- Debug builds can switch to the pseudo-locales `qps-ploc` / `qps-plocm` for truncation and mirroring review; they never ship in Release.

## 7. Logging

- Structured logging through `ILogger<T>` with message templates, not string interpolation.
- Never log passwords, keys, secrets or full connection strings; the redaction layer is a safety net, not a licence.

## 8. Tests

- Framework: xUnit v3 + Shouldly (global usings `Xunit` and `Shouldly`); time with `Microsoft.Extensions.TimeProvider.Testing`'s `FakeTimeProvider`.
- Test names: `Method_State_Expected` (for example `Classify_UnknownCommand_ReturnsBlocked`). Test classes are `public sealed`.
- Layout:
  - `YourPOS.Domain.Tests` — domain rules (money, rounding, pricing, stock, returns, cash).
  - `YourPOS.Application.Tests` — handler and pipeline tests with in-memory fakes; `Architecture/` (layer rules incl. Presentation, use-case contracts, R9 policy table, money types, Desktop and Presentation source scans); `Localization/` (§11.6 gates 1–3); `TestSupport/` (repository-root lookup, resx and LICENSING.md parsers).
  - `YourPOS.Infrastructure.Tests` — adapters that need no database.
  - `YourPOS.Presentation.Tests` — ViewModels, localization service/templates/plurals/pseudo-locales, formatting and parsing, error text (Linux; fakes for `IStringTable` and loggers).
  - `YourPOS.IntegrationTests` — PostgreSQL through Testcontainers (Docker; dev/test only).
  - `YourPOS.Licensing.Tests` — licensing library, including the no-signing-code and no-YourPOS-reference checks.
- File-based tests find the repository root by walking up to `YourPOS.sln` (`TestSupport/RepositoryPaths`); never hard-code absolute paths.
- Every architecture checker has a self-test on test-local fake types proving it detects violations.

## 9. Build and test on Linux

```bash
export PATH=$HOME/.dotnet:$PATH           # SDK pinned by global.json (10.0.401, rollForward latestFeature)
dotnet restore YourPOS.sln                # once, needs network
dotnet build YourPOS.sln --no-restore -warnaserror
dotnet test --solution YourPOS.sln --no-build
dotnet test --project tests/YourPOS.Application.Tests --no-build   # one project
```

`global.json` selects the **Microsoft.Testing.Platform** runner, so `dotnet test` takes `--solution` / `--project` rather than a positional path. The integration tests need a running Docker daemon.

## 10. Windows-only verification ([Win], ROADMAP)

These cannot be verified on Linux and are tracked per phase: running the WPF shell; runtime English/Arabic (LTR/RTL) switching; Taste + Impeccable screenshot reviews at 100/125/150 % scaling; keyboard-wedge scanner tuning; receipt printing and the cash drawer; DPAPI and device fingerprinting; `pg_dump`/`pg_restore` against the native PostgreSQL service; installer install/upgrade/repair/uninstall.
