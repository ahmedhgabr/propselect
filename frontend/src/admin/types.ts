import type { Building, DayPart, Finishing, InquiryType, Masterplan, NearbyPlace, PlanTerms, Room, Text } from '../api/types.ts'

export type Role = 'owner' | 'administrator' | 'projectManager' | 'salesManager' | 'viewer' | 'broker'
export type Permission = 'view' | 'manageProjects' | 'changeOffers' | 'handleInquiries' | 'manageTeam' | 'manageIntegrations' | 'managePrivacy' | 'manageBrand' | 'workAsBroker'
export type Status = 'available' | 'reserved' | 'sold' | 'notForSale'
export type InquiryStatus = 'new' | 'contacted' | 'closed'

/** Of the team. Brokers are apart. */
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
  /** The developer's own address, once it works. */
  domain: string | null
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
export type Reservation = { holderId: string; holderName: string; isYou: boolean; hasLeft: boolean; endsOn: string; note: string | null; brokerName: string | null }
export type ReservedUnit = { unitId: string; number: string; version: string; buildingId: string; buildingCode: string; projectId: string; projectName: Text; reservation: Reservation | null; waiting: number | null }
export type ReservationList = { units: ReservedUnit[]; asks: BrokerRequest[]; today: string }
/** A broker asking for a unit. */
export type BrokerRequest = { id: string; unitId: string; number: string; version: string; status: Status; buildingCode: string; projectName: Text; brokerName: string; note: string | null; createdAt: string }
export type Person = { id: string; name: string; isYou: boolean }
/** `code` is what follows "via" in its address. */
export type SourceLink = { id: string; code: string; name: string; whatsApp: string | null; isActive: boolean; requests: number; presses: number }
export type PricedPlan = { id: string; downPaymentPercent: number; years: number }
export type BuildingInventory = { id: string; projectId: string; code: string; name: Text; projectName: Text; currency: string; floors: number[]; units: UnitItem[]; unitTypes: UnitType[]; pricedPlans: PricedPlan[]; managed: ManagedFields }
/** What another source is in charge of here, and what people call it. */
export type ManagedFields = { price: boolean; status: boolean; plans: string[]; name: string | null }

export type InquiryItem = {
  id: string; type: InquiryType; status: InquiryStatus; fullName: string; phone: string; message: string | null
  language: string; projectName: Text; buildingCode: string | null; unitNumber: string | null; zone: Text | null; createdAt: string
  crmStatus: DeliveryStatus | null; crmUrl: string | null; units: { buildingCode: string; number: string }[]
  visitDay: string | null; visitTime: DayPart | null; unitStatus: Status | null
  /** The name of the link the buyer came through. */
  source: string | null
  byBroker: boolean
  ownerId: string | null; ownerName: string | null; ownerLeft: boolean; note: string | null; followUpOn: string | null; version: string
}
export type InquiryPage = { items: InquiryItem[]; total: number; page: number; pageSize: number; today: string }

export type Overview = {
  projects: { id: string; name: Text; currency: string }[]; buildings: { id: string; projectId: string; code: string; name: Text }[]; types: { id: string; name: Text }[]
  stock: StockGroup[]
  /** Empty for people who can't open requests. */
  requests: {
    /** The Sundays on which the weeks start. */
    weeks: string[]
    sources: { projectId: string; source: string | null; byBroker: boolean; weeks: number[] }[]
    mostAsked: { unitId: string; projectId: string; buildingId: string; buildingCode: string; number: string; status: Status; requests: number }[]
  } | null
}
export type StockGroup = { projectId: string; buildingId: string; unitTypeId: string; status: Status; units: number; value: number; unpriced: number }

export type Team = {
  members: { id: string; fullName: string; email: string; role: Role; importAccess: ImportAccess; inquiryAlerts: boolean; joinedAt: string; isYou: boolean }[]
  invitations: { id: string; email: string; role: Role; expiresAt: string }[]
  emailEnabled: boolean
}
export type ActivityItem = { id: string; at: string; userName: string | null; action: 'created' | 'updated' | 'deleted'; entityType: string; label: string; changes: string | null }
export type ActivityPage = { items: ActivityItem[]; hasMore: boolean }

export type ImportField = 'building' | 'number' | 'floor' | 'type' | 'area' | 'bedrooms' | 'bathrooms' | 'price' | 'status' | 'zone' | 'planPrice' | 'finishing'
export type ImportRow = {
  row: number; kind: 'added' | 'changed' | 'problem'; building: string; number: string
  changes: { field: ImportField; from: string | null; to: string | null; planId?: string }[]
  errors: { field: ImportField; code: string; value: string | null; planId?: string }[]
}
export type ImportPreview = {
  token: string; added: number; changed: number; unchanged: number; problems: number; notInFile: number; released: number; ignoredColumns: string[]; restrictedColumns: ImportField[]; rows: ImportRow[]
  /** Held back because Odoo is in charge of them. */
  managedColumns: ImportField[]
  missing: MissingItems
  /** The first units of the project that the list doesn't have. */
  notListed: string[]
}
export type MissingItems = {
  buildings: { name: string; lowestFloor: number | null; highestFloor: number | null }[]
  floors: { buildingId: string; code: string; floors: number[] }[]
  types: string[]
}
export type Heading = { text: string; key: string; field: ImportField | null; planId: string | null; sample: string | null }

