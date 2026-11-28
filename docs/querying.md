# Querying

`[DbQueryable]` and `[QueryableEndpoint]` generate strongly typed query
contracts, C# `union` filter ASTs, EF Core expression builders, and `GET`
controllers for entities.

## Annotating an entity

Opt in to querying at the class level, then explicitly allow filtering, sorting,
and relation traversal per property:

```csharp
[DbQueryable]
[QueryableEndpoint(typeof(IInvoiceDbContext), "api/invoices", DefaultLimit = 50, MaxLimit = 200)]
public sealed record Invoice
{
    [Key]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.Any, Op.StartsWith, Op.ILike, Op.IsNull)]
    public string? Number { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte, Op.Between)]
    public Money TotalAmount { get; init; }

    [DbQueryOps(Op.IsNull)]
    public DateTimeOffset? DeletedAt { get; init; }

    [DbInclude]
    public Customer? Customer { get; init; }

    [DbInclude]
    public List<InvoiceRow> Rows { get; init; } = [];
}
```

| Attribute | Target | Purpose |
| --- | --- | --- |
| `[DbQueryable]` | class / struct | Generates `{Entity}Query`, `{Entity}Filter`, `{Entity}Field`, `{Entity}OrderBy`, `{Entity}OrderField`, `{Entity}Projection`, `{Entity}ReferenceInclude`, `{Entity}Include` (when the entity has `[DbInclude]` properties), and `{Entity}QueryExtensions`. |
| `[DbQueryOps(params Op[])]` | property | Declares the filter operators allowed on that column. Columns without it cannot be filtered. |
| `[DbOrder]` | property | Allows the column in `orderBy`. |
| `[DbInclude]` | navigation | Opts a navigation property into `include`. The target type must also be `[DbQueryable]`. |
| `[QueryableEndpoint(dbContextType, route)]` | class / struct | Generates `{Entity}QueryController` with a `[HttpGet]` endpoint. Optional named properties: `ControllerName`, `Namespace`, `DefaultLimit` (default `50`), `MaxLimit` (default `200`). |

## Request format

Generated query endpoints accept `GET` requests with a single `?q=` query string
parameter:

- If `q` starts with `{`, it is parsed directly as JSON (URL-encoded in the query string).
- Otherwise, `q` is decoded as Base64Url or standard Base64 UTF-8 JSON.
- If `q` is omitted or empty, it decodes as `{}`.

All field and operator names in JSON use **`camelCase`**.

```bash
curl --get http://localhost:5000/api/invoices \
  -H 'X-User: alice@acme.test' \
  --data-urlencode 'q={"filters":{"tenantId":"01950000-0000-7000-8000-000000000001"},"limit":10}'
```

The equivalent raw JSON payload (before URL encoding):

```json
{
  "select": ["id", "number", "totalAmount"],
  "include": {
    "customer": {
      "select": ["id", "name"]
    },
    "rows": {
      "select": ["id", "description", "totalAmount"],
      "filters": { "totalAmount__gte": 100 },
      "orderBy": ["totalAmount desc"],
      "limit": 10,
      "offset": 0
    }
  },
  "filters": {
    "tenantId": "01950000-0000-7000-8000-000000000001",
    "deletedAt": null,
    "or": [
      { "totalAmount__between": [100, 500] },
      { "and": [ { "number__iLike": "INV2026%" } ] }
    ]
  },
  "orderBy": ["totalAmount desc", "number asc"],
  "limit": 20,
  "offset": 40
}
```

Responses are returned as a plain JSON array of `{Entity}Projection` objects.

### `select`

- Lists the `camelCase` scalar column names to return.
- When omitted or empty, all mapped scalar columns are selected.
- Only the requested columns are selected in SQL. Unselected columns stay
  `Present<T>.Absent` (omitted from JSON), while selected columns whose DB value
  is `NULL` serialize as explicit `null`.

### `filters`

Keys in a filter object are implicitly `AND`-ed together. Use `"and": [...]` and
`"or": [...]` for nested boolean logic.

Filter keys use `field__op` syntax, with two bare-field shorthands:

- `"field": value` (non-null) maps to `Op.Eq` (requires `Op.Eq`).
- `"field": null` maps to `Op.IsNull` with `true` (requires `Op.IsNull`).

