### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
DBC001 | Common.SourceGenerator | Error | Generated entity has no key
DBC002 | Common.SourceGenerator | Error | Patchable entity has no version
DBC003 | Common.SourceGenerator | Error | Entity has multiple versions
DBC004 | Common.SourceGenerator | Error | Entity has multiple tenants
DBC005 | Common.SourceGenerator | Error | Tenant property must be non-nullable
DBC006 | Common.SourceGenerator | Error | Generic entities are not supported
DBE001 | Common.SourceGenerator | Error | Patch endpoint requires a patchable entity
DBE002 | Common.SourceGenerator | Error | Patch endpoint requires a DbContext
DBE003 | Common.SourceGenerator | Error | Patch endpoint requires a route
DBE004 | Common.SourceGenerator | Error | Patch endpoint requires a single key
DBE005 | Common.SourceGenerator | Error | Patch endpoint requires a tenant
DBE006 | Common.SourceGenerator | Error | Patch endpoint requires a version
DBE007 | Common.SourceGenerator | Error | Patch endpoint does not support generic entities
DBI001 | Common.SourceGenerator | Error | Insert endpoint requires an insertable entity
DBI002 | Common.SourceGenerator | Error | Insert endpoint requires a DbContext
DBI003 | Common.SourceGenerator | Error | Insert endpoint requires a route
DBI004 | Common.SourceGenerator | Error | Insert endpoint requires a single key
DBI005 | Common.SourceGenerator | Error | Insert endpoint requires a tenant
DBI006 | Common.SourceGenerator | Error | Insert endpoint does not support generic entities
