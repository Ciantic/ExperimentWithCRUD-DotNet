# Example CRUD Generators

Showcase for Roslyn **source generators** (`Common` + `Common.SourceGenerator`) that emit patch, insert, and query contracts and ASP.NET Core controllers from domain models. `InvoiceService` is an example service module included for demonstration—removing it to build a different domain leaves core infrastructure, `UserService`, and all core/generator tests (`Common.Tests`, `Common.SourceGenerator.Tests`) intact.

## Documentation

Start with the [documentation index](docs/README.md):

| Guide | Covers |
| ----- | ------ |
| [Architecture](docs/architecture.md) | projects, EF Core composition, schema scripts, host wiring, and tests |
| [Source generators & contracts](docs/source-generators.md) | patch/insert/query attributes, generated endpoints, `Present<T>`, validation, JSON, and diagnostics |
| [Permissions](docs/permissions.md) | global claims, tenant-scoped permissions, and endpoint attributes |
| [Querying](docs/querying.md) | `[DbQueryable]`, filters, ordering, `include`, limits, and query authorization |
| [Batching](docs/batching.md) | `POST /api/batch`, transactions, nested transaction blocks, and guardrails |

## Layout

```
ExampleInvoicingApp.slnx      Solution
global.json                   Pinned SDK version
Directory.Build.props         Shared compiler, analysis and packaging settings
Directory.Build.targets        Shared targets (emits source-generated files under obj/)
Directory.Packages.props      Central Package Management (single source for NuGet versions)
docs/                         # detailed guides (start at docs/README.md)
src/
  Common/                     # shared infrastructure: contracts, query AST, batching, authorization
    Common.csproj
  Common.SourceGenerator/     # Roslyn generators for patch/insert/query contracts and controllers
    Common.SourceGenerator.csproj
  Common.SourceGenerator.Tests/
  Common.Tests/
  InvoiceService/             # example domain service, EF model shim, IInvoiceDbContext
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
  UserService.Tests/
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
dotnet test ExampleInvoicingApp.slnx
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

Generated PATCH, POST, and query controllers declare the permission they need
from the entity name (lowercased, so `InvoiceRow` becomes `invoicerow`):

```csharp
[ApiController]
[Authorize]
[TenantPermission("invoice:patch", TenantProperty = "TenantId")]
[Route("api/invoices")]
public sealed class InvoicePatchController(...) : ControllerBase
```

The handler body stays untouched. `[Authorize]` requires an authenticated
caller; `TenantPermissionAttribute` is an MVC action filter (it runs after model
binding, so it sees the bound array) that authorizes each distinct tenant id in
the request body:

1. If the user has the global `permission` claim (`invoice:patch`), the request
   is allowed in every tenant — the same permission value works for both scopes.
2. Otherwise the `ITenantPermissionChecker` resolves the caller's
   `Membership.Permissions` for each tenant; any tenant without the permission
   returns `403`.
3. An empty body or a tenant that cannot be determined is left to the handler
   (PATCH/INSERT handlers return `400` for an empty batch).

Note that `[ApiController]` model validation runs before action filters, so a
malformed body still returns `400` regardless of permissions.

Generated query controllers use the same attribute, but read the tenant from the
top-level `tenantId` filter; active `include` branches also require
`{target}:query`. See [querying.md](docs/querying.md#authorization) and
[permissions.md](docs/permissions.md).

### Global-only permissions

`[TenantPermission]` accepts either scope. To require a **global** permission
(user claim only, no tenant fallback), annotate with a policy instead — the
policy provider turns the name into a claim requirement:

```csharp
[ApiController]
[Route("api/reports")]
public sealed class ReportsController : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "invoice:patch")]
    public IActionResult Get() => Ok();
}
```

Attribute arguments must be compile-time constants, so `Permissions.Patch<Invoice>()`
cannot be used there; write the literal (or keep a `const string` next to the
entity). Behavior: no `permission` claim → `403` from the policy; unauthenticated
→ `401`. Tenant memberships do not satisfy it.

Global permissions are ordinary claims of type `permission`.
`builder.Services.AddPermissionAuthorization()` installs a policy provider that
turns an unregistered `{entity}:{action}` policy name into a claim requirement,
so extra policies need no registration. Authentication and claim issuance stay
host-owned; `Common.Authorization.Permissions` and
`ClaimsPrincipal.HasPermission` are the runtime helpers.

Tenant-scoped permissions live on `Membership.Permissions`, a `text[]` column
keyed by `(user, tenant)`. They use the same `{entity}:{action}` values but only
apply inside that tenant, so one user can hold different permissions per tenant.
`ITenantPermissionService` reads them directly:

```csharp
var allowed = await permissions.HasPermissionAsync(userId, tenantId, Permissions.Patch<Invoice>());
```

Identity storage and the development authentication scheme come from
`UserService`: `builder.Services.AddUserService<AppDbContext>()` registers
Identity for `User`/`Role` against the host context (plus the tenant permission
checker), and `builder.Services.AddDevelopmentUserAuthentication()` adds the
dev-only handler. `TestBackend` uses the latter: pass a seeded user name or id in
the `X-User` header. Mock Alice has the global `invoice:patch`,
`invoice:insert`, and query claims for invoices, invoice rows, and customers;
mock Bob has only tenant permissions — `invoice:patch` in Acme and
`invoice:insert` in Globex.

See [docs/README.md](docs/README.md) for the full documentation map.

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
The seeder is not idempotent, so `--test-db` seeds only a fresh database.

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
| `Common` | Shared primitives (`Present<T>`), contract attributes, query infrastructure, batching, validation, schema scripts, and permission authorization. |
| `Common.SourceGenerator` | `netstandard2.0` Roslyn generators for patch, insert, and query contracts and endpoints. |
| `Common.Tests` | Self-contained tests for `Common` (no dependency on example services). |
| `Common.SourceGenerator.Tests` | Self-contained generator output and controller tests (no dependency on example services). |
| `InvoiceService` | *(Example)* Invoicing domain, EF model fragment (`IInvoiceDbContext`), triggers, and generated controllers. |
| `InvoiceService.Tests` | *(Example)* Invoicing model mapping, trigger/schema registration, service registration, and value-object JSON tests. |
| `UserService` | User and identity management (ASP.NET Core Identity), `Tenant`/`Membership` with tenant permissions. |
| `UserService.Tests` | User model mapping, membership permissions, and registration tests. |
| `MockData` | Mock data seeding for the user and example invoicing services. |
| `PgTestServer` | Test support library for a disposable Podman-managed PostgreSQL server. |
| `PgTestServer.Tests` | Tests for `PgTestServer`. |
| `TestBackend` | Minimal API host; `AppDbContext` composes the service model fragments and implements `IBatchDbContext` for batching. |
