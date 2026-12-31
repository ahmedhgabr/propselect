export type Text = { en: string; ar: string }
export type UnitStatus = 'available' | 'reserved' | 'sold'
export type InquiryType = 'information' | 'callback' | 'siteVisit'

export type Building = { code: string; name: Text; totalUnits: number; availableUnits: number; priceFrom: number | null }
export type Shape = { buildingCode: string; points: { x: number; y: number }[] }
export type Masterplan = { imageUrl: string; width: number; height: number; shapes: Shape[] }

export type Photo = { smallUrl: string; largeUrl: string; width: number; height: number }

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
}

export type BuildingView = {
  code: string
  name: Text
  currency: string
  showPrices: boolean
  floors: number[]
  units: Unit[]
}

export type PaymentOption = {
  downPaymentPercent: number
  years: number
  downPayment: number
  installmentCount: number
  installment: number
}

export type UnitView = {
  unit: Unit
  buildingCode: string
  buildingName: Text
  currency: string
  showPrices: boolean
  floorPlanUrl: string | null
  updatedAt: string
  paymentOptions: PaymentOption[]
  developer: Developer
}
