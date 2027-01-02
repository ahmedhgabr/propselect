# API

In development, the full description is at `/openapi/v1.json`.

## Workspace API

- Account: `/api/v1/account`. Workspace: `/api/v1/workspaces/{workspace}`.
- Changes need the header `X-PropSelect: 1`.
- Editing a project or unit needs the `version` you read. If it has changed since, you get `409` with code `changed`.
- Errors: `400` with a code per field, `401` signed out, `403` role not allowed, `404` missing or not yours, `409` with a code.
- Account requests are limited to 20 a minute per address (`RateLimits:AccountRequestsPerMinute`). Five wrong passwords lock an account for 15 minutes.

### Excel

| Request, under `/projects/{id}` | Result |
|---|---|
| `GET /units.xlsx?lang=ar` | Current units, ready to edit and import |
| `GET /units-template.xlsx?lang=ar` | Example rows with every column of this project, and a sheet that explains them |
| `POST /import/preview` with form field `file` | Every change and problem, and a `token`. Saves nothing |
| `POST /import` with `file` and `token` | Imports. `409` with `previewOutdated` or `importProblems` if it cannot |

| `POST /import/headings` with `file` | The file's columns with a first value, and what each is taken for |
| `PUT /import/headings` | Remembers what the project's own headings mean: `headings` with `key`, `field` and, for a plan's price, `planId` |
| `POST /import/missing` | Creates `buildings`, `floors` and `types` that the preview listed under `missing`, as chosen by a person |

Each payment plan with its own price list has a column, known by the two numbers in its heading: down payment and years. The `planPrices` of `PUT /units/{id}` and `PUT /units/{id}/offer` change only the plans they name.

Both imports follow the member's import access, set with `PUT /team/members/{id}/access` (`role`, `importAccess` as `none`, `offers` or `everything`, and `inquiryAlerts`). Without `importAccess`, the role's starting level is used.

## Masterplan

Base: `/api/v1/workspaces/{workspace}/projects/{id}/masterplan`. Reading needs any role; the rest needs a role that manages projects.

| Request | Does |
|---|---|
| `GET /` | The draft, the published version and a list of earlier ones |
| `GET /files/{fileId}` | A drawing |
| `POST /upload` | Form fields `file` and, when there is a draft, `rowVersion`. Starts or replaces the draft's drawing. Returns `partsLeftOut` and `shapesRemoved` |
| `POST /draft` | Starts a draft from a published `version` |
| `PUT /draft` | Replaces all shapes: `rowVersion` and `shapes` of `buildingId` and `points`. Returns the next `rowVersion` |
| `POST /draft/publish`, `POST /draft/discard` | Needs `rowVersion` |

- An outdated `rowVersion` returns `409` with code `changed`. Publishing without shapes returns `409` with `noShapes`.
- An unusable file returns `400` with one code under `errors.file`: `pdf` (the web app converts PDFs before sending them), `notImage`, `tooLarge`, `tooManyPixels`, `tooNarrow`, `svgTooLarge`, `svgUnreadable`, `svgNoSize` or `svgTooComplex`.

## Floor plans

Base: `/api/v1/workspaces/{workspace}/unit-types/{id}/floor-plan`. Reading needs any role; the rest needs a role that manages projects.

| Request | Does |
|---|---|
| `GET /{fileId}` | The drawing. `GET /unit-types` gives the `floorPlanFileId` |
| `POST /` with form field `file` | Adds or replaces the floor plan. Returns `partsLeftOut`. Unusable files are refused as for a masterplan |
| `DELETE /` | Removes it |

## Photos

Base: `/api/v1/workspaces/{workspace}/projects/{id}/photos`. Reading needs any role; the rest needs a role that manages projects. `GET /projects/{id}` lists them.

| Request | Does |
|---|---|
| `GET /{fileId}` | A photo |
| `POST /` with form fields `file` and `details` | Adds one at the end. `notImage`, `tooLarge`, `tooManyPixels` or `tooNarrow` if it cannot be used, `409` with `tooManyPhotos` after 12 in one place or 500 of progress |
| `PUT /{photoId}` with the details | Changes where it is shown and what it says |
| `PUT /order` with `ids` | Sets the order of the photos in one place. Needs each of them once, or returns `409` with `changed` |
| `DELETE /{photoId}` | Removes one |

