# AGENTS

This application is not in production: when making backwards-incompatible changes, old behavior need not be referenced or maintained.

## Stack & Layout
- **.NET 11** (`ExampleInvoicingApp.slnx`, SDK in `global.json`), **EF Core 11 + Npgsql**, **PostgreSQL 18**.
- **Layout**: `src/<Project>/` with `.csproj` and sources at project root; test projects are `src/<Project>.Tests/` (no nested `src/` or `tests/`).
- **Centralized build**: NuGet versions live only in `Directory.Packages.props`. Compiler/analyzer settings (nullable, implicit usings, warnings as errors) live in `Directory.Build.props`; target-dependent settings live in `Directory.Build.targets`.

## Commands
- Build: `dotnet build ExampleInvoicingApp.slnx`
- Test: `dotnet test ExampleInvoicingApp.slnx` (uses `PgTestServer` via Podman)
- Backend: `dotnet run --project src/TestBackend`
- Disposable backend DB: `dotnet run --project src/TestBackend -- --test-db`
- Mock data JSON: `dotnet run --project src/TestBackend -- --mock-json`

## Key Rules
- **Style**: Use file-scoped namespaces, default EF table/column casing, and `sealed record` domain models with `required`/`init` (`User`/`Role` stay classes for Identity). Keep `TestBackend` as `Program`/`Main` with `[LoggerMessage]` logging (CA1848 is an error).
- **Composition**: Services expose model fragments (`IInvoiceDbContext`, `UserDbContext`); `TestBackend.AppDbContext` composes the whole database. Non-EF SQL (triggers/views) uses idempotent `ISchemaScript` (`create or replace`) via `SchemaCreationService`.
- **Source generators**: Rebuild the owning project after changing a generator or attributed model; never edit `.g.cs` files. Keep `EndpointPermissions` aligned with `Common.Authorization.Permissions`. `Common.SourceGenerator.Tests` must not reference service projects.
- **Authorization**: Generated endpoints use `[Authorize]` + `[TenantPermission]`; never put auth logic in handler bodies. Global-only endpoints use `[Authorize(Policy = "{entity}:{action}")]`.

## Gotchas
- Use `src/`, not `packages/` (`.gitignore` ignores `**/packages/*`).
- Centralized `bin/` and `obj/` at repo root: don't override `BaseOutputPath`/`BaseIntermediateOutputPath` per project, and don't build projects concurrently with `--no-incremental`.
- `dotnet clean` leaves emitted `.g.cs` files in `obj/`; delete `obj/<Project>/<Config>/generated` to purge stale copies.
- A valueless `--test-db` consumes the next arg (put `--urls=...` first) and only seeds a fresh database (not idempotent).

## Docs
- [Architecture & EF Composition](docs/architecture.md)
- [Source Generators, Validation & JSON](docs/source-generators.md)
- [Permissions](docs/permissions.md)
- [Batching](docs/batching.md)
- [Querying](docs/querying.md)
