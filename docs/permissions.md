# Permissions

Permission names use `{entity}:{action}`, where the entity is the lowercased CLR
type name. `Invoice` therefore uses `invoice:patch`, `invoice:insert`, and
`invoice:query`.

## Decorating endpoints

Require a **global** permission (a user claim, valid in every tenant):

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

Require a permission in **every tenant** the request touches — global claim or a
matching membership permission:

```csharp
[ApiController]
[Authorize]
[TenantPermission("invoice:patch", TenantProperty = "TenantId")]
[Route("api/invoices")]
public sealed class InvoicePatchController(IInvoiceDbContext dbContext) : ControllerBase
{
    [HttpPatch]
    public Task<IActionResult> PatchAsync(InvoicePatch[] patches, CancellationToken cancellationToken)
        => ...;   // no change needed in the handler
}
```

`TenantProperty` names the property on each body item that carries the tenant; it
defaults to `TenantId`, so it can be omitted for the usual shape.

Generated PATCH, INSERT, and QUERY controllers already carry the correct
attributes — you only add attributes to hand-written endpoints.

For generated `GET` query endpoints (`[QueryableEndpoint]`):

- The tenant is read from the top-level (AND-level) `tenantId` filter via
  `IQueryTenantProvider`. Callers without a global `{entity}:query` claim must
  supply a top-level `tenantId` filter or receive `403`.
- Any active `include` branches also add `{target}:query` to the required
  permissions (via `IQueryPermissionProvider`), so every included entity is
  authorized too. See [querying.md](querying.md) for details.

### Attribute arguments must be constants

`Permissions.Patch<Invoice>()` is a method call, so it cannot be used in an
attribute. Use the literal, or declare a constant next to the entity:

```csharp
public static class InvoicePermissions
{
    public const string Patch = "invoice:patch";
    public const string Insert = "invoice:insert";
    public const string Query = "invoice:query";
}

[Authorize(Policy = InvoicePermissions.Patch)]
```

## The two scopes

| Attribute | Satisfied by |
| --- | --- |
| `[Authorize(Policy = "invoice:patch")]` | global `permission` claim only |
| `[TenantPermission("invoice:patch", TenantProperty = "TenantId")]` | global claim **or** that membership's `Permissions` |

So `[TenantPermission]` is "global or tenant", and a policy is "global only".

## Granting permissions

**Global** — an ASP.NET Core Identity user claim of type `permission`:

```csharp
alice.Claims.Add(new IdentityUserClaim<Guid>
{
    UserId = alice.Id,
    ClaimType = Permissions.ClaimType,          // "permission"
    ClaimValue = Permissions.Patch<Invoice>(),  // "invoice:patch"
});
```

**Tenant-scoped** — on the membership, so the same user can hold different
permissions per tenant:

```csharp
new Membership
{
    UserId = bob.Id,
    TenantId = acme.Id,
    Permissions = ["invoice:patch"],
}
```

`Permissions.*` builds the names at runtime; `Membership.Permissions` is a
`List<string>` mapped to a `text[]` column keyed by `(UserId, TenantId)`.

## Setup

```csharp
builder.Services.AddDbContext<AppDbContext>(...);

builder.Services.AddUserService<AppDbContext>();       // Identity + tenant permission checker
builder.Services.AddPermissionAuthorization();         // authorization + {entity}:{action} policies

builder.Services.AddAuthentication(...);               // whatever scheme the host uses

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
```

`AddPermissionAuthorization()` calls `AddAuthorization()` itself, so no separate
call is needed.

`AddDevelopmentUserAuthentication()` (dev only) authenticates with an `X-User`
header holding a seeded user name or id; `TestBackend` uses it.

## Behavior

The filter runs after model binding, so it can read the bound body.

| Situation | Result |
| --- | --- |
| not authenticated | `401` |
| global permission claim present | allowed in every tenant, no lookup |
| membership missing the permission for a tenant | `403` |
| body empty or malformed | handled by the endpoint (`400`) |

`[ApiController]` validation runs before action filters, so a malformed body
returns `400` without a permission check.

The body rules above apply to PATCH and INSERT endpoints. Query endpoints have no
body; they read the tenant from the top-level `tenantId` filter instead (see
[querying.md](querying.md#authorization)).

The filter only inspects collections and complex class arguments; parameters
such as `CancellationToken` are skipped.

## Checking permissions in code

A permission check inside a handler looks like this:

```csharp
if (user.HasPermission(Permissions.Patch<Invoice>()))
{
    // global permission: applies in every tenant
}

var allowed = await permissions.HasPermissionAsync(
    userId, new TenantId(tenantId), Permissions.Patch<Invoice>());
```

`HasPermission` normalizes the value, so the comparison is case-insensitive.