`details` is JSON: `{ "kind": "real | render", "takenOn": "2026-11-05", "isProgress": false, "buildingId": null, "unitTypeId": null, "spotId": null, "noteEn": null, "noteAr": null }`. A real photo needs its date. Progress needs real photos (`progressReal`). A photo with neither a building nor a type belongs to the project.

Photo places: `POST /projects/{id}/spots`, `PUT` and `DELETE /spots/{id}`, with `nameEn`, `nameAr`, and `x`, `y` (0 to 1) and `direction` (degrees clockwise from the top), all optional. Deleting one keeps its photos.

Buildings take `deliveryYear` with `deliveryQuarter` (1 to 4), units take `finishing` (`coreAndShell`, `semiFinished` or `fullyFinished`). Both can be empty.

`PUT /projects/{id}/location` takes `mapUrl` (https only) and `nearby`: up to 15 of `{ "nameEn", "nameAr", "minutes" }`, in the order buyers see them. It replaces what was there.

A project's `descriptionEn` and `descriptionAr` hold up to 1,000 characters each, and need each other.

## Branding

Base: `/api/v1/workspaces/{workspace}/brand`. Owners and administrators only.

| Request | Does |
|---|---|
| `GET /`, `PUT /` | `color` as `#rrggbb`, or `null` for the standard one. Reading also gives `logoFileId` |
| `GET /logo/{fileId}`, `POST /logo`, `DELETE /logo` | The logo. Unusable files are refused as for a masterplan |

## Odoo

Base: `/api/v1/workspaces/{workspace}/integrations/odoo`. Owners and administrators only.

| Request | Does |
|---|---|
| `GET /` | The connection, without its key, and how many inquiries are waiting, refused and sent |
| `PUT /` | Connects or changes: `url`, `database`, `login`, `apiKey`, `language`. Checked with Odoo before saving. Without `apiKey` the saved one is kept, unless `url`, `database` or `login` change |
| `POST /check` | Checks the saved connection again |
| `GET /teams`, `PUT /settings` | Sales teams in Odoo. Sets `teamId` and `language` |
| `DELETE /` | Deletes the connection and its key |
| `GET /deliveries?status=&page=` | Each inquiry's delivery: `waiting`, `sent` or `failed` |
| `POST /deliveries/{id}/retry`, `POST /deliveries/retry` | Sends one refused inquiry again, or all of them |

| `GET /models`, `/models/{model}/fields`, `/models/{model}/fields/{field}/values` | What Odoo holds, to choose where units are |

Requests about the connection share the account limit of 20 a minute per address. Reading units shares the limit of imports.

Problems have a code: `unreachable`, `timeout`, `addressNotFound`, `certificate`, `privateAddress`, `redirected`, `notOdoo`, `oldVersion`, `unexpected`, `database`, `keyRefused`, `keyUnreadable`, `noAccess`, `noCrm` or `rejected`.

## Units from another source

A project can follow one source: Odoo, an online sheet or another system. Base: `/api/v1/workspaces/{workspace}/projects/{id}/unit-source`. Owners and administrators only.

| Request | Does |
|---|---|
| `GET /` | Whether Odoo is connected, the source (`kind` is `odoo`, `sheet` or `system`), who is in charge, and how the last reading went |
| `PUT /odoo` | Saves the matching: `model`, `filterField`, `filterValue`, `matches` and `statuses`. Odoo stops being in charge |
| `PUT /sheet` with `url` | Reads from this sheet. It stops being in charge until someone checks it again |
| `POST /sheet/headings` | The sheet's columns, as for Excel. Their meaning is saved with `PUT /import/headings` |
| `PUT /system` with `name` | Returns a `key`, once. An earlier key stops working |
| `POST /preview`, `POST /import` with `token` | Like Excel, except that units with a problem are left out of the import |
| `PUT /run` | `inCharge` and `everyHours` (1, 6, 24 or empty). For a system, `everyHours` is the longest it may stay silent. `409` with `importFirst` before the first import |
| `DELETE /` | Forgets the source and its key. Units stay |

A project that already has another kind of source answers `409` with `otherSource`. While a source is in charge, other ways of changing a price or status it holds get `409` with `managedByOdoo` or `managedBySource`.

Reading adds these codes:
- All: `emptyList`, and `sourceChanged` when a sheet or system has other price or status columns than the ones that were checked.
- Odoo: `noModel`, `noModelAccess`, `noField`, `tooManyRecords`.
- Sheets: `sheetPrivate`, `sheetGone`, `sheetSilent`, `sheetFormat`, `sheetTooLarge`, `privateAddress`, `addressNotFound`, `certificate`.
- Systems: `nothingReceived`, `systemSilent`.

