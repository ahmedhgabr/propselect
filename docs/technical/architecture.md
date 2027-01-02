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

`PublishedProjects()` in `PublicProjectQueries.cs` is the only route from an anonymous request to a project. It requires a published project and an active tenant. The one exception is `Visible()` in the same file, which also lets in the project whose `PreviewKey` came with the request (`PreviewPass`). Any new public query must start there.

## Project search

The project page loads `GET /units` and filters it in the browser. `frontend/src/search.ts` holds the rules, shared with the building page: what fits, the order, and how the filters move between the pages in their addresses. The map gets only the number of matches per building.

## Signed-in access

Four independent layers keep workspaces apart:

1. `WorkspaceFilter` reads the user's membership from the database on every request. Outsiders get `404`.
2. Every use case starts with `context.Demand(permission)`. Rules are in `Permissions.cs`.
3. A query filter limits every tenant-owned table to the current workspace, and returns nothing if there is none. Saving another workspace's record throws.
4. Foreign keys that include `TenantId` reject cross-workspace links.

Code that must look across workspaces calls `AcrossTenants<T>()`. Only public pages, sign-in, setup and the background jobs use it, so review any new use closely.

| | Owner | Administrator | Project manager | Sales manager | Viewer |
|---|---|---|---|---|---|
| View projects and units | ✓ | ✓ | ✓ | ✓ | ✓ |
| Edit projects, buildings, units | ✓ | ✓ | ✓ | | |
| Change prices and status | ✓ | ✓ | ✓ | ✓ | |
| Reserve units, share named links | ✓ | ✓ | ✓ | ✓ | |
| Inquiries | ✓ | ✓ | | ✓ | |
| Team, branding, change history and Odoo | ✓ | ✓ | | | |
| Manage owners | ✓ | | | | |
| Import | ✓ | ✓ | Set per person | Set per person | Set per person |

Import access is stored on the membership, apart from the role: `None`, `Offers` (price and status of existing units) or `Everything`. Project managers start with `Everything`, sales managers and viewers with `None`. Every import, of any kind, starts with `context.DemandImport()` and must keep to the level it returns.

## Overview and follow-up

`OverviewService` adds up units in the database and requests in memory, without reading any buyer's details. Weeks start on Sunday in Cairo time. Values are list prices, because the price a unit was finally sold for isn't recorded.

A request has one owner, one note and one day to follow up. The note stays out of the change history, and brokers never get it. For a request that reached Odoo the page offers no follow-up, so that it happens in one place.

## Brokers

A broker is a membership with the role `Broker` and the single permission `WorkAsBroker`, so every page of the team refuses them. What they may do is in `BrokerAccess`, one row for each project opened to them, with five separate switches: see the plan and availability, see prices, share their own link, ask for reservations, see buyers from their link.

- `BrokerService` is the only code that answers a broker. It starts from their own `BrokerAccess` rows and published projects, and leaves out every value that a switch hides. Switches are read on every request, so a change takes effect at once.
- Their link is an ordinary `SourceLink` that carries the broker. `BrokerAdminService.SyncLinkAsync` switches it on only while they have the switch and a WhatsApp number.
- They see a buyer's details only if the page told that buyer so (`Inquiry.SharedWithBroker`) and the switch is still on.
- Asking for a unit changes nothing about it. A `ReservationAsk` waits until someone on the team reserves the unit or declines.

## Excel import

`UnitImportService` compares the file with the project and returns every change plus a token. The token is a hash of the outcome and the versions of the units it changes. Importing sends the file and token back, and the service compares again. A different token means the file or the data changed, so nothing is saved. A change that lands between that check and the save is caught by `rowversion` and unique indexes.

`UnitSheet` holds the accepted column names, status names and number formats. Add new ones from real files there.

A project remembers what its own headings mean (`Project.SheetHeadings`), and those win over the built-in names. Buildings, floors and types that the project lacks are listed in the preview. A person chooses which to create, and the file is compared again.

