# Batching

`POST /api/batch` executes multiple API calls sequentially in a single HTTP
request, optionally inside one database transaction. Every sub-request runs
in-process through routing, authorization, `[TenantPermission]`, model binding,
and validation — so both generated endpoints and hand-written endpoints work
without extra wiring.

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
    options.MaxOperations = 100; // default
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

## Request and response

```json
{
  "transactional": true,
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
      "id": "rows",
      "method": "POST",
      "path": "/api/invoicerows",
      "body": [
        { "tenantId": "...", "invoiceId": "0195a1b2-...", "description": "Work", "quantity": 2, "unitPrice": 100 }
      ]
    }
  ]
}
```

Response (`200 OK`):

```json
{
  "transactional": true,
  "committed": true,
  "results": [
    { "id": "inv", "status": 201, "body": [...] },
    { "id": "rows", "status": 201, "body": [...] }
  ]
}
```

## Semantics

| Mode | Behavior |
| --- | --- |
| `transactional: true` | Starts a single transaction on `IBatchDbContext.Database` and shares the outer DI scope across operations (clearing `ChangeTracker` between steps). Stops on the first operation returning HTTP `>= 400`, rolls back the transaction, and returns `committed: false` with results up to the failing step. |
| `transactional: false` | Creates a fresh DI scope per operation so each sub-request has an isolated `DbContext`. Continues running remaining operations even if an earlier one returns `>= 400`, and returns `committed: true`. |

Guardrails:

- Caller must be authenticated (`[Authorize]`).
- Allowed HTTP methods: `GET`, `POST`, `PUT`, `PATCH`, `DELETE`.
- Paths must be relative (starting with `/`, never `//` or an absolute URL).
- Recursive calls to `/api/batch` are rejected with `400 Bad Request`.
- Operation count is capped by `BatchOptions.MaxOperations` (default `100`).
- Duplicate non-empty operation `id` values are rejected with `400 Bad Request`.

## Notes on custom endpoints with side effects

A database transaction only rolls back database writes — external side effects
(sending emails, calling webhooks, pushing to an e-invoicing network) cannot be
rolled back if a later step fails. Endpoints that trigger external work should
either use a transactional outbox (write a job row inside the transaction and
deliver after commit) or avoid running inside a transactional batch.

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