export type SourceModel = { name: string; label: string }
export type SourceField = { name: string; label: string }
export type SourceValue = { value: string; label: string }
export type SourceKind = 'odoo' | 'sheet' | 'system'
export type FeedDetails = {
  /** For sheets and other systems, model is what people call them. */
  kind: SourceKind; url: string | null; model: string; filterField: string | null; filterValue: string | null; filterLabel: string | null
  matches: { field: ImportField; source: string; planId: string | null }[]; statuses: { value: string; status: Status }[]
  isConfirmed: boolean; inCharge: boolean; everyHours: number | null; nextReadAt: string | null; lastReadAt: string | null; problem: string | null
  report: { changed: number; problems: number; newUnits: number; missingCount: number; missing: string[] } | null
}
export type FeedView = { connected: boolean; feed: FeedDetails | null }

export type PricePreview = { token: string; prices: { unitId: string; buildingCode: string; number: string; planId: string | null; from: number; to: number }[]; tooLow: number }
export type PriceChangeItem = {
  id: string; buildings: Text[]; types: Text[]; floors: number[]; mainPrice: boolean; plans: string[]; percent: number | null; amount: number | null
  startsOn: string; by: string; doneAt: string | null; changed: number | null; problem: string | null
}

export type PlanDetails = {
  version: number; fileId: string; isSvg: boolean; width: number; height: number; publishedAt: string | null; rowVersion: string
  shapes: { buildingId: string; points: { x: number; y: number }[] }[]
  borders: { zone: string; points: { x: number; y: number }[] }[]
}
export type FloorDrawingItem = { floor: number; fileId: string; isSvg: boolean; width: number; height: number; isVisible: boolean; rowVersion: string; shapes: { unitId: string; points: { x: number; y: number }[] }[] }
/** What another building would get from this one's floor drawings. `byOrder` has examples of matches that the numbers don't confirm. */
export type BuildingMatch = { id: string; code: string; name: Text; marked: number; matched: number; otherType: number; replaces: number; byOrder: { from: string; to: string }[]; token: string }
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

/** Each stands alone, so any combination is possible. */
export type BrokerSwitches = { seePlan: boolean; seePrices: boolean; shareLink: boolean; askReservations: boolean; seeBuyers: boolean }
export const brokerSwitches: (keyof BrokerSwitches)[] = ['seePlan', 'seePrices', 'shareLink', 'askReservations', 'seeBuyers']
export const usualSwitches: BrokerSwitches = { seePlan: true, seePrices: true, shareLink: true, askReservations: false, seeBuyers: false }
export type BrokerItem = { id: string; fullName: string; email: string; whatsApp: string | null; projects: { projectId: string; switches: BrokerSwitches; linkWorks: boolean; requests: number; presses: number }[] }
export type BrokersView = { brokers: BrokerItem[]; invitations: { id: string; email: string; expiresAt: string; projectIds: string[] }[]; projects: { id: string; name: Text }[] }

/** What a broker gets for themselves. */
export type BrokerProject = { id: string; slug: string; name: Text; location: Text; switches: BrokerSwitches; linkCode: string | null; requests: number; presses: number; domain: string | null }
export type Website = { allowedSites: string[]; domain: string | null; domainWorks: boolean; siteHost: string; previewKey: string | null; version: string }
export type BrokerHome = {
  whatsApp: string | null; projects: BrokerProject[]
  asks: { id: string; projectName: Text; buildingCode: string; unitNumber: string; state: 'waiting' | 'reserved' | 'declined' | 'ended'; endsOn: string | null; createdAt: string }[]
}
export type BrokerUnit = {
  id: string; building: string; number: string; floor: number | null; type: number; area: number; bedrooms: number; bathrooms: number; finishing: Finishing | null
  status: Status | null; price: number | null; planPrices: (number | null)[] | null; asked: boolean
}
export type BrokerInventory = { project: BrokerProject; currency: string; masterplan: Masterplan | null; buildings: Building[]; zoneWord: Text | null; types: Text[]; plans: PlanTerms[]; units: BrokerUnit[] }
export type BrokerBuyers = { items: { id: string; type: InquiryType; fullName: string; phone: string; message: string | null; language: string; projectName: Text; buildingCode: string | null; unitNumber: string | null; createdAt: string }[]; hasMore: boolean }
