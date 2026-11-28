# Batching

`POST /api/batch` executes an ordered array of API calls and (optionally nested)
transaction blocks in a single HTTP request. Every sub-request runs in-process
through routing, authorization, `[TenantPermission]`, model binding, and
validation — so both generated endpoints and hand-written endpoints work without
extra wiring.

## Setup

Implement `IBatchDbContext` on the host `DbContext` (`DbContext` already defines
`Database` and `ChangeTracker`, so no extra members are needed):

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : UserDbContext(options), IInvoiceDbContext, IBatchDbContext
```

Register the batching services and capture the post-authentication pipeline in
`Program.cs`:

```csharp
builder.Services.AddBatchTransactions<AppDbContext>(options =>
{
    options.MaxOperations = 100;      // default: max leaf HTTP requests across the whole batch
    options.MaxTransactionDepth = 8;  // default: max nested transaction depth
    options.BatchPath = "/api/batch"; // default: path used to reject recursive calls
});

var app = builder.Build();

app.UseAuthentication();
app.UseBatching();     // captures the downstream delegate starting at UseRouting
app.UseRouting();
app.UseAuthorization();
app.MapControllers();
```

Placing `UseBatching()` after `UseAuthentication()` and before `UseRouting()`
lets each sub-request re-enter routing and authorization while reusing the
authenticated `ClaimsPrincipal` from the outer request.

`BatchOptions.BatchPath` controls the path used for recursive-call detection and
defaults to `/api/batch`; the controller route itself is fixed at
`POST /api/batch`.

## Request and response

The root payload is always a JSON array of entries. Each entry is either:

- A **request** (`kind` omitted or `"request"`): `{ id?, method, path, body? }`
- A **transaction** (`kind: "transaction"`): `{ id?, kind: "transaction", abortParentOnFailure?, operations: [...] }`

```json
[
  {
    "id": "tx-invoice",
    "kind": "transaction",
    "operations": [
      {
        "id": "inv",
        "method": "POST",
        "path": "/api/invoices",
        "body": [
          { "id": "0195a1b2-...", "tenantId": "...", "number": "INV100" }
        ]
      },
      {
        "id": "patch",
        "method": "PATCH",
        "path": "/api/invoices",
        "body": [
          { "id": "0195a1b2-...", "tenantId": "...", "version": 0, "notes": "Created in a batch" }
        ]
      }
    ]
  },
  {
    "id": "read-back",
    "method": "GET",
    "path": "/api/invoices?q={\"filters\":{\"tenantId\":\"...\"},\"limit\":10}"
  }
]
```

Response (`200 OK`):

```json
[
  {
    "id": "tx-invoice",
    "kind": "transaction",
    "committed": true,
    "results": [
      { "id": "inv", "kind": "request", "status": 201, "body": [...] },
      { "id": "patch", "kind": "request", "status": 204 }
    ]
  },
  {
    "id": "read-back",
    "kind": "request",
    "status": 200,
    "body": [...]
  }
]
```

## Semantics

- **Root batch entries** execute sequentially, each in its own fresh DI scope
  (`DbContext`). A failure in one top-level entry does not stop subsequent
  top-level entries.
- **Top-level transaction entries** open one DI scope and start a database
  transaction via `DatabaseFacadeExtensions.BeginOrSavepointAsync`, clearing
  `ChangeTracker` between child steps. If a child request returns HTTP `>= 400`,
  the transaction stops, rolls back, and returns `committed: false`.
- **Nested transaction entries** share the enclosing transaction's DI scope and
  create a PostgreSQL savepoint via `BeginOrSavepointAsync`:
  - By default (`abortParentOnFailure: false`), if the nested transaction fails,
    only its savepoint rolls back (`committed: false`) and the enclosing
    transaction continues with the next entry.
  - With `abortParentOnFailure: true`, a nested transaction failure also stops
    and rolls back the enclosing transaction.
- **Endpoints that manage their own transactions** (including generated
  `[PatchableEndpoint]` controllers) use `BeginOrSavepointAsync`, so they work
  identically standalone and inside batch transactions.

Guardrails:

- Caller must be authenticated (`[Authorize]`).
- Allowed HTTP methods: `GET`, `POST`, `PUT`, `PATCH`, `DELETE`.
- Paths must be relative (starting with `/`, never `//` or an absolute URL).
- Recursive calls to `/api/batch` are rejected with `400 Bad Request`.
- Total leaf HTTP operations are capped by `BatchOptions.MaxOperations` (default `100`).
- Transaction nesting depth is capped by `BatchOptions.MaxTransactionDepth` (default `8`).
- Duplicate non-empty `id` values anywhere in the batch are rejected with `400 Bad Request`.

## Notes on custom endpoints with side effects

A database transaction only rolls back database writes — external side effects
(sending emails, calling webhooks, pushing to an e-invoicing network) cannot be
rolled back if a later step fails. Place such calls after a `transaction` block
at the root batch level, or use a transactional outbox (write a job row inside
the transaction and deliver after commit).

## Future work / ideas

- **Step-to-step reference substitution:** Currently, cross-step references
  (such as inserting an `Invoice` and its `InvoiceRow`s in one batch) rely on
  client-generated UUIDv7 IDs. A future enhancement could let later operations
  reference values returned by earlier steps (for example
  `"$inv.body[0].id"` in a request body or `"/api/invoices/$inv.body[0].id/send"`
  in a path), resolved by `BatchExecutor` before dispatching each operation.
  This would also allow forwarding server-generated values such as `Version` or
  auto-assigned invoice numbers across steps.
- **Endpoint batch metadata:** Add attributes such as `[DisallowInBatch]` or
  `[DisallowInTransaction]` checked against the matched `Endpoint` metadata for
  operations with irreversible external side effects.
