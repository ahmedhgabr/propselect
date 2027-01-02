import type { DayPart, Finishing, InquiryType, NearbyPlace, Room, Text } from '../api/types.ts'

export type Role = 'owner' | 'administrator' | 'projectManager' | 'salesManager' | 'viewer'
export type Permission = 'view' | 'manageProjects' | 'changeOffers' | 'handleInquiries' | 'manageTeam' | 'manageIntegrations' | 'managePrivacy' | 'manageBrand'
export type Status = 'available' | 'reserved' | 'sold' | 'notForSale'
export type InquiryStatus = 'new' | 'contacted' | 'closed'

export const roles: Role[] = ['owner', 'administrator', 'projectManager', 'salesManager', 'viewer']
export const statuses: Status[] = ['available', 'reserved', 'sold', 'notForSale']
export const inquiryStatuses: InquiryStatus[] = ['new', 'contacted', 'closed']
export const currencies = ['EGP', 'USD', 'EUR', 'SAR', 'AED']

export type ImportAccess = 'none' | 'offers' | 'everything'
export const importLevels: ImportAccess[] = ['none', 'offers', 'everything']
export type WorkspaceItem = { slug: string; name: string; role: Role; permissions: Permission[]; importAccess: ImportAccess }
export type Account = { fullName: string; email: string; workspaces: WorkspaceItem[] }

export type ProjectListItem = { id: string; code: string; name: Text; status: 'draft' | 'published'; units: number; available: number; plan: PlanPicture | null }
export type PlanPicture = { fileId: string; width: number; height: number }
export type BuildingItem = { id: string; code: string; name: Text; sortOrder: number; lowestFloor: number | null; highestFloor: number | null; units: number; available: number; zone: string | null; deliveryYear: number | null; deliveryQuarter: number | null }
export type PhotoItem = {
  id: string; smallFileId: string; width: number; height: number; kind: 'real' | 'render' | null; takenOn: string | null; isProgress: boolean
  buildingId: string | null; unitTypeId: string | null; spotId: string | null; noteEn: string | null; noteAr: string | null
}
export type SpotItem = { id: string; name: Text; x: number | null; y: number | null; direction: number | null }
export type ProjectDetails = {
  id: string; code: string; slug: string; name: Text; location: Text; currency: string; showPrices: boolean; whatsApp: string | null; description: Text | null; zoneWord: Text | null
  photos: PhotoItem[]
  spots: SpotItem[]
  mapUrl: string | null
  nearby: NearbyPlace[]
  plan: PlanPicture | null
  status: 'draft' | 'published'; version: string; buildings: BuildingItem[]
  /** `pricedUnits` is missing for a plan on the main prices. */
  paymentPlans: { id: string; downPaymentPercent: number; years: number; pricedUnits: number | null }[]
}

export type UnitType = { id: string; name: Text; floorPlanFileId: string | null; floorPlanUrl: string | null; rooms: Room[] }
export type UnitItem = {
  id: string; number: string; floor: number | null; unitTypeId: string; area: number; bedrooms: number; bathrooms: number
  price: number | null; status: Status; updatedAt: string; version: string; planPrices: Record<string, number>; finishing: Finishing | null
  /** Buyers who asked to be told when it is available. Empty for people who can't open requests. */
  waiting: number | null
  /** Empty for people who can't reserve, too. */
  reservation: Reservation | null
}
export type Reservation = { holderId: string; holderName: string; isYou: boolean; hasLeft: boolean; endsOn: string; note: string | null }
export type ReservedUnit = { unitId: string; number: string; version: string; buildingId: string; buildingCode: string; projectId: string; projectName: Text; reservation: Reservation | null; waiting: number | null }
export type ReservationList = { units: ReservedUnit[]; today: string }
export type Person = { id: string; name: string; isYou: boolean }
/** `code` is what follows "via" in its address. */
export type SourceLink = { id: string; code: string; name: string; whatsApp: string | null; isActive: boolean; requests: number; presses: number }
export type PricedPlan = { id: string; downPaymentPercent: number; years: number }
export type BuildingInventory = { id: string; projectId: string; code: string; name: Text; projectName: Text; currency: string; floors: number[]; units: UnitItem[]; unitTypes: UnitType[]; pricedPlans: PricedPlan[] }

