# ExampleInvoicingApp

Invoicing application built as a set of .NET packages.

## Layout

```
ExampleInvoicingApp.slnx      Solution
global.json                   Pinned SDK version
Directory.Build.props         Shared compiler, analysis and packaging settings
Directory.Packages.props      Central Package Management (single source for NuGet versions)
projects/
  InvoiceService/
    InvoiceService.csproj     # project at the project root
    src/                      # sources
    tests/
      InvoiceService.Tests.csproj
  PgTestServer/
    PgTestServer.csproj       # project at the project root
    src/                      # sources
    tests/
      PgTestServer.Tests.csproj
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

`UserService` owns the `tenant` table and the `Tenant` model. `InvoiceService`
references `UserService` and maps that same `Tenant` type into its own
`DbContext`. EF Core relationships cannot cross `DbContext` boundaries — each
context has its own model and change tracker, so the link is the shared CLR
type plus the database foreign key. When several contexts share a database, let
migrations (or one owning context) create each table; `EnsureCreated` does not
compose across contexts.

## Testing

`PgTestServer` starts one Podman-managed `postgres:18` container shared by all
test processes in a run; every `DatabaseAsync()` call creates its own database,
so tests are isolated even from database-wide APIs like EF Core's
`EnsureCreated`. Podman must be installed, and the image is pulled on first use.

## Packages

| Package | Description |
| ------- | ----------- |
| `InvoiceService` | Invoicing domain and application services. |
| `PgTestServer` | Test support library for a disposable PostgreSQL server. |
| `UserService` | User and identity management (ASP.NET Core Identity). |