| `Op` | JSON suffix | Payload | SQL / EF translation |
| --- | --- | --- | --- |
| `Op.Eq` | `__eq` (or bare) | `T` | `=` |
| `Op.Neq` | `__neq` | `T` | `!=` |
| `Op.Any` | `__any` | `T[]` | `= ANY (@p)` |
| `Op.NotAny` | `__notAny` | `T[]` | `NOT (... = ANY (@p))` |
| `Op.Gt` | `__gt` | `T` | `>` |
| `Op.Gte` | `__gte` | `T` | `>=` |
| `Op.Lt` | `__lt` | `T` | `<` |
| `Op.Lte` | `__lte` | `T` | `<=` |
| `Op.Between` | `__between` | `[min, max]` | `>= min AND <= max` |
| `Op.Contains` | `__contains` | `string` or element `T` | Substring match on `string`, or element membership on primitive collections (`List<T>`, `T[]`) |
| `Op.StartsWith` | `__startsWith` | `string` | Prefix match (`string` only) |
| `Op.EndsWith` | `__endsWith` | `string` | Suffix match (`string` only) |
| `Op.Like` | `__like` | `string` | `EF.Functions.Like` (`string` only) |
| `Op.ILike` | `__iLike` | `string` | PostgreSQL `ILIKE` via `NpgsqlDbFunctionsExtensions.ILike` (`string` only) |
| `Op.IsNull` | `__isNull` (or bare `null`) | `bool` | `IS NULL` / `IS NOT NULL` |

Unknown fields, disallowed operators, or invalid payloads fail during model
binding and return `400 Bad Request`.

### `orderBy`

- Array of `"field asc"` or `"field desc"` strings (bare `"field"` defaults to `asc`).
- Only columns marked `[DbOrder]` are accepted; anything else returns `400`.
- Primary key column(s) are automatically appended ascending as a deterministic
  tie-breaker when not already present in `orderBy`.

### `limit` and `offset`

- `limit` must be `>= 1` and `<= MaxLimit` (default `DefaultLimit = 50`, `MaxLimit = 200`, defined in `Common.Query.QueryDefaults` and overridable per `[QueryableEndpoint]`). The generated query contract rejects `limit < 1`; the controller rejects `limit > MaxLimit` with `400 Bad Request`.
- `offset` must be `>= 0` (defaults to `0`).
- Nested collection includes enforce the same `MaxLimit` and default to `DefaultLimit`.

### `include`

- Only navigations marked `[DbInclude]` whose target is `[DbQueryable]` appear on `{Entity}Include`.
- **Reference navigations** (e.g. `Invoice.Customer`) accept `{Entity}ReferenceInclude` with `select` (and nested `include` if the target has `[DbInclude]` properties). Translates to a `LEFT JOIN` selecting only the requested columns.
- **Collection navigations** (e.g. `Invoice.Rows`) accept the full child `{Entity}Query` (`select`, `include`, `filters`, `orderBy`, `limit`, `offset`). When any collection include is active, the generated controller automatically calls `.AsSplitQuery()` to avoid Cartesian row explosion.
- Include nesting depth is bounded by `QueryDefaults.MaxIncludeDepth` (default `3`).

## Authorization

Generated query controllers carry `[Authorize]` and (for `[DbTenant]` entities)
`[TenantPermission("{entity}:query", TenantProperty = "{tenantProperty}")]`.
Entities without `[DbTenant]` use `[Authorize(Policy = "{entity}:query")]`.

- **Global permission**: a user with global `{entity}:query` (and global
  `{target}:query` for every included entity) does not need to specify `tenantId`
  and can query across tenants.
- **Tenant-scoped permission**: the top-level (AND-level) `filters` must
  constrain `tenantId`. Omitting `tenantId` or placing it inside an `or` branch
  returns `403 Forbidden`.
- **Included entities**: every active `include` branch adds `{target}:query` to
  the required permissions checked by `[TenantPermission]`, so traversing a
  relation cannot bypass permissions on the target entity.

See [permissions.md](permissions.md) for granting and configuring permissions.

## Safety bounds

Defined in `Common.Query.QueryDefaults`:

| Constant | Default | Purpose |
| --- | --- | --- |
| `DefaultLimit` | `50` | Page size when `limit` is omitted |
| `MaxLimit` | `200` | Maximum allowed `limit` (root and nested collection includes) |
| `MaxFilterDepth` | `16` | Maximum nested `and`/`or` filter depth |
| `MaxFilterNodes` | `128` | Maximum total filter clauses per query |
| `MaxIncludeDepth` | `3` | Maximum nested `include` depth |

## Generator diagnostics

| Rule ID | Condition |
| --- | --- |
| `DBQ001` | `[DbQueryable]` entity must not be generic |
| `DBQ002` | `[DbQueryable]` entity has no `[Key]` / `[PrimaryKey]` |
| `DBQ003` | `[DbQueryable]` entity has multiple `[DbTenant]` properties |
| `DBQ004` | `[DbTenant]` property must be non-nullable |
| `DBQ005` | `Op` in `[DbQueryOps]` is not valid for the property's type |
| `DBQ006` | `Op.IsNull` applied to a non-nullable value type |
| `DBQ007` | `[DbInclude]` property is not a navigation to a `[DbQueryable]` type |
| `DBQE001` | `[QueryableEndpoint]` entity is not marked `[DbQueryable]` |
| `DBQE002` | `[QueryableEndpoint]` missing DbContext type |
| `DBQE003` | `[QueryableEndpoint]` missing route |
| `DBQE004` | `[QueryableEndpoint]` entity must not be generic |
| `DBQE005` | `[QueryableEndpoint]` has invalid `DefaultLimit` / `MaxLimit` |
