# Database

One `dbo` schema. Tenant-owned tables carry `TenantId`, and foreign keys include it.

```mermaid
erDiagram
  Tenants ||--o{ Projects : owns
  Tenants ||--o{ UnitTypes : owns
  Tenants ||--o{ Memberships : has
  AspNetUsers ||--o{ Memberships : "joins through"
  Tenants ||--o{ Invitations : sends
  Tenants ||--o{ AuditEntries : records
  Projects ||--o{ Buildings : has
  Projects ||--o{ PaymentPlans : offers
  Projects ||--o{ Masterplans : versions
  Buildings ||--o{ Floors : has
  Buildings ||--o{ Units : contains
  Floors |o--o{ Units : "may hold"
  UnitTypes ||--o{ Units : describes
  PlanFiles ||--o{ Masterplans : "is drawn in"
  PlanFiles |o--o{ UnitTypes : "is floor plan of"
  Projects ||--o{ ProjectPhotos : shows
  PlanFiles ||--o{ ProjectPhotos : "is stored in"
  Tenants ||--o| Brands : "looks like"
  PlanFiles |o--o{ Brands : "is logo of"
  Masterplans ||--o{ MasterplanShapes : has
  Buildings ||--o{ MasterplanShapes : "is drawn as"
  Projects ||--o{ Inquiries : receives
  Units |o--o{ Inquiries : "may concern"
  Tenants ||--o| CrmConnections : "sends through"
  Inquiries ||--o| CrmDeliveries : "is sent as"
  Tenants ||--o| PrivacySettings : promises
```

| Rule | Enforced by |
|---|---|
| Nothing links across tenants | `TenantId` in every foreign key |
| A unit's floor is in its building | Key on `TenantId, BuildingId, FloorId` |
| A shape and its building share a project | Keys on `TenantId, ProjectId, …` |
| Unique codes | Project per tenant, building per project, unit per building |
| One masterplan draft per project | Filtered unique index. A draft has no `PublishedAt` |
| One shape per building in a masterplan version | Unique `MasterplanId, BuildingId` |
| A repeated submission is stored once | Unique `ProjectId, SubmissionId` |
| Concurrent unit, project and masterplan edits are detected | `rowversion` |
| One membership per person and workspace | Unique `TenantId, UserId` |
| One CRM connection per workspace, one delivery per inquiry | Unique `TenantId`, unique `TenantId, InquiryId` |
| CRM keys cannot be read from the database alone | Encrypted with keys kept outside it |
| One set of privacy settings and one brand per workspace | Unique `TenantId` |
| Invitation secrets cannot be read back | Only a SHA-256 hash is stored |

`FloorId` is empty for villas. An empty price means "on request". Deletes never cascade.

Add a migration. In `backend`, with the connection string set:

```bash
dotnet tool restore
dotnet ef migrations add NAME -p src/PropSelect.Infrastructure -s src/PropSelect.Api -o Persistence/Migrations
```