### Sending units from your own system

An owner or administrator chooses **Unit source** in the project, then **Another system**, and gets a key for that project. The page also has these instructions to copy (`frontend/src/admin/systemGuide.ts`; keep both the same).

Send the full list of the project's units whenever something changes:

```
PUT /api/v1/units
Authorization: Bearer us_…
Content-Type: application/json

{
  "units": [
    {
      "building": "B1", "number": "101", "floor": 1, "type": "Apartment A",
      "area": 120.5, "bedrooms": 3, "bathrooms": 2,
      "price": 4500000, "status": "available", "finishing": "fullyFinished", "zone": "Phase 1",
      "planPrices": [{ "downPaymentPercent": 10, "years": 7, "price": 5200000 }]
    }
  ]
}
```

- Only `building` and `number` are required. Building is the code or name used in the project.
- Fields that no unit has stay as they are. If one unit has a price, a unit without one becomes "price on request".
- `status`: `available`, `reserved`, `sold`, `notForSale`. `finishing`: `coreAndShell`, `semiFinished`, `fullyFinished`.
- `planPrices` is only for payment plans with their own price list, found by down payment and years.
- Up to 5,000 units and 5 MB, and 20 requests a minute from one address.

| Answer | Means |
|---|---|
| `200` | Prices and statuses were updated |
| `202` | Received. Someone still has to check and import the units in the project |
| `400` | The list cannot be read, or names an unknown payment plan (`unknownPlan`). Nothing was changed |
| `401` | The key is wrong or was replaced |
| `409` | The price or status fields differ from the ones that were checked (`sourceChanged`). Nothing was changed |
| `429` | Too many requests. Wait a minute |

`200` and `202` carry `state`, `changed`, `newUnits` (waiting for a person to add them), `missing` (units of the project that the list does not have; never deleted) and `problems` with `building`, `number`, `field`, `code` and `value`.

## Changing many prices

| Request | Does |
|---|---|
| `POST /projects/{id}/price-changes/preview` | Old and new prices, and a `token`. Takes `buildings`, `types`, `floors` (empty means all), `mainPrice`, `plans`, either `percent` or `amount`, and `startsOn` |
| `POST /projects/{id}/price-changes` | The same with the `token`. Changes the prices now, or keeps the change for `startsOn` |
| `GET /projects/{id}/price-changes`, `DELETE /price-changes/{id}` | Planned and past changes. Cancels a planned one |

## Accounts, privacy and health

| Request | Notes |
|---|---|
| `GET /account/options` | `codeNeeded`: whether registering needs a code |
| `POST /account/register` | `confirmEmail: true` means nobody is signed in until the emailed link is used |
| `POST /account/confirm` | `token` and `password` |
| `POST /account/password/forgot` | Always `200`, whether or not the account exists |
| `POST /account/password/reset` | `token` and the new `password`. Ends all other sessions within a minute |
| `POST …/team/invitations` | `token` is `null` when the link was emailed |
| `GET`, `PUT …/privacy` | `policyUrl` and `keepInquiriesMonths` (empty, 3, 6, 12, 24 or 36). Owners and administrators |
| `PUT …/units/{id}/reservation` | `holderId`, `endsOn`, `note` and the unit's `version`. Reserves an available unit, or changes who holds it and until when. `POST …/units/{id}/release` makes it available again |
| `GET …/reservations` | Every reserved unit, soonest end first. Those without a `reservation` were marked in a file or form that doesn't say by whom. `…/reservations/people` lists who may hold a unit |
| `GET`, `POST …/projects/{id}/links` | Named links, each with a `code` for `?via=` in the project's address. `PUT`, `DELETE …/links/{id}`; one that brought requests can only be switched off |
| `GET`, `PUT …/projects/{id}/website` | Websites that may embed the project, and its own web address. `PUT` needs `version`. `POST …/website/check` looks up where the address leads: `409 addressElsewhere` if not here |
| `POST`, `DELETE …/projects/{id}/preview-link` | Creates or replaces, and stops, the private preview |
| `GET …/brokers` | Brokers with their projects, `switches` and counts, and open invitations. `POST …/brokers/invitations` takes `email` and `projects`, each with `projectId` and `switches`. Owners and administrators |
| `PUT …/brokers/{id}/projects/{projectId}` | The switches `seePlan`, `seePrices`, `shareLink`, `askReservations` and `seeBuyers`. Opens the project if it was closed; `DELETE` closes it. `PUT …/brokers/{id}/whatsapp`, `DELETE …/brokers/{id}` |
| `POST …/reservations/asks/{id}/decline` | To approve, send the ask's id as `askId` when reserving the unit |
| `GET …/broker` | For brokers only: their number, projects, links and asks. `…/broker/projects/{id}` has the units, with `null` for what they may not see, and `…/broker/buyers` the buyers who were told |
| `POST …/broker/units/{id}/ask` | Asks the team to reserve it. `DELETE …/broker/asks/{id}` withdraws a waiting one. `PUT …/broker/whatsapp` sets their number |
| `GET …/inquiries` | Newest first. `status` filters; `released=true` gives buyers still waiting for a unit that is available now, and `unit={id}` those waiting for one unit. `mine=true`, `due=true` (open, with a follow-up today or earlier) and `find=` narrow it. `GET …/inquiries/new-count` has the numbers |
| `PUT …/inquiries/{id}/follow-up` | `ownerId`, `note`, `followUpOn` and the `version` you read. `GET …/inquiries/people` lists who can answer |
| `GET …/overview` | Units and list value per building, type and status. `requests` has the last 12 weeks by source and the most asked units, and is `null` for roles without inquiries |
| `DELETE …/inquiries/{id}` | Owners and administrators. Not sent to Odoo if still waiting. A lead already there stays |
| `GET /health` | `200` or `503`, with a state for the database, the Odoo sender and the backup |

