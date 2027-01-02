# Database

One `dbo` schema. Tenant-owned tables carry `TenantId`, and foreign keys include it.

```mermaid
erDiagram
  Tenants ||--o{ Projects : owns
  Tenants ||--o{ Memberships : has
  AspNetUsers ||--o{ Memberships : "joins through"
  Tenants ||--o{ Invitations : sends
  Tenants ||--o{ AuditEntries : records
  Projects ||--o{ Buildings : has
  Projects ||--o{ UnitTypes : offers
  Projects ||--o{ PaymentPlans : offers
  PaymentPlans ||--o{ PaymentPlanPrices : "is priced by"
  Units ||--o{ PaymentPlanPrices : "costs on a plan"
  Projects ||--o{ Masterplans : versions
  Buildings ||--o{ Floors : has
  Buildings ||--o{ Units : contains
  Floors ||--o| FloorLayouts : "is drawn as"
  PlanFiles ||--o{ FloorLayouts : "is drawn in"
  FloorLayouts ||--o{ FloorLayoutShapes : has
  Units ||--o{ FloorLayoutShapes : "is drawn as"
  Floors |o--o{ Units : "may hold"
  UnitTypes ||--o{ Units : describes
  PlanFiles ||--o{ Masterplans : "is drawn in"
  PlanFiles |o--o{ UnitTypes : "is floor plan of"
  Projects ||--o{ ProjectPhotos : shows
  PlanFiles ||--o{ ProjectPhotos : "is stored in"
  Projects ||--o{ PhotoSpots : has
  PhotoSpots |o--o{ ProjectPhotos : "was the place of"
  Buildings |o--o{ ProjectPhotos : "is shown in"
  UnitTypes |o--o{ ProjectPhotos : "is shown in"
  Tenants ||--o| Brands : "looks like"
  PlanFiles |o--o{ Brands : "is logo of"
  Masterplans ||--o{ MasterplanShapes : has
  Buildings ||--o{ MasterplanShapes : "is drawn as"
  Projects ||--o{ Inquiries : receives
  Units |o--o{ Inquiries : "may concern"
  Inquiries ||--o{ InquiryUnits : lists
  Units ||--o| Reservations : "is held by"
  Projects ||--o{ SourceLinks : "is shared through"
  SourceLinks |o--o{ Inquiries : brought
  Memberships ||--o{ BrokerAccess : "works as broker in"
  Projects ||--o{ BrokerAccess : "is open to"
  AspNetUsers |o--o{ Inquiries : answers
  AspNetUsers |o--o{ SourceLinks : "shares as broker"
  Units ||--o{ ReservationAsks : "is asked for in"
  Memberships ||--o{ ReservationAsks : asks
  Units ||--o{ InquiryUnits : "is on the list of"
  Projects ||--o| UnitFeeds : "reads units through"
  Projects ||--o{ PriceChanges : "has planned or past"
  Tenants ||--o| CrmConnections : "sends through"
  Inquiries ||--o| CrmDeliveries : "is sent as"
  Tenants ||--o| PrivacySettings : promises
```

| Rule | Enforced by |
|---|---|
| Nothing links across tenants | `TenantId` in every foreign key |
| A unit's floor is in its building | Key on `TenantId, BuildingId, FloorId` |
| A web address opens one project | Unique index on `Projects.Domain` where `DomainCheckedAt` is set. `AllowedSites` is a JSON list, and `PreviewKey` is kept out of the change history |
| A unit's type is of its project | Keys on `TenantId, ProjectId, …`; a unit stores its building's project |
| A shape on a floor's drawing is of a unit in that building | Keys on `TenantId, BuildingId, …` |
| A plan's price is for a unit of the same project, once | Keys on `TenantId, ProjectId, …`, unique `UnitId, PaymentPlanId` |
| A photo's building, type and place are of its project | Keys on `TenantId, ProjectId, …` |
| One drawing per floor, one shape per unit on it | Unique `BuildingId, Floor` and `FloorLayoutId, UnitId` |
| A shape and its building share a project | Keys on `TenantId, ProjectId, …` |
| One reservation per unit | Unique `UnitId` in `Reservations` |
| A broker has one set of switches per project | Unique `ProjectId, BrokerId` in `BrokerAccess`, where `BrokerId` is a user |
| A request and its link share a project | Keys on `TenantId, ProjectId, …` |
| Unique codes | Project per tenant, building per project, unit per building |
| One masterplan draft per project | Filtered unique index. A draft has no `PublishedAt` |
| One shape per building in a masterplan version | Unique `MasterplanId, BuildingId` |
| A repeated submission is stored once | Unique `ProjectId, SubmissionId` |
| Concurrent unit, project, masterplan and floor drawing edits are detected, and edits of a request's note | `rowversion` |
| One membership per person and workspace | Unique `TenantId, UserId` |
| One CRM connection per workspace, one delivery per inquiry | Unique `TenantId`, unique `TenantId, InquiryId` |
| One source of units per project | Unique `ProjectId` in `UnitFeeds` |
| A key belongs to one project | Unique `KeyHash` in `UnitFeeds` |
| CRM keys cannot be read from the database alone | Encrypted with keys kept outside it |
| One set of privacy settings and one brand per workspace | Unique `TenantId` |
| Invitation secrets cannot be read back | Only a SHA-256 hash is stored |

`FloorId` is empty for villas. An empty price means "on request". Deletes never cascade, except that a plan's prices go with the plan or the unit, the units a buyer listed go with the inquiry, and a reservation goes with its unit. `Units.Price` is the main price. A payment plan with `HasOwnPrices` uses `PaymentPlanPrices` instead, and is not offered on a unit without a row there. The rooms of a unit type (`UnitTypes.Rooms`) and the places near a project (`Projects.Nearby`) are JSON, because they are only read and replaced as a whole. So are the matching and last report of a `UnitFeed`, the scope of a `PriceChange`, and a project's own Excel headings.

`ProjectPhotos.Kind` is empty for photos from before labels existed. Buyers see them without one until the developer chooses it. Deleting a building or a unit type deletes its photos too, in the service.

`UnitTypesPerProject` moves older data: a type used by several projects is copied for each of them, and a type that no unit uses goes to the workspace's oldest project. A workspace without projects loses its types. Back up first.

Add a migration. In `backend`, with the connection string set:

```bash
dotnet tool restore
dotnet ef migrations add NAME -p src/PropSelect.Infrastructure -s src/PropSelect.Api -o Persistence/Migrations
```
