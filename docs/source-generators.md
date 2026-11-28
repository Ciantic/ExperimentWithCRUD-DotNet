# Source Generators & Contracts

`Common.SourceGenerator` is a `netstandard2.0` Roslyn incremental generator.
Attributes live in `src/Common/Attributes`; generator code lives in
`src/Common.SourceGenerator`. `InvoiceService` and `UserService` reference it as
an analyzer.

## Attribute reference

| Attribute | Target | Effect |
| --- | --- | --- |
| `[DbPatchable]` | entity | Generates the `{Entity}Patch` contract. Requires a key, one `[DbVersion]`, and at most one `[DbTenant]`. |
| `[DbInsertable]` | entity | Generates the `{Entity}Insert` contract. Requires a key and at most one `[DbTenant]`. |
| `[DbQueryable]` | entity | Generates the query contracts and extensions described in [querying.md](querying.md). Requires a key; supports at most one `[DbTenant]`. |
| `[DbTenant]` | property | Tenant discriminator. Must be non-nullable; used for tenant filtering and authorization. |
| `[DbVersion]` | property | Optimistic concurrency token. Required by `[DbPatchable]` and patch endpoints; patch increments it. Insert omits it. |
| `[DbCreatedAt]` / `[DbUpdatedAt]` | property | Timestamp columns. Insert includes them as optional and defaults them to the current UTC time; patch omits them and the patch controller sets `UpdatedAt`. |
| `[DbDeletedAt]` | property | Soft-delete timestamp. Patchable and insertable; no automatic behavior. |
| `[PatchableEndpoint(typeof(TContext), "api/things")]` | entity | Generates `{Entity}PatchController`. |
| `[InsertableEndpoint(typeof(TContext), "api/things")]` | entity | Generates `{Entity}InsertController`. |
| `[QueryableEndpoint(typeof(TContext), "api/things")]` | entity | Generates `{Entity}QueryController`. |
| `[DbOrder]`, `[DbInclude]`, `[DbQueryOps]` | property | Query-only attributes; see [querying.md](querying.md). |

Endpoint attributes accept optional `ControllerName` and `Namespace` properties.
`[QueryableEndpoint]` also accepts `DefaultLimit` and `MaxLimit`.

## Generated endpoints

| Endpoint | Requirements | Behavior |
| --- | --- | --- |
| `PATCH {route}` | `[DbPatchable]`, `[PatchableEndpoint]`, exactly one key, `[DbTenant]`, `[DbVersion]` | Opens a transaction (or savepoint inside a batch), updates only supplied `Present<T>` fields with `ExecuteUpdateAsync`, filters by key/tenant/version, bumps `Version` (and `UpdatedAt` when the entity has `[DbUpdatedAt]`), and never fetches the entities. Returns `400` for an empty batch or duplicate `(tenant, key)`, `404` for missing rows, `409` for version conflicts, and `204` on success. |
| `POST {route}` | `[DbInsertable]`, `[InsertableEndpoint]`, exactly one key, `[DbTenant]` | Maps insert contracts to entities, supplies a client key when possible, defaults timestamps/version, saves the batch, and returns `201 Created` with the new keys. Returns `400` for an empty batch or duplicate keys and `409` for unique-constraint violations. |
| `GET {route}?q=...` | `[DbQueryable]`, `[QueryableEndpoint]`, one or more keys | Decodes the `q` payload, filters, orders, paginates, and returns projected rows. See [querying.md](querying.md). |

- Generated controllers resolve the context type from DI; it need not derive from
  `DbContext`. `InvoiceService` controllers take `IInvoiceDbContext`, and the host
  registers `AddScoped<IInvoiceDbContext>(...)` pointing at the composed context.
- Controllers for entities with `[DbTenant]` carry `[Authorize]` and
  `[TenantPermission("{entity}:{action}", TenantProperty = "{tenantProperty}")]`.
  Generated query controllers for entities without `[DbTenant]` use
  `[Authorize(Policy = "{entity}:query")]`.
- Keep `EndpointPermissions` in the generator and `Common.Authorization.Permissions`
  aligned. Do not add authorization code to generated handler bodies.
