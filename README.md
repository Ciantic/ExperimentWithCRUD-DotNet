# ExampleInvoicingApp

Invoicing application built as a set of .NET packages.

## Layout

```
ExampleInvoicingApp.slnx      Solution
global.json                   Pinned SDK version
Directory.Build.props         Shared compiler, analysis and packaging settings
Directory.Build.targets        Shared targets (emits source-generated files under obj/)
Directory.Packages.props      Central Package Management (single source for NuGet versions)
src/
  Common/                     # shared serialization infrastructure
    Common.csproj
  Common.SourceGenerator/     # Roslyn generator for patch/insert contracts
    Common.SourceGenerator.csproj
  Common.SourceGenerator.Tests/
  Common.Tests/
  InvoiceService/             # invoicing domain, EF model shim, IInvoiceDbContext
    InvoiceService.csproj
  InvoiceService.Tests/
  MockData/                   # mock data seeding
    MockData.csproj
  PgTestServer/               # disposable PostgreSQL server for tests
    PgTestServer.csproj
  PgTestServer.Tests/
  TestBackend/                # minimal API host
    TestBackend.csproj
    appsettings.json
  UserService/                # UserDbContext + models
    UserService.csproj
bin/<Project>/                # build output (gitignored)
obj/<Project>/                # intermediate output (gitignored)
  <Configuration>/<TFM>/generated/   # source-generated code, kept for inspection
```

Every project folder holds its `.csproj` and sources at the root; there are no
nested `src/` or `tests/` directories. Test projects are separate folders named
`<Name>.Tests`. Build artifacts are centralized by `Directory.Build.props`, so
`bin/` and `obj/` exist only at the repository root, one subdirectory per
project.

## Common commands

```bash
dotnet build ExampleInvoicingApp.slnx
dotnet test
dotnet pack -c Release
```

## Persistence and contexts

`UserService` owns the `tenant` table and the `Tenant` model. Users belong to
tenants through the `Membership` join entity (many-to-many), keyed by
`(user_id, tenant_id)`. `InvoiceService` ships no `DbContext`: it defines
`IInvoiceDbContext`, which carries the `DbSet` properties (`Tenants`, `Customers`,
`Sellers`, `Invoices`, `InvoiceRows`), `Set<T>()`, `Database`,
`SaveChangesAsync`, and the static `ConfigureModel`/`ConfigureConventions` members
that register the invoicing entities and value-object conversions. A host context
implementing the interface must declare those sets, and `TestBackend` does so in
`AppDbContext`, calling the static members from its `OnModelCreating` and
`ConfigureConventions` overrides; `AppDbContext` is also the registration behind
`IInvoiceDbContext` in DI. Both models apply the shared
`UserService.Persistence.TenantConfiguration`, so the table mapping and the
`TenantId` value converter are defined once, and every configuration sets its
table name explicitly so the schema does not depend on `DbSet` property names.
EF Core relationships cannot cross `DbContext` boundaries — each context has its
own model and change tracker, so types are the link plus the database foreign
key. When several contexts share a database, let migrations (or one owning
context) create each table; `EnsureCreated` does not compose across contexts.
EF Core does not model triggers, so
`InvoiceService.Persistence.InvoiceTriggers.CreateSql` installs the amount/total
triggers after the tables are created.

## Running the backend

```bash
dotnet run --project src/TestBackend
dotnet run --project src/TestBackend -- --test-db
dotnet run --project src/TestBackend -- --show-schema
dotnet run --project src/TestBackend -- --mock-json
```

By default the backend uses the `ConnectionStrings:Postgres` database. Passing
`--test-db` starts a disposable Podman-managed `postgres:18` container, creates
a fresh database with the schema from both contexts, seeds mock data, and
registers the contexts against it; the container is removed when the app exits.
Put `--test-db` last when combining it with other switches (a valueless
`--switch` consumes the following argument).

Schema creation applies the DDL generated from both EF models with
`IF NOT EXISTS`, because `EnsureCreated` is database-wide: used with the second
context it would see the first context's tables and create nothing.

Passing `--show-schema` prints the same combined DDL and invoice trigger SQL to
standard output, then exits without connecting to PostgreSQL or starting the
web host.

Passing `--mock-json` prints the mock tenants, users, memberships, sellers,
customers, and invoices as indented JSON. It exits without starting the web
host or connecting to PostgreSQL.

## Testing

`PgTestServer` starts one Podman-managed `postgres:18` container shared by all
test processes in a run; every `DatabaseAsync()` call creates its own database,
so tests are isolated even from database-wide APIs like EF Core's
`EnsureCreated`. Podman must be installed, and the image is pulled on first use.

## Projects

| Project | Description |
| ------- | ----------- |
| `InvoiceService` | Invoicing domain, EF model fragment, `IInvoiceDbContext`, and generated controllers. |
| `MockData` | Mock data seeding for the invoicing and user services. |
| `PgTestServer` | Test support library for a disposable PostgreSQL server. |
| `TestBackend` | Minimal API host; `AppDbContext` composes the service model fragments. |
| `UserService` | User and identity management (ASP.NET Core Identity). |