Files are untrusted. The unpacked size is measured before parsing, saved formula results are read but never calculated, and at most two files are processed at once.

## Units from another source

`UnitFeed` says where one project's units come from. `UnitFeedService` lays them out as a sheet and hands them to `UnitImportService`, so every source follows the same rules as Excel.

- **Odoo:** the feed holds the model, the field that tells projects apart, the matched fields and the meaning of each status.
- **Online sheet:** `OnlineSheets` downloads it as `.xlsx` by its link. Columns are matched like those of an Excel file.
- **Another system** sends its list to `PUT /api/v1/units`. `SourceKeys` finds the project by the key. `UnitDelivery` keeps the latest list, so that a person can check it later.

For all of them:

- A person checks and imports the first time. Only then can the source be put in charge. Changing the matching or the sheet ends that.
- In charge means: prices and statuses of units that exist follow by themselves. `UnitSchedule` reads Odoo and sheets on time, and notices when a system has been silent for too long. New units wait for a person. Units missing from the source are reported, never deleted or changed.
- `ManagedFields` names what the source holds. Every service that changes a price or status asks it first, including Excel, price changes and reservations.
- If a reading fails, units keep their last values, and buyers see the date of the last good reading. The team is emailed once, after the second failure in a row. An empty answer counts as a failure, because it usually means the matching broke. So do price or status columns that came or went.

## Price changes

`PriceChangeService` shows every old and new price before saving, with a token like the import's. Only units that are available or not for sale change, and results are rounded to a whole unit of currency. A planned change is worked out again on its day from the prices of that day. `UnitSchedule` carries it out after midnight in Cairo.

## Change history

Entries are saved in the same transaction as the change. They never contain buyers' details. An entry without a user was made by a unit source. Actions before a workspace is entered, such as registering or accepting an invitation, are not recorded.

## Masterplan

Shapes are polygons with coordinates from 0 to 1, drawn over the picture. Availability comes only from the database.

**Versions.** A project has at most one draft. Publishing sets its date, and buyers see the newest published version. Published versions never change: editing one starts a draft that copies it. A new drawing keeps the shapes when its proportions match within 2%, and removes them otherwise.

**Uploaded files are untrusted.** `PlanDrawings` decides the type from the content, never from the name.
- Pictures are decoded and written again as WebP, at most 4,000 pixels long. Hidden data, such as the place a photo was taken, is lost on the way.
- `SvgCleaner` copies an SVG through a list of allowed elements, attributes and styles. Scripts, links, outside files and animations are left out, and the person is told. Add to that list with care.
- Files are sent with a policy that blocks scripts and outside requests, even when opened directly.
- Buyers can fetch only the drawing of the current published version of a published project.

Files are stored in SQL Server, so one backup covers everything. Only `MasterplanService`, `FloorPlanService`, `ProjectPhotoService`, `BrandService` and `PublicProjectQueries` read them, so they can move to object storage later.

**Zones.** A project may divide its buildings into zones and chooses the word for them (`Project.ZoneWordEn`, `ZoneWordAr`). Without a word, names that buildings already have are kept but never shown. A zone is only the text in `Building.Zone`; `ZoneService` keeps one spelling per project. Borders are drawn in the browser, for editors and buyers alike (`frontend/src/masterplan/borders.ts`): every place belongs to its nearest building, so borders follow the buildings and never overlap. Only borders that someone adjusted are stored, per plan version (`MasterplanBorder`), and they are published with the plan. New names and moves between zones show to buyers straight away, like other building details.

**PDF.** The server never opens a PDF. The browser of the person who uploads turns the chosen page into an SVG with pdf.js (`frontend/src/masterplan/pdf.ts`): a picture of the page, with its closed outlines laid over it unseen, so that a click can pick a building. Hidden layers and reviewers' comments are left out. The result is uploaded and cleaned like any other SVG. A page without outlines, such as a scan, is uploaded as a plain picture. pdf.js loads its fonts and decoders from `/pdfjs`, copied there by `vite.config.ts`. It runs without WebAssembly, because the security policy blocks it.

