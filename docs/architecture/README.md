# Architecture

```text
Api ──► Infrastructure ──► Application ──► Domain
 └───────────────────────►┘
```

- **Domain** has no dependencies and rejects invalid values.
- **Application** holds inquiry submission and defines `IPublicProjectQueries` and `IInquiryStore`.
- **Infrastructure** implements them with EF Core.
- **Api** is the composition root.

## Public access

`PublishedProjects()` in `PublicProjectQueries.cs` is the only route from an anonymous request to a project. It requires a published project and an active tenant. Any new public query must start there.

## Signed-in access

Four independent layers keep workspaces apart:

1. `WorkspaceFilter` reads the user's membership from the database on every request. Outsiders get `404`.
2. Every use case starts with `context.Demand(permission)`. Rules are in `Permissions.cs`.
3. A query filter limits every tenant-owned table to the current workspace, and returns nothing if there is none. Saving another workspace's record throws.
4. Foreign keys that include `TenantId` reject cross-workspace links.

Code that must look across workspaces calls `AcrossTenants<T>()`. Only public pages, sign-in and setup use it, so review any new use closely.

| | Owner | Administrator | Project manager | Sales manager | Viewer |
|---|---|---|---|---|---|
| View projects and units | ✓ | ✓ | ✓ | ✓ | ✓ |
| Edit projects, buildings, units | ✓ | ✓ | ✓ | | |
| Change prices and status | ✓ | ✓ | ✓ | ✓ | |
| Inquiries | ✓ | ✓ | | ✓ | |
| Team and change history | ✓ | ✓ | | | |
| Manage owners | ✓ | | | | |

## Change history

Entries are saved in the same transaction as the change. They never contain buyers' details. Actions before a workspace is entered, such as registering or accepting an invitation, are not recorded.

## Masterplan

The drawing is a plain image loaded with `<img>`, so scripts in an SVG do not run. Shapes are polygons with coordinates from 0 to 1, drawn over it. Availability comes only from the database.

## Roadmap

1. Buyer journey on a sample project (done)
2. **Sign-in, workspaces, roles, project, unit and inquiry management (done)**
3. Excel import with a preview of changes
4. Masterplan upload, shape editor, preview and publishing
5. Odoo connection with reliable delivery
6. Pilot readiness: threat model, email service with password reset, shared key storage for sign-in cookies, forwarded headers behind a proxy, backups, monitoring, deployment, privacy review
