# ExampleInvoicingApp

Invoicing application built as a set of .NET packages.

## Layout

```
ExampleInvoicingApp.slnx      Solution
global.json                   Pinned SDK version
Directory.Build.props         Shared compiler, analysis and packaging settings
Directory.Packages.props      Central Package Management (single source for NuGet versions)
projects/
  Common/
    Common.csproj             # shared serialization infrastructure
    src/
  InvoiceService/
    InvoiceService.csproj     # project at the project root
    src/                      # sources
    tests/
      InvoiceService.Tests.csproj
  MockData/
    MockData.csproj           # mock data seeding
    src/
  PgTestServer/
    PgTestServer.csproj       # project at the project root
    src/                      # sources
    tests/
      PgTestServer.Tests.csproj
  TestBackend/
    TestBackend.csproj        # minimal API host
    appsettings.json
    src/                      # Program.cs
  UserService/
    UserService.csproj        # project at the project root
    src/                      # UserDbContext + models
```

## Common commands

```bash
dotnet build ExampleInvoicingApp.slnx
dotnet test
dotnet pack -c Release
```

## Persistence and contexts

`UserService` owns the `tenant` table and the `Tenant` model. Users belong to
tenants through the `Membership` join entity (many-to-many), keyed by
`(user_id, tenant_id)`. `InvoiceService` references `UserService` and maps the
same `Tenant` type into its own `DbContext`. Both contexts apply the shared
`UserService.Persistence.TenantConfiguration`, so the table mapping and the
`TenantId` value converter are defined once. EF Core relationships cannot cross
`DbContext` boundaries — each context has its own model and change tracker, so
types are the link plus the database foreign key. When several contexts share a
database, let migrations (or one owning context) create each table;
`EnsureCreated` does not compose across contexts. EF Core does not model
triggers, so `InvoiceService.Persistence.InvoiceTriggers.CreateSql` installs the
amount/total triggers after the tables are created.

## Running the backend

```bash
dotnet run --project projects/TestBackend
dotnet run --project projects/TestBackend -- --test-db
dotnet run --project projects/TestBackend -- --show-schema
dotnet run --project projects/TestBackend -- --mock-json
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
| `InvoiceService` | Invoicing domain and application services. |
| `MockData` | Mock data seeding for the invoicing and user services. |
| `PgTestServer` | Test support library for a disposable PostgreSQL server. |
| `TestBackend` | Minimal API host that registers the service DbContexts. |
| `UserService` | User and identity management (ASP.NET Core Identity). |
