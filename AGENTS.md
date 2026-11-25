# AGENTS

- This application is not in production: when making backwards incompatible
  changes, old behavior need not be referenced or maintained.

## Repository
- .NET 11 solution (`ExampleInvoicingApp.slnx`), SDK pinned in `global.json` (preview build).
- EF Core 11 + Npgsql; PostgreSQL 18 is the target.
- One folder per project: `projects/<Name>/` with the `.csproj` at the project root.
- Sources live in `src/`; tests in `tests/` when present.

## Projects
- `Common` — shared serialization infrastructure, including strongly typed ID JSON conversion.
- `InvoiceService` — invoicing model + `InvoiceDbContext`; trigger SQL in `InvoiceTriggers`.
- `UserService` — ASP.NET Core Identity + `Tenant`/`Membership`, `UserDbContext`.
- `MockData` — seeds both contexts (`MockDataSeeder`).
- `TestBackend` — minimal API host registering both contexts.
- `PgTestServer` — Podman-managed PostgreSQL shared by tests.
- `InvoiceService.Tests`, `PgTestServer.Tests` — xUnit.

## Commands
- Build: `dotnet build ExampleInvoicingApp.slnx`
- Test: `dotnet test ExampleInvoicingApp.slnx`
- Backend: `dotnet run --project projects/TestBackend`
- Disposable backend DB: `dotnet run --project projects/TestBackend -- --test-db`
- Mock data JSON: `dotnet run --project projects/TestBackend -- --mock-json`

## Conventions
- Central Package Management: NuGet versions belong only in `Directory.Packages.props`; csproj files use versionless `PackageReference`.
- Shared compiler/analyzer settings live in `Directory.Build.props` (nullable, implicit usings, warnings as errors).
- Use file-scoped namespaces and `sealed record` domain models with `required`/`init`. `User`/`Role` must stay classes (Identity base types).
- A csproj at the project root must exclude its test tree: `<Compile Remove="tests/**" />` (plus `None`/`EmbeddedResource`).
- Use EF Core's default table and column casing.
- Keep one `DbContext` per service. EF relationships cannot cross contexts; links are shared CLR types plus database FKs.
- `UserService` owns `Tenant`/`TenantId` and `TenantConfiguration`; `InvoiceService` references it and applies the same configuration.
- Keep `TestBackend` as `Program`/`Main` (no top-level statements) and use `[LoggerMessage]` logging (CA1848 is an error).

## Testing notes
- `PgtestServer.DatabaseAsync()` creates a fresh database per call; Podman must be installed (image pulled on first use).
- `EnsureCreated` is database-wide and does not compose across contexts; `TestBackend` applies both models' DDL idempotently.
- EF does not model triggers; `InvoiceTriggers.CreateSql` must run after table creation.
- Test containers clean up on process exit; stale state is pruned on the next run.

## Gotchas
- Use `projects/`, not `packages/` — the .NET gitignore ignores `**/packages/*`.
- A valueless `--test-db` consumes the next argument; pass other switches first (`--urls=... --test-db`).
- `--test-db` seeds only a fresh database; the seeder is not idempotent.
- Don't commit `bin/`/`obj/`; coverage/test output is ignored.
