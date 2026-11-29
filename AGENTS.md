# AGENTS

This repository showcases the **source generators** (`Common` + `Common.SourceGenerator`); `InvoiceService` is an example service module that can be removed without breaking core functionality or tests. Because this is not a production app, backwards-incompatible changes do not need to preserve old behavior.

## Stack & Layout
- **.NET 11** (`ExampleInvoicingApp.slnx`, SDK in `global.json`), **EF Core 11 + Npgsql**, **PostgreSQL 18**.
- **Layout**: `src/<Project>/` with `.csproj` and sources at project root; test projects are `src/<Project>.Tests/` (no nested `src/` or `tests/`).
- **Centralized build**: NuGet versions live only in `Directory.Packages.props`. Compiler/analyzer settings (nullable, implicit usings, warnings as errors) live in `Directory.Build.props`; target-dependent settings live in `Directory.Build.targets`.

## Commands
- Build: `dotnet build ExampleInvoicingApp.slnx`
- Test: `dotnet test ExampleInvoicingApp.slnx` (uses `PgTestServer` via Podman)
- Backend: `dotnet run --project src/TestBackend`
- Disposable backend DB: `dotnet run --project src/TestBackend -- --test-db`
- Generated schema (model DDL + schema scripts): `dotnet run --project src/TestBackend -- --show-schema`
- Generated TypeScript SDK: `dotnet run --project src/TestBackend -- --emit-ts <sdk output directory>` (pass an absolute directory: `dotnet run` uses the project directory as the working directory, so a relative path lands under `src/TestBackend/`)
- Mock data JSON: `dotnet run --project src/TestBackend -- --mock-json`

## Key Rules
- **Style**: Use file-scoped namespaces, default EF table/column casing, and `sealed record` domain models with `required`/`init` (`User`/`Role` stay classes for Identity). Keep `TestBackend` as `Program`/`Main` with `[LoggerMessage]` logging (CA1848 is an error).
- **Composition**: Services expose model fragments (`IInvoiceDbContext`, `UserDbContext`); `TestBackend.AppDbContext` composes the whole database. Non-EF SQL (triggers/views) uses idempotent `ISchemaScript` (`create or replace`) via `SchemaCreationService`.
- **Source generators**: Rebuild the owning project after changing a generator or attributed model; never edit `.g.cs` files. Keep `EndpointPermissions` aligned with `Common.Authorization.Permissions`. Core/generator tests (`Common.Tests`, `Common.SourceGenerator.Tests`) must stay self-contained and never reference example service projects like `InvoiceService`.
- **Authorization**: Generated endpoints use `[Authorize]` + `[TenantPermission]` for tenant-scoped entities; non-tenant query endpoints use `[Authorize(Policy = "{entity}:query")]`. Never put auth logic in handler bodies.

## Gotchas
- Use `src/`, not `packages/` (`.gitignore` ignores `**/packages/*`).
- Centralized `bin/` and `obj/` at repo root: don't override `BaseOutputPath`/`BaseIntermediateOutputPath` per project, and don't build projects concurrently with `--no-incremental`.
- `dotnet clean` leaves emitted `.g.cs` files in `obj/`; delete `obj/<Project>/<Config>/generated` to purge stale copies.
- `--test-db` only seeds a fresh database; the seeder is not idempotent.

## Docs
- [Documentation index](docs/README.md)
- [Architecture & EF Composition](docs/architecture.md)
- [Source Generators, Validation & JSON](docs/source-generators.md)
- [Permissions](docs/permissions.md)
- [Querying](docs/querying.md)
- [Batching](docs/batching.md)
