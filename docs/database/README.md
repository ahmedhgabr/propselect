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
  Masterplans ||--o{ MasterplanShapes : has
  Buildings ||--o{ MasterplanShapes : "is drawn as"
  Projects ||--o{ Inquiries : receives
  Units |o--o{ Inquiries : "may concern"
```

| Rule | Enforced by |
|---|---|
| Nothing links across tenants | `TenantId` in every foreign key |
| A unit's floor is in its building | Key on `TenantId, BuildingId, FloorId` |
| A shape and its building share a project | Keys on `TenantId, ProjectId, …` |
| Unique codes | Project per tenant, building per project, unit per building |
| One current masterplan per project | Filtered unique index |
| A repeated submission is stored once | Unique `ProjectId, SubmissionId` |
| Concurrent unit and project edits are detected | `rowversion` |
| One membership per person and workspace | Unique `TenantId, UserId` |
| Invitation secrets cannot be read back | Only a SHA-256 hash is stored |

`FloorId` is empty for villas. An empty price means "on request". Deletes never cascade.

Add a migration, with the connection string set:

```bash
dotnet tool restore
dotnet ef migrations add NAME -p src/PropSelect.Infrastructure -s src/PropSelect.Api -o Persistence/Migrations
```
