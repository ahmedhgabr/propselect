export type Text = { en: string; ar: string }
export type UnitStatus = 'available' | 'reserved' | 'sold'
export type InquiryType = 'information' | 'callback' | 'siteVisit' | 'availability'

export type Building = { code: string; name: Text; totalUnits: number; availableUnits: number; priceFrom: number | null; zone: string | null; delivery: Delivery | null }
/** The quarter in which buyers are meant to get their homes. */
export type Delivery = { year: number; quarter: number }
export type Finishing = 'coreAndShell' | 'semiFinished' | 'fullyFinished'
export type Shape = { buildingCode: string; points: { x: number; y: number }[] }
export type Masterplan = { imageUrl: string; width: number; height: number; shapes: Shape[]; borders: Border[] }
/** A zone's border that the developer adjusted. The others are drawn around their buildings. */
export type Border = { zone: string; points: { x: number; y: number }[] }

/** `takenOn` is the day of a real photo. Pictures without a kind aren't labelled yet. */
export type Photo = { smallUrl: string; largeUrl: string; width: number; height: number; kind: 'real' | 'render' | null; takenOn: string | null; note: Text | null; buildingCode: string | null }
/** A place pictures are taken from. Its point and direction are on the masterplan, if known. Photos are real, the earliest first. */
export type Spot = { name: Text; x: number | null; y: number | null; direction: number | null; photos: Photo[]; renders: Photo[] }
export type Progress = { photos: Photo[]; spots: Spot[] }

export type DayPart = 'morning' | 'afternoon' | 'evening'
/** Minutes by car. */
export type NearbyPlace = { nameEn: string; nameAr: string; minutes: number }

export type ProjectView = {
  slug: string
  name: Text
  location: Text
  currency: string
  showPrices: boolean
  inventoryUpdatedAt: string | null
  masterplan: Masterplan | null
  buildings: Building[]
  developer: Developer
  /** The sales team's number, such as +201012345678. */
  whatsApp: string | null
  description: Text | null
  photos: Photo[]
  /** What this project calls its zones, such as Zone or Phase. Empty if it has none. */
  zoneWord: Text | null
  /** The day of the latest construction photo. */
  progressAt: string | null
  hasSpots: boolean
  mapUrl: string | null
  nearby: NearbyPlace[]
  /** Whose link this is, if this broker will see the details of buyers who send a request. */
  broker: string | null
}

/** Who receives a buyer's details, and how their pages look. */
export type Developer = { name: string; policyUrl: string | null; logoUrl: string | null; color: string | null }

export type Unit = {
  number: string
  floor: number | null
  type: Text
  area: number
  bedrooms: number
  bathrooms: number
  status: UnitStatus
  price: number | null
  /** One for each plan with its own prices, in their order. Missing if there are none. */
  planPrices?: (number | null)[]
  finishing?: Finishing | null
}

/** Without its own prices, a plan is for the unit's main price. */
export type PlanTerms = { downPaymentPercent: number; years: number; installmentCount: number; ownPrices: boolean }

/** Every unit of a project, in the order of its buildings. */
export type UnitList = {
  types: Text[]
  plans: PlanTerms[]
  /** `type` is a position in `types`. */
  units: (Omit<Unit, 'type'> & { building: string; type: number })[]
}

export type BuildingView = {
  code: string
  name: Text
  zone: Text | null
  currency: string
  showPrices: boolean
  floors: number[]
  units: Unit[]
  /** Floors where buyers can pick a unit on a drawing. */
  floorDrawings: FloorDrawing[]
  delivery: Delivery | null
  photos: Photo[]
  progress: Photo[]
  plans: PlanTerms[]
}

export type FloorDrawing = { floor: number; imageUrl: string; width: number; height: number; shapes: { unitNumber: string; points: { x: number; y: number }[] }[] }

export type PaymentOption = {
  downPaymentPercent: number
  years: number
  price: number
  downPayment: number
  installmentCount: number
  installment: number
}

/** Sides in metres, if known. The area need not be their product. */
export type Room = { nameEn: string; nameAr: string; area: number; length: number | null; width: number | null }

export type UnitView = {
  unit: Unit
  buildingCode: string
  buildingName: Text
  zone: Text | null
  currency: string
  showPrices: boolean
  floorPlanUrl: string | null
  rooms: Room[]
  updatedAt: string
  paymentOptions: PaymentOption[]
  developer: Developer
  delivery: Delivery | null
  /** Of homes of this type. */
  photos: Photo[]
}
