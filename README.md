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
  Common/                     # shared infrastructure, Present<T>, DB contracts, authorization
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
`ConfigureConventions` overrides.

`AppDbContext` inherits from `UserService.UserDbContext`, so one context maps the
whole database: Identity/`Tenant`/`Membership` from the base, invoicing from the
interface. That is why `UserDbContext` is unsealed and exposes a protected
constructor taking non-generic `DbContextOptions` — EF's
`DbContextOptions<TContext>` is not interchangeable between context types, so a
derived context passes its own options through that constructor. UserService
cannot be interface-only like InvoiceService because `IdentityDbContext` must be
derived from, not composed. DI registers `AppDbContext` and aliases both
`UserDbContext` and `IInvoiceDbContext` to that single instance.

Both models apply the shared `UserService.Persistence.TenantConfiguration`, so
the table mapping and the `TenantId` value converter are defined once, and every
configuration sets its table name explicitly so the schema does not depend on
`DbSet` property names. Because one context now owns the complete model,
`EnsureCreated` produces the whole schema; should the app ever split contexts
again, `EnsureCreated` would not compose and the DDL would have to be applied
per context. EF Core does not model triggers, so
`InvoiceService.Persistence.InvoiceTriggers.CreateSql` is registered as a
`Common.Persistence.ISchemaScript` by `AddInvoiceService`, and the host runs it
through `SchemaCreationService` after the tables are created.

## Authorization

Generated PATCH and POST controllers require global, user-scoped permissions
derived from the entity name: `[Authorize(Policy = "invoice:patch")]` and
`[Authorize(Policy = "invoice:insert")]`. The entity name is lowercased, so
`InvoiceRow` maps to `invoicerow:patch`.

Permissions are ordinary claims with type `permission`. They are global to the
user, not tenant-scoped. `builder.Services.AddPermissionAuthorization()` installs
a policy provider that turns an unregistered `{entity}:{action}` policy name into
a requirement for that claim, so a new endpoint does not need a registered
policy. The host still owns authentication and decides which claims the user
has. `Common.Authorization.Permissions` and `ClaimsPrincipal.HasPermission`
provide the runtime helpers.

Identity storage and the development authentication scheme come from
`UserService`: `builder.Services.AddUserService<AppDbContext>()` registers
Identity for `User`/`Role` against the host context, and
`builder.Services.AddDevelopmentUserAuthentication()` adds the dev-only handler.
`TestBackend` uses the latter: pass a seeded user name or id in the `X-User`
header. Mock Alice has `invoice:patch` and `invoice:insert`; mock Bob has only
`invoice:patch`.

```bash
curl -X PATCH http://localhost:5000/api/invoices \
  -H 'Content-Type: application/json' -H 'X-User: bob@acme.test' -d '[]'
```

## Running the backend

```bash
dotnet run --project src/TestBackend
dotnet run --project src/TestBackend -- --test-db
dotnet run --project src/TestBackend -- --show-schema
dotnet run --project src/TestBackend -- --mock-json
```

By default the backend uses the `ConnectionStrings:Postgres` database. Passing
`--test-db` starts a disposable Podman-managed `postgres:18` container, creates
a fresh database with `EnsureCreated` from the app model, seeds mock data, and
registers the context against it; the container is removed when the app exits.
Put `--test-db` last when combining it with other switches (a valueless
`--switch` consumes the following argument).

Passing `--show-schema` prints the DDL generated from the app model plus the
registered schema scripts (the invoice triggers) to standard output, then exits
without connecting to PostgreSQL or starting the web host.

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
| `Common` | Shared primitives, DB contract attributes, validation, schema scripts, and permission authorization. |
| `InvoiceService` | Invoicing domain, EF model fragment, `IInvoiceDbContext`, and generated controllers. |
| `MockData` | Mock data seeding for the invoicing and user services. |
| `PgTestServer` | Test support library for a disposable PostgreSQL server. |
| `TestBackend` | Minimal API host; `AppDbContext` composes the service model fragments. |
| `UserService` | User and identity management (ASP.NET Core Identity). |
