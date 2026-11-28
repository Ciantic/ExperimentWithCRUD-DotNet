# Source Generators & Contracts

## Generator Overview
- Attributes live in `src/Common/Attributes`; generator code lives in `src/Common.SourceGenerator`.
- `InvoiceService` and `UserService` reference the generator as an analyzer.
- `[DbPatchable]` generates `{Entity}Patch`; `[DbInsertable]` generates `{Entity}Insert`.
- `[PatchableEndpoint(typeof(MyDbContext), "api/things")]` generates a `{Entity}PatchController` using `ExecuteUpdateAsync` with conditional setters, tenant/version filtering, and no entity fetch.
- `[InsertableEndpoint(typeof(MyDbContext), "api/things")]` generates a `{Entity}InsertController` that maps insert contracts to entities, defaults timestamps/version, and saves the batch.
- Generated controllers resolve the context type from DI; it need not derive from `DbContext`. `InvoiceService` generated controllers take `IInvoiceDbContext`; the host registers `AddScoped<IInvoiceDbContext>(...)` pointing at the composed host context (`TestBackend`).
- Generated endpoint controllers carry `[Authorize]` and `[TenantPermission("{entity}:{action}", TenantProperty = "{tenantProperty}")]`. Keep `EndpointPermissions` in the generator and `Common.Authorization.Permissions` aligned. Add no authorization code to generated handler bodies.
- `Common.SourceGenerator.Tests` and `Common.Tests` own their own self-contained test entities/`TestDbContext`; they must not reference example service projects such as `InvoiceService`, so removing `InvoiceService` never breaks core or generator tests.

## Generated Files on Disk
- Generated `.g.cs` files are always written to disk so they can be inspected and navigated:
  `obj/<Project>/<Configuration>/<TargetFramework>/generated/<GeneratorAssembly>/<GeneratorType>/` (configured in `Directory.Build.targets`).
- Rebuild the owning project after changing a generator or an attributed model to refresh emitted `.g.cs` files.
- Emitted files are under the root `obj/`, are gitignored, and are **not** tracked by the build, so `dotnet clean` leaves them behind; delete `obj/<Project>/<Configuration>` (or just its `generated` folder) to purge stale copies.

## Validation, `Present<T>`, & JSON
- All generated Patch/Insert contracts implement `IValidatableObject`:
  - **Insert** copies entity `ValidationAttribute`s, rejects null for non-nullable reference members (derived from NRT, no `[Required]` needed), and validates nested `IValidatableObject` value objects.
  - **Patch** validates supplied `Present<T>` values through `Common.Validation.PresentValidation`, including nested `IValidatableObject` value objects.
- `CommonJsonOptions` is the single source of JSON behavior: `Default` sets `RespectNullableAnnotations = true`, and `ApplyTo` copies behavioral settings onto host-owned options (MVC `AddJsonOptions`, Minimal API `ConfigureHttpJsonOptions`). HTTP payloads reject explicit JSON null for non-nullable members before validation runs; column nullability still comes from `?`.
- `Present<T>` is a two-case union: `Absent` (not supplied) and `Value<T>` (supplied). An explicit null is `Value<T?>(null)`; there is no separate null case. JSON null for a non-nullable `T` is rejected (value types by the converter, reference types by generated validation because reference nullability is erased at runtime).
- `TestBackend` calls `builder.Services.AddValidation()`; .NET Minimal API validation validates endpoint parameters, nested objects, and `IValidatableObject` implementations before handlers run. Use `DisableValidation()` only for deliberate exceptions.
- A property whose type is a collection of scalars (`List<string>`, `List<Guid>`, arrays, value-object structs) is a primitive collection column, not a navigation: the contract generator includes it on insert contracts. Collections of entity classes stay navigations and stay off the contracts.
