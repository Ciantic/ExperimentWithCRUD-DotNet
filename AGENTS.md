# AGENTS

- This application is not in production: when making backwards incompatible
  changes, old behavior need not be referenced or maintained.

## Repository
- .NET 11 solution (`ExampleInvoicingApp.slnx`), SDK pinned in `global.json` (preview build).
- EF Core 11 + Npgsql; PostgreSQL 18 is the target.
- One folder per project under `src/`: `src/<Name>/` with the `.csproj` and sources at the project root.
- Test projects are separate folders named `<Name>.Tests` (`src/Common.Tests/`, `src/InvoiceService.Tests/`, ...); no project has nested `src/` or `tests/` directories.

## Projects
- `Common` — shared serialization infrastructure, `Present<T>`, DB patch/insert attributes, validation helpers, permission authorization (`Authorization.Permissions`, dynamic policy provider), and `Persistence.SchemaCreationService` for SQL the EF model cannot express.
- `Common.SourceGenerator` — `netstandard2.0` Roslyn generator for `{Entity}Patch` / `{Entity}Insert` contracts.
- `InvoiceService` — invoicing model exposed as `IInvoiceDbContext` static `ConfigureModel`/`ConfigureConventions`; trigger SQL in `InvoiceTriggers`, registered as an `ISchemaScript` by `AddInvoiceService`. Ships no `DbContext`.
- `UserService` — ASP.NET Core Identity + `Tenant`/`Membership`, `UserDbContext` (unsealed, with a protected `DbContextOptions` constructor for derived hosts). `Membership.Permissions` holds tenant-scoped permission names (`text[]`), read through `ITenantPermissionService`. `AddUserService<TContext>()` registers Identity for `User`/`Role` against the host context; `AddDevelopmentUserAuthentication()` adds the dev-only `X-User` handler.
- `MockData` — seeds the user context and the invoicing model (`MockDataSeeder`).
- `TestBackend` — minimal API host; `AppDbContext : UserDbContext, IInvoiceDbContext` maps the whole database.
- `PgTestServer` — Podman-managed PostgreSQL shared by tests.
- `Common.SourceGenerator.Tests` — xUnit; generator output tests plus self-contained test models/`TestDbContext` for generated controller tests.
- `InvoiceService.Tests`, `UserService.Tests`, `PgTestServer.Tests` — xUnit.

