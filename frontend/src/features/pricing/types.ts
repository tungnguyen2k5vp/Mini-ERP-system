type PricingHeader = { code: string; name: string; isActive: boolean }

export type PriceTier = { productId: string; unitId: string; minimumQuantity: number; unitPrice: number; unitFactor?: number | null }

export type PriceListInput = PricingHeader & {
  validFrom: string
  validUntil: string | null
  priority: number
  customerId: string | null
  customerGroupId: string | null
  rows: PriceTier[]
  version?: string
}

export type PriceListRow = Omit<PriceListInput, 'rows' | 'version'> & { id: string; version: string }
export type PriceListDetail = { priceList: PriceListRow; rows: PriceTier[] }
export type CustomerGroupRow = PricingHeader & { id: string; version: string }
export type CustomerGroupDetail = { group: CustomerGroupRow; customerIds: string[] }
export type CustomerGroupInput = PricingHeader & { customerIds: string[]; version?: string }