An emailed link that expired or was used returns `404`.

## Public API

Base: `/api/v1/public/projects/{slug}`.

| Request | Returns |
|---|---|
| `GET /` | Project, masterplan with shapes, buildings with availability |
| `GET /photos/{fileId}`, `GET /logo/{fileId}` | Photos of the project and the developer's current logo |
| `GET /masterplan/{fileId}` | The drawing of the published plan. Older drawings and drafts return `404` |
| `GET /floor-plans/{fileId}` | The floor plan of a unit in this project. `404` if no unit that buyers can see uses it |
| `GET /progress` | Every progress photo, newest first, and the photo places that have pictures |
| `GET /units` | Every unit buyers can see, in all buildings. `type` is a position in `types`. `planPrices` has one entry for each plan in `plans` with `ownPrices`, empty where the unit isn't offered on it |
| `GET /buildings/{code}` | Floors and units |
| `GET /buildings/{code}/units/{number}` | Unit, floor plan, payment options |
| `POST /inquiries` | `202` when accepted. `via` is the code of a named link; an unknown one is ignored. `brokerNamed` says that the form named the broker, and without it the broker never sees the request |
| `POST /links/{code}/whatsapp` | Adds one to the link's count. Always `204` |

`?preview={key}` on any `GET` above opens an unpublished project, with its draft masterplan. A wrong key changes nothing. Files in the answer carry the key. Requests can't be sent from a preview of an unpublished project.

`GET /own-address?domain=` (no `/api`) answers `200` for a developer's working address and `404` for any other. The proxy asks it before getting a certificate.

- Unpublished projects, unknown codes and units not for sale all return `404`.
- `price` is `null` when prices are hidden, not set, or the unit is not available.
- `developer` names the company that receives an inquiry, and its privacy policy.
- More than 1,200 requests a minute from one address return `429` (`RateLimits:PublicReadsPerMinute`).
- Internal IDs are never returned, except the file ID in the drawing's address.

## Sending an inquiry

```json
{
  "submissionId": "a new GUID, reused when retrying",
  "type": "callback | siteVisit | information | availability",
  "fullName": "…",
  "phone": "01012345678",
  "message": "optional",
  "language": "ar | en",
  "buildingCode": "optional",
  "unitNumber": "optional, needs buildingCode",
  "units": [{ "buildingCode": "A1", "number": "101" }],
  "visitDay": "2027-01-06, optional",
  "visitTime": "morning | afternoon | evening, optional"
}
```

- Invalid fields return `400` with codes: `required`, `invalid` or `tooLong`.
- `availability` means "tell me when this unit is available" and needs a unit. The visit fields count only for `siteVisit`; the day can be up to 90 days ahead.
- `units` is the buyer's own list, up to 20. Units that are no longer offered are left out.
- More than 10 requests a minute from one address return `429`. Change it with `RateLimits:InquiriesPerMinute`.
- A filled `website` field marks a bot: it gets `202`, and nothing is saved.
