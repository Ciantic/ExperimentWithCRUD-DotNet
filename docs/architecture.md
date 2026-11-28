# Architecture

This repository showcases the **source generators** (`Common` + `Common.SourceGenerator`). `InvoiceService` is an example service module; removing it (and its tests/seeder references) to build a different domain should leave all core, `UserService`, and generator tests passing.

## Projects
- `Common` — shared serialization (`CommonJsonOptions`), `Present<T>`, contract attributes, validation helpers, query infrastructure (`Common.Query`), batching (`Common.Batching`), permission authorization (`Authorization.Permissions`, `[TenantPermission]`, dynamic policy provider), and `Persistence.SchemaCreationService` for SQL the EF model cannot express.
- `Common.SourceGenerator` — `netstandard2.0` Roslyn generators for patch, insert, and query contracts and endpoints.
- `InvoiceService` *(example module)* — example invoicing model exposed as `IInvoiceDbContext` static `ConfigureModel`/`ConfigureConventions`; trigger SQL in `InvoiceTriggers`, registered as an `ISchemaScript` by `AddInvoiceService`. Ships no `DbContext`.
- `UserService` — ASP.NET Core Identity + `Tenant`/`Membership`, `UserDbContext` (unsealed, with a protected `DbContextOptions` constructor for derived hosts). `Membership.Permissions` holds tenant-scoped permission names (`text[]`), read through `ITenantPermissionService`. `AddUserService<TContext>()` registers Identity for `User`/`Role` against the host context; `AddDevelopmentUserAuthentication()` adds the dev-only `X-User` handler.
- `MockData` — seeds the user context and the invoicing model (`MockDataSeeder`).
- `TestBackend` — minimal API host; `AppDbContext : UserDbContext, IInvoiceDbContext, IBatchDbContext` maps the whole database.
- `PgTestServer` — Podman-managed PostgreSQL shared by tests.
- `*.Tests` — xUnit test projects (`Common.Tests`, `Common.SourceGenerator.Tests`, `InvoiceService.Tests`, `UserService.Tests`, `PgTestServer.Tests`).

## EF Core Model Composition
- Services expose model fragments; the host composes them into one context (`TestBackend.AppDbContext : UserDbContext`). EF relationships cannot cross contexts; links are shared CLR types plus database FKs.
- `InvoiceService` exposes its model as `IInvoiceDbContext.ConfigureModel()` / `ConfigureConventions()`; the host calls them from its overrides. Model mappings must set table names explicitly, because table names otherwise derive from the context's `DbSet` property names.
- `IInvoiceDbContext` declares the invoicing `DbSet` properties plus `Set<T>()`, `Database`, and `SaveChangesAsync`, so a host context must declare the sets to compile; it also needs the model shim, which the compiler cannot enforce.
- `UserService` cannot be interface-only like `InvoiceService`: `IdentityDbContext` must be derived from, so it stays a concrete context. A derived host context must pass its own options through a protected `DbContextOptions` constructor because `DbContextOptions<TContext>` is not interchangeable between context types.
- `UserService` owns `Tenant`/`TenantId` and `TenantConfiguration`; `InvoiceService` references it and applies the same configuration.
- `EnsureCreated` is database-wide and does not compose across separate contexts, so keep one composed context (`AppDbContext`) if more services are added.

## Non-EF Schema (`SchemaCreationService`)
- Schema objects EF Core does not model (trigger functions, triggers, views) are contributed with `services.AddSchemaCreation().AddScript(sql)` and installed by `Common.Persistence.SchemaCreationService`; `AddInvoiceService` already contributes `InvoiceTriggers.CreateSql`.
- The host calls `SchemaCreationService.EnsureCreatedAsync(appDb.Database)` after building the provider (`TestBackend` does this).
- Scripts run after the tables exist, ordered by `ISchemaScript.Order` and then registration order, and must be idempotent (`create or replace`) because they run on every call.
- The example domain relies on this: `invoice_row_amounts` maintains `InvoiceRow.NetAmount`/`TaxAmount`/`TotalAmount`, `invoice_totals` maintains the invoice totals (`Invoice.TotalAmount` is also a computed column), and `invoice_row_totals` maintains the parent invoice `UpdatedAt`/`Version`. Generated patch/insert contracts skip computed properties, so clients never write them directly.

## Host Wiring & Identity
- Controller registration is host-owned: the host calls `AddControllers()`/`MapControllers()`, and `AddInvoiceService` contributes its application part (generated controllers) plus the shared JSON policy via `AddCommonJson`. `AddUserService` contributes Identity/permission services and the JSON policy, but no controllers. `AddBatchTransactions<TContext>()` registers `IBatchDbContext`, the batch executor, and the `BatchController` application part. Removing a service module removes its endpoints without changing host wiring.
- Identity wiring lives in `UserService`: `AddUserService<TContext>()` registers `AddIdentityCore<User>().AddRoles<Role>().AddEntityFrameworkStores<TContext>()` where `TContext : UserDbContext`, and `AddDevelopmentUserAuthentication()` registers the dev-only `X-User` handler (never use it in production). `TestBackend` calls both, then seeds permission claims from `MockData`.
- `TestBackend` wires the pipeline as `UseAuthentication()` → `UseBatching()` → `UseRouting()` → `UseAuthorization()` → `MapControllers()`. `UseBatching()` captures the downstream pipeline so batch sub-requests re-enter routing and authorization with the authenticated principal; see [batching.md](batching.md).
- Keep `TestBackend` as `Program`/`Main` (no top-level statements) and use `[LoggerMessage]` logging (CA1848 is an error).

## Testing (`PgTestServer`)
- `dotnet test ExampleInvoicingApp.slnx` runs all test projects; Podman must be installed and the image is pulled on first use.
- `PgtestServer.DatabaseAsync()` creates a fresh database per call, so tests are isolated even from database-wide APIs such as EF Core's `EnsureCreated`.
- Test containers clean up on process exit; stale state is pruned on the next run.
- `UserService.Tests` derives `TestUserDbContext : UserDbContext` and runs the real Identity/tenant model against a disposable database; use it for membership/permission behavior.