## Source generators
- Attributes live in `src/Common/Attributes`; generator code lives in `src/Common.SourceGenerator`.
- `InvoiceService` and `UserService` reference the generator as an analyzer.
- `[DbPatchable]` generates `{Entity}Patch`; `[DbInsertable]` generates `{Entity}Insert`.
- `[PatchableEndpoint(typeof(MyDbContext), "api/things")]` generates a `{Entity}PatchController` using `ExecuteUpdateAsync` with conditional setters, tenant/version filtering, and no entity fetch.
- `[InsertableEndpoint(typeof(MyDbContext), "api/things")]` generates a `{Entity}InsertController` that maps insert contracts to entities, defaults timestamps/version, and saves the batch.
- Generated endpoint controllers carry `[Authorize]` and `[TenantPermission("{entity}:{action}", TenantProperty = "{tenantProperty}")]`, where `{entity}` is the lowercased entity type name (for example `invoicerow:patch`). The filter authorizes every distinct tenant id in the bound body: a global `permission` claim allows all tenants, otherwise `ITenantPermissionChecker` consults `Membership.Permissions` and returns `403`. Handler bodies stay untouched. `Common.Authorization.Permissions` mirrors the naming convention; keep `EndpointPermissions` in the generator and `Permissions` in `Common` aligned.
- Generated controllers resolve the context type from DI; it need not derive from `DbContext`. `InvoiceService` generated controllers take `IInvoiceDbContext`; the host registers `AddScoped<IInvoiceDbContext>(...)` pointing at the context that composes the invoicing model (see `TestBackend`).
- Controller registration is host-owned: the host calls `AddControllers()`/`MapControllers()`, and `AddInvoiceService`/`AddUserService` only contribute their application parts (plus the shared JSON policy via `AddCommonJson`). Removing a service module therefore removes its endpoints without changing host wiring.
- `Common.SourceGenerator.Tests` owns its own test entities/`TestDbContext`; it must not reference service projects such as `InvoiceService`.
- Generated files are always written to disk so they can be inspected and navigated.
- Output is under `obj/<Project>/<Configuration>/<TargetFramework>/generated/<GeneratorAssembly>/<GeneratorType>/`, configured in `Directory.Build.targets` (`EmitCompilerGeneratedFiles` + `CompilerGeneratedFilesOutputPath`).
- Rebuild the owning project after changing a generator or an attributed model to refresh the emitted `.g.cs` files.
- Emitted files are under the root `obj/`, are gitignored, and are **not** tracked by the build, so `dotnet clean` leaves them behind; delete `obj/<Project>/<Configuration>` (or just its `generated` folder) to purge stale copies.
- All generated Patch/Insert contracts implement `IValidatableObject`. Insert copies entity `ValidationAttribute`s, rejects null for non-nullable reference members (derived from NRT, no `[Required]` needed), and validates nested `IValidatableObject` value objects; Patch validates supplied `Present<T>` values through `Common.Validation.PresentValidation`, including nested `IValidatableObject` value objects.
- `CommonJsonOptions` is the single source of JSON behavior: `Default` also sets `RespectNullableAnnotations = true`, and `ApplyTo` copies the behavioral settings onto host-owned options (MVC `AddJsonOptions`, Minimal API `ConfigureHttpJsonOptions`). HTTP payloads therefore reject explicit JSON null for non-nullable members before validation runs; column nullability itself still comes from the `?` annotation.
- `Present<T>` is a two-case union: `Absent` (not supplied) and `Value<T>` (supplied). An explicit null is `Value<T?>(null)`; there is no separate null case. JSON null for a non-nullable `T` is rejected (value types by the converter, reference types by generated validation, because reference nullability is erased at runtime).
- `TestBackend` calls `builder.Services.AddValidation()`; .NET Minimal API validation then validates endpoint parameters, nested objects, and `IValidatableObject` implementations before handlers run. Use `DisableValidation()` only for deliberate exceptions.

## Commands
- Build: `dotnet build ExampleInvoicingApp.slnx`
- Test: `dotnet test ExampleInvoicingApp.slnx`
- Backend: `dotnet run --project src/TestBackend`
- Disposable backend DB: `dotnet run --project src/TestBackend -- --test-db`
- Mock data JSON: `dotnet run --project src/TestBackend -- --mock-json`

