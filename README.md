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
  PgTestServer/
    PgTestServer.csproj       # project at the project root
    src/                      # sources
    tests/
      PgTestServer.Tests.csproj
```

## Common commands

```bash
dotnet build ExampleInvoicingApp.slnx
dotnet test
dotnet pack -c Release
```

## Testing

`PgTestServer` starts one Podman-managed `postgres:18` container shared by all
test processes in a run; every `DatabaseAsync()` call gets its own schema.
Podman must be installed, and the image is pulled on first use.

## Packages

| Package | Description |
| ------- | ----------- |
| `InvoiceService` | Invoicing domain and application services. |
| `PgTestServer` | Test support library for a disposable PostgreSQL server. |
