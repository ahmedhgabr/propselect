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
| Import | ✓ | ✓ | Set per person | Set per person | Set per person |

Import access is stored on the membership, apart from the role: `None`, `Offers` (price and status of existing units) or `Everything`. Project managers start with `Everything`, sales managers and viewers with `None`. Every import, of any kind, starts with `context.DemandImport()` and must keep to the level it returns.

## Excel import

`UnitImportService` compares the file with the project and returns every change plus a token. The token is a hash of the outcome and the versions of the units it changes. Importing sends the file and token back, and the service compares again. A different token means the file or the data changed, so nothing is saved. A change that lands between that check and the save is caught by `rowversion` and unique indexes.

`UnitSheet` holds the accepted column names, status names and number formats. Add new ones from real files there.

Files are untrusted. The unpacked size is measured before parsing, saved formula results are read but never calculated, and at most two files are processed at once.

## Change history

Entries are saved in the same transaction as the change. They never contain buyers' details. Actions before a workspace is entered, such as registering or accepting an invitation, are not recorded.

## Masterplan

Shapes are polygons with coordinates from 0 to 1, drawn over the picture. Availability comes only from the database.

**Versions.** A project has at most one draft. Publishing sets its date, and buyers see the newest published version. Published versions never change: editing one starts a draft that copies it. A new drawing keeps the shapes when its proportions match within 2%, and removes them otherwise.

**Uploaded files are untrusted.** `PlanDrawings` decides the type from the content, never from the name.
- Pictures are decoded and written again as WebP, at most 4,000 pixels long. Hidden data, such as the place a photo was taken, is lost on the way.
- `SvgCleaner` copies an SVG through a list of allowed elements, attributes and styles. Scripts, links, outside files and animations are left out, and the person is told. Add to that list with care.
- Files are sent with a policy that blocks scripts and outside requests, even when opened directly.
- Buyers can fetch only the drawing of the current published version of a published project.

Files are stored in SQL Server, so one backup covers everything. Only `MasterplanService` and `PublicProjectQueries` read them, so they can move to object storage later.

**Editor.** Every change is saved at once, one request at a time. `rowversion` stops two people from overwriting each other. To pick an outline, the SVG is shown in a sandboxed frame without scripts, and `outline.ts` measures the element under the pointer.

## Roadmap

1. Buyer journey on a sample project (done)
2. Sign-in, workspaces, roles, project, unit and inquiry management (done)
3. Excel import with a preview of changes (done)
4. **Masterplan upload, shape editor, preview and publishing (done)**
5. Odoo connection with reliable delivery
6. Pilot readiness: threat model, email service with password reset, shared key storage for sign-in cookies, forwarded headers behind a proxy, backups, monitoring, deployment, privacy review