## Conventions
- Central Package Management: NuGet versions belong only in `Directory.Packages.props`; csproj files use versionless `PackageReference`.
- Shared compiler/analyzer settings live in `Directory.Build.props` (nullable, implicit usings, warnings as errors); settings that need `$(TargetFramework)` (such as emitting generated files) live in `Directory.Build.targets`.
- Use file-scoped namespaces and `sealed record` domain models with `required`/`init`. `User`/`Role` must stay classes (Identity base types).
- Use EF Core's default table and column casing.
- Services expose model fragments; the host composes them into one context (`TestBackend.AppDbContext : UserDbContext`). EF relationships cannot cross contexts; links are shared CLR types plus database FKs.
- `InvoiceService` exposes its model as `IInvoiceDbContext.ConfigureModel()` / `ConfigureConventions()`; the host calls them from its overrides. Model mappings must set table names explicitly, because table names otherwise derive from the context's `DbSet` property names.
- A derived host context must pass its own options through a protected `DbContextOptions` constructor: `DbContextOptions<TContext>` is not interchangeable between context types. `UserDbContext` therefore has one.
- `UserService` cannot be interface-only like `InvoiceService`: `IdentityDbContext` must be derived from, so it stays a concrete context.
- `IInvoiceDbContext` declares the invoicing `DbSet` properties plus `Set<T>()`, `Database` and `SaveChangesAsync`, so a host context must declare the sets to compile; it also needs the model shim, which the compiler cannot enforce.
- Schema objects EF Core does not model (trigger functions, triggers, views) are contributed with `services.AddSchemaCreation().AddScript(sql)` and installed by `Common.Persistence.SchemaCreationService`; `AddInvoiceService` already contributes the invoice triggers. The host calls `SchemaCreationService.EnsureCreatedAsync(appDb.Database)` after building the provider (`TestBackend` does this). Scripts run after the tables exist, ordered by `ISchemaScript.Order` and then registration order, and must be idempotent (`create or replace`) because they run on every call.
- `UserService` owns `Tenant`/`TenantId` and `TenantConfiguration`; `InvoiceService` references it and applies the same configuration.
- Permissions come in two scopes. Global permissions are user claims of type `permission` (for example `invoice:patch`) and apply everywhere; `ClaimTypes.NameIdentifier` identifies the user for tenant lookups. Hosts call `builder.Services.AddPermissionAuthorization()`, which replaces the policy provider so unregistered `{entity}:{action}` policies require the matching claim. Authentication and claim issuance stay host-owned.
- Tenant-scoped permissions live on `Membership.Permissions` (`List<string>` mapped to `text[]`), keyed by `(UserId, TenantId)`; read them through `ITenantPermissionService` (`AddUserService` registers the generic `TenantPermissionService<TContext>` for the host context). Values share the `{entity}:{action}` convention and are compared case-insensitively after normalization.
- `[TenantPermission]` (`Common.Authorization`) is an `IAsyncActionFilter`, so it runs after model binding and can read the body from `ActionArguments`; it skips non-body arguments such as `CancellationToken` (only collections and complex classes are inspected). Granting a global claim short-circuits the per-tenant membership lookup. `ITenantPermissionChecker` is the `Common` abstraction; `UserService.Authorization.MembershipTenantPermissionChecker` implements it from memberships and is registered by `AddUserService`. Add no authorization code to generated handler bodies — put it in the attribute.
- To require a *global-only* permission (no tenant fallback), use `[Authorize(Policy = "{entity}:{action}")]`; `PermissionPolicyProvider` creates the claim requirement on demand. Attribute arguments must be constants, so use the literal rather than `Permissions.Patch<T>()`.
- A property whose type is a collection of scalars (`List<string>`, `List<Guid>`, arrays, value-object structs) is a primitive collection column, not a navigation: the contract generator includes it on insert contracts. Collections of entity classes stay navigations and stay off the contracts.
- Identity wiring lives in `UserService`: `AddUserService<TContext>()` registers `AddIdentityCore<User>().AddRoles<Role>().AddEntityFrameworkStores<TContext>()` where `TContext : UserDbContext`, and `AddDevelopmentUserAuthentication()` registers the dev-only `X-User` handler (never use it in production). `TestBackend` calls both, then seeds permission claims from `MockData`.
- Keep `TestBackend` as `Program`/`Main` (no top-level statements) and use `[LoggerMessage]` logging (CA1848 is an error).

## Testing notes
- `PgtestServer.DatabaseAsync()` creates a fresh database per call; Podman must be installed (image pulled on first use).
- `UserService.Tests` derives `TestUserDbContext : UserDbContext` and runs the real Identity/tenant model against a disposable database; use it for membership/permission behaviour.
- `AppDbContext` derives from `UserDbContext` and adds the invoicing model, so one context maps the whole database and `EnsureCreated` creates all tables. `EnsureCreated` is database-wide and does not compose across separate contexts, so keep it that way if more services are added.
- EF does not model triggers; `AddInvoiceService` registers `InvoiceTriggers.CreateSql` as an `ISchemaScript`, and `SchemaCreationService.EnsureCreatedAsync` runs the scripts after `EnsureCreated` creates the tables.
- Test containers clean up on process exit; stale state is pruned on the next run.

## Gotchas
- Use `src/`, not `packages/` — the .NET gitignore ignores `**/packages/*`.
- A valueless `--test-db` consumes the next argument; pass other switches first (`--urls=... --test-db`).
- `--test-db` seeds only a fresh database; the seeder is not idempotent.
- Don't commit `bin/`/`obj/`; coverage/test output is ignored.
- Build output is centralized in `Directory.Build.props`: `bin/<Project>/` and `obj/<Project>/` at the repository root, so project folders stay clean. Don't override `BaseOutputPath`/`BaseIntermediateOutputPath` per project, and don't build two projects concurrently with `--no-incremental` (a rebuild of one project deletes another's intermediate output).
- Generated `.g.cs` files are always emitted under the root `obj/` as part of a normal build; don't edit them, and rebuild the owning project after changing a generator or attributed model.