**Floor plans.** Each unit type can have one. It is cleaned and stored like a masterplan drawing, but has no draft. `UnusedPlanFiles` deletes drawings that nothing uses, so anything new that stores a drawing must be added there.

**Floor drawings.** `FloorLayoutService` keeps one drawing per floor, with a shape per unit. The editor is the masterplan's (`PlanEditor`), with units in place of buildings. Copying a floor reuses its stored file; `floorMatch.ts` suggests which unit goes where, and the server accepts only matches whose units are still on those floors. `BuildingCopyService` copies all floors to other buildings of the project: it matches units by number, or by their order on the floor if the numbers say nothing, and gives each building a token that stands for the matches the person saw. Buyers get shapes only of units that are for sale and still on that floor, and the colour always comes from the unit's status.

**Photos and logos** go through the same reader. Each photo is stored twice: a JPEG of at most 1,200 pixels and about 300 KB for the page and for link previews, and a WebP of at most 2,400 pixels for full screen. Logos keep their transparent parts.

**Progress.** A photo is a progress photo or belongs to the project, a building or a unit type. A place (`PhotoSpot`) groups pictures taken from the same point, so `SpotViewer` can step through the days and lay a render over the real photo. Progress is its own request, made only when the project has some.

**Saved units.** `shortlist.ts` keeps a buyer's list in the browser, one per project. The list page has the project's address with `?saved`, or `?u=A1/101&u=…` for a list someone shared, so it can't clash with a building's address. It reads the same unit list as the search, and so always shows current prices. `?offer` on a unit's page shows it as a sheet to print; the browser makes the PDF.

**Finding buildings.** A click first looks for an outline in the file (`outline.ts`). If there is none, as in a picture, `trace.ts` finds the area of similar colour around the click, closes thin lines, ignores printed numbers, and turns its edge into corners. It runs in the browser on a small part of the drawing. Shapes that are too large, long or ragged for a building are refused. Once three buildings are marked, so is anything more than four times the largest of them.

**New buildings** can be made in the editor: mark a shape, then enter the code. The building is saved first and its shape after that, so if the shape fails to save the building is still listed as not on the plan. The editor adds the building to its list itself instead of reloading the project, because a failed reload would close the editor.

**Labels** shrink to fit when most buildings on a plan are small, on both the editor and the buyers' map.

**Editor.** Every change is saved at once, one request at a time. `rowversion` stops two people from overwriting each other. To pick an outline, the SVG is shown in a sandboxed frame without scripts, and `outline.ts` measures the element under the pointer. A placed shape can be moved, turned, mirrored and copied to other buildings (`reshape.ts`). A copy is an ordinary shape and does not follow later changes to its original.

## Branding

A workspace has one logo and one main colour, used on all its public pages. `frontend/src/brand.ts` sets black or white text on the colour, whichever is easier to read, and one of the two always reaches a contrast of 4.5. The colours for available, reserved and sold never change. Only `#rrggbb` is accepted, because the value ends up in the page's styles.

## Link previews

Apps that show shared links read the page without running it. `PagePreviews` therefore answers `/p/…` with the same `index.html`, plus a title, a description and the cover photo of that project, building or unit. Everything is encoded, only published data is used, and addresses come from `App:PublicUrl`, never from the request. If the data cannot be read, the page opens without them. Price and availability are left out because apps keep previews for a long time.

## Odoo

```text
Inquiry + CrmDelivery ──(one transaction)──► SQL Server ──► CrmSender ──► the workspace's own Odoo
```

**Nothing gets lost.** When a workspace has a connection, each inquiry is saved together with a `CrmDelivery`. The buyer's request never waits for Odoo. `CrmSender` looks for waiting deliveries every five seconds (`Crm:PollSeconds`).

