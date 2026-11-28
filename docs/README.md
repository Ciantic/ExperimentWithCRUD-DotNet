# Documentation

The repository [README](../README.md) is the quick tour. These guides describe
the current behavior of the source generators, the request pipeline, and the
example service modules.

## Guides

| Guide | Read it for |
| --- | --- |
| [Architecture](architecture.md) | Project layout, EF Core model composition, schema scripts, host wiring, and tests. |
| [Source generators & contracts](source-generators.md) | Attribute reference, generated patch/insert/query endpoints, `Present<T>`, validation, JSON, and generator diagnostics. |
| [Permissions](permissions.md) | Global permission claims, tenant-scoped membership permissions, and the attributes generated endpoints use. |
| [Querying](querying.md) | `[DbQueryable]`, the `?q=` payload, filters, ordering, pagination, `include`, limits, and query authorization. |
| [Batching](batching.md) | `POST /api/batch`, transaction and savepoint semantics, request/response shapes, and guardrails. |

## Where things live

| Concern | Location |
| --- | --- |
| Attribute definitions | `src/Common/Attributes/DbAttributes.cs` |
| Patch/insert contract generation | `src/Common.SourceGenerator/DbContractGenerator.cs` |
| Patch/insert controller generation | `src/Common.SourceGenerator/PatchEndpointGenerator.cs`, `InsertEndpointGenerator.cs` |
| Query contract and controller generation | `src/Common.SourceGenerator/DbQueryGenerator.cs`, `QueryEndpointGenerator.cs` |
| Generated files (inspectable) | `obj/<Project>/<Configuration>/<TargetFramework>/generated/` |
| Query runtime (`?q=`, filter AST, expression helpers) | `src/Common/Query/` |
| Batch execution | `src/Common/Batching/` |
| Permission attributes and policy provider | `src/Common/Authorization/` |
| Tenant permission storage and checker | `src/UserService/Authorization/` |
| Non-EF schema scripts | `src/Common/Persistence/`, `src/InvoiceService/Persistence/InvoiceTriggers.cs` |
| Example domain and generated endpoint wiring | `src/InvoiceService/` |
| Composed host context and pipeline | `src/TestBackend/` |

## Suggested reading order

1. [Architecture](architecture.md) for how the projects compose.
2. [Source generators & contracts](source-generators.md) for the core feature.
3. [Querying](querying.md) and [Batching](batching.md) for the generated API surface.
4. [Permissions](permissions.md) for how those endpoints are authorized.

## Keeping the guides current

Because this is a showcase rather than a production application, the guides
describe the current code rather than historical behavior. When changing a
generator, an attributed model, or the request pipeline:

- Rebuild the owning project so the emitted `.g.cs` files reflect the change.
- Update the relevant guide and its attribute/endpoint/diagnostic tables.
- If a rule or default moves, prefer updating the table instead of adding a
  second description of the same behavior.