- `Common.SourceGenerator.Tests` owns self-contained test entities and a `TestDbContext`; `Common.Tests` tests `Common` directly. Neither may reference example service projects such as `InvoiceService`, so removing `InvoiceService` never breaks core or generator tests.

## Generated files on disk

- Generated `.g.cs` files are always written to disk so they can be inspected and navigated:
  `obj/<Project>/<Configuration>/<TargetFramework>/generated/<GeneratorAssembly>/<GeneratorType>/` (configured in `Directory.Build.targets`).
- Rebuild the owning project after changing a generator or an attributed model to refresh emitted `.g.cs` files.
- Emitted files are under the root `obj/`, are gitignored, and are **not** tracked by the build, so `dotnet clean` leaves them behind; delete `obj/<Project>/<Configuration>` (or just its `generated` folder) to purge stale copies.

## Validation, `Present<T>`, & JSON

- All generated Patch/Insert contracts implement `IValidatableObject` (generated query contracts also do, for limit and include-depth validation):
  - **Insert** copies entity `ValidationAttribute`s, rejects null for non-nullable reference members (derived from NRT, no `[Required]` needed), and validates nested `IValidatableObject` value objects.
  - **Patch** validates supplied `Present<T>` values through `Common.Validation.PresentValidation`, including nested `IValidatableObject` value objects.
- `CommonJsonOptions` is the single source of JSON behavior: `Default` sets `RespectNullableAnnotations = true`, and `ApplyTo` copies behavioral settings onto host-owned options (MVC `AddJsonOptions`, Minimal API `ConfigureHttpJsonOptions`). HTTP payloads reject explicit JSON null for non-nullable members before validation runs; column nullability still comes from `?`.
- `Present<T>` is a two-case union: `Absent` (not supplied) and `Value<T>` (supplied). An explicit null is `Value<T?>(null)`; there is no separate null case. JSON null for a non-nullable `T` is rejected (value types by the converter, reference types by generated validation because reference nullability is erased at runtime).
- `TestBackend` calls `builder.Services.AddValidation()`; .NET Minimal API validation validates endpoint parameters, nested objects, and `IValidatableObject` implementations before handlers run. Use `DisableValidation()` only for deliberate exceptions.
- A property whose type is a collection of scalars (`List<string>`, `List<Guid>`, arrays, value-object structs) is a primitive collection column, not a navigation: the contract generator includes it on insert contracts. Collections of entity classes stay navigations and stay off the contracts.

## Diagnostics

| Rule | Condition |
| --- | --- |
| `DBC001` | Attributed entity has no `[Key]` / `[PrimaryKey]`. |
| `DBC002` | `[DbPatchable]` entity has no `[DbVersion]`. |
| `DBC003` | Entity has more than one `[DbVersion]`. |
| `DBC004` | Entity has more than one `[DbTenant]`. |
| `DBC005` | `[DbTenant]` property is nullable. |
| `DBC006` | Attributed entity is generic. |
| `DBE001` | `[PatchableEndpoint]` entity is not `[DbPatchable]`. |
| `DBE002` | `[PatchableEndpoint]` is missing its context type. |
| `DBE003` | `[PatchableEndpoint]` is missing its route. |
| `DBE004` | Patch endpoint entity does not have exactly one key. |
| `DBE005` | Patch endpoint entity has no `[DbTenant]`. |
| `DBE006` | Patch endpoint entity has no `[DbVersion]`. |
| `DBE007` | Patch endpoint entity is generic. |
| `DBI001` | `[InsertableEndpoint]` entity is not `[DbInsertable]`. |
| `DBI002` | `[InsertableEndpoint]` is missing its context type. |
| `DBI003` | `[InsertableEndpoint]` is missing its route. |
| `DBI004` | Insert endpoint entity does not have exactly one key. |
| `DBI005` | Insert endpoint entity has no `[DbTenant]`. |
| `DBI006` | Insert endpoint entity is generic. |

Query diagnostics (`DBQ*` and `DBQE*`) are listed in
[querying.md](querying.md#generator-diagnostics).