| What happens | Result |
|---|---|
| No answer, or a server error | The whole workspace waits: 1, 2, 5, 15, 30, then 60 minutes between attempts, without giving up |
| Key, database or permission refused | Sending stops until an administrator fixes the connection. Inquiries keep waiting |
| Odoo refuses one lead | That one is tried 5 times, then marked as refused with Odoo's reason. An administrator can send it again. Others continue |

**No duplicates.** Leads are created with Odoo's `load` method and our reference as external ID, `propselect.inquiry_…`. Sending the same inquiry again finds the first lead and does not overwrite what the sales team changed. That makes it safe to repeat a send whose answer was lost. Several servers can send at once: each delivery is claimed for two minutes first.

**Dropped connections.** Odoo 17 sometimes closes a connection without answering when requests arrive together. `OdooCrm` repeats the request up to three times at once. Every call it makes is safe to repeat; keep it that way.

**Versions.** `OdooCrm` asks the server for its version. Odoo 19 and later use the JSON-2 API, and 14 to 18 use JSON-RPC, which Odoo removes in version 22. "Check now" detects it again after an upgrade.

**Keys.** `SecretStore` encrypts them with ASP.NET Core data protection, separately for each workspace. The encryption keys are outside the database. The API never returns a CRM key, and it stays out of logs and the change history. A saved key is only ever sent to the address, database and user it was entered for.

**Addresses come from customers**, so `PublicNetworkOnly` refuses private and internal addresses at the moment of connecting. Only `https` is accepted, redirects are not followed, and answers are limited in size and time. `Crm:AllowPrivateAddresses` turns this off for a local Odoo and is only set in development. Never set it in production.

Another CRM would implement `ICrm`.

## Accounts and email

- `AccountMail` writes the three emails: confirmation, new password, invitation. `Mailer` sends them over SMTP in the background, so a page's speed never reveals whether an account exists. The queue is in memory: a restart can lose a message, and people can ask for it again.
- `InquiryAlerts` emails members chosen on the Team page about a new inquiry, in both languages and without the buyer's details. At most 30 an hour per workspace, because anyone can send inquiries.
- `Reminders` emails whoever holds a unit once, from 9:00 in Cairo on the day before the end date. It never changes the unit. `TeamMail` is the shared layout of both.
- Links use `App:PublicUrl`, never the request's `Host` header. Their secrets come after `#`, which browsers do not send to servers.
- Confirming an address needs the link **and** the password. Otherwise someone could register another person's address, wait for them to open the link, and share the account.
- With email on, an invitation's link goes only to the invited person. Following it proves they own the address.
- **Without a mail server** (development only) addresses are not checked, and invitation links are shown to the inviter. Production refuses to start that way.

## On the developer's own website

- **Embedding.** `PagePreviews` names the project's `AllowedSites` in `frame-ancestors`. Every other page keeps `'none'`.
- **Own address.** `UseOwnAddresses` in `Hosting.cs` finds the project by the request's host, through `IWebAddresses`, which remembers known ones for a minute. Only that project's page, its API and the app's files are served. Everything else leads to the project. `Domain` counts only after `DomainCheckedAt`, and is unique from then on.
- **Certificates.** Caddy gets one on the first visit, after asking `/own-address`.
- **Private preview.** `via.ts` keeps the key in the address while someone moves around, and the page never puts it in an address that it offers to share. The form sends nothing.

## Running it

One container serves the API and the web app. `Hosting.cs` holds what the public internet requires: trusted proxy, security headers, visitor addresses. `Production.Demand` refuses to start with unsafe settings. `dotnet PropSelect.Api.dll migrate` updates the database with an administrator's account, and the app itself runs with one that can only read and write rows.

See [operations](operations.md), [threat model](security.md) and [privacy](privacy.md).