export type InquiryItem = {
  id: string; type: InquiryType; status: InquiryStatus; fullName: string; phone: string; message: string | null
  language: string; projectName: Text; buildingCode: string | null; unitNumber: string | null; zone: Text | null; createdAt: string
  crmStatus: DeliveryStatus | null; crmUrl: string | null; units: { buildingCode: string; number: string }[]
  visitDay: string | null; visitTime: DayPart | null; unitStatus: Status | null
  /** The name of the link the buyer came through. */
  source: string | null
}
export type InquiryPage = { items: InquiryItem[]; total: number; page: number; pageSize: number }

export type Team = {
  members: { id: string; fullName: string; email: string; role: Role; importAccess: ImportAccess; inquiryAlerts: boolean; joinedAt: string; isYou: boolean }[]
  invitations: { id: string; email: string; role: Role; expiresAt: string }[]
  emailEnabled: boolean
}
export type ActivityItem = { id: string; at: string; userName: string; action: 'created' | 'updated' | 'deleted'; entityType: string; label: string; changes: string | null }
export type ActivityPage = { items: ActivityItem[]; hasMore: boolean }

export type ImportField = 'building' | 'number' | 'floor' | 'type' | 'area' | 'bedrooms' | 'bathrooms' | 'price' | 'status' | 'zone' | 'planPrice' | 'finishing'
export type ImportRow = {
  row: number; kind: 'added' | 'changed' | 'problem'; building: string; number: string
  changes: { field: ImportField; from: string | null; to: string | null; planId?: string }[]
  errors: { field: ImportField; code: string; value: string | null; planId?: string }[]
}
export type ImportPreview = {
  token: string; added: number; changed: number; unchanged: number; problems: number; notInFile: number; released: number; ignoredColumns: string[]; restrictedColumns: ImportField[]; rows: ImportRow[]
}

export type PlanDetails = {
  version: number; fileId: string; isSvg: boolean; width: number; height: number; publishedAt: string | null; rowVersion: string
  shapes: { buildingId: string; points: { x: number; y: number }[] }[]
  borders: { zone: string; points: { x: number; y: number }[] }[]
}
export type FloorDrawingItem = { floor: number; fileId: string; isSvg: boolean; width: number; height: number; isVisible: boolean; rowVersion: string; shapes: { unitId: string; points: { x: number; y: number }[] }[] }
export type MasterplanView = { draft: PlanDetails | null; published: PlanDetails | null; earlier: { version: number; publishedAt: string }[] }

export type DeliveryStatus = 'waiting' | 'sent' | 'failed'
export const deliveryStatuses: DeliveryStatus[] = ['waiting', 'failed', 'sent']
export type OdooConnection = {
  url: string; database: string | null; login: string | null; serverVersion: string; oldProtocol: boolean; teamId: number | null; teamName: string | null; language: 'en' | 'ar'
  state: 'active' | 'blocked'; problem: string | null; nextAttemptAt: string | null; lastSentAt: string | null; keySavedAt: string
}
export type OdooOverview = { connection: OdooConnection | null; waiting: number; failed: number; sent: number }
export type Delivery = {
  id: string; status: DeliveryStatus; buyerName: string; projectName: Text; buildingCode: string | null; unitNumber: string | null; createdAt: string
  lastAttemptAt: string | null; nextAttemptAt: string | null; attempts: number; problem: string | null; problemDetail: string | null; sentAt: string | null; leadUrl: string | null
}
export type DeliveryPage = { items: Delivery[]; total: number; page: number; pageSize: number }
