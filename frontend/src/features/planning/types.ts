import type { Page } from '../../lib/api'

export type StockPolicyInput = {
  minimum: number
  maximum: number
  safety: number
  reorderPoint: number
  target: number
  leadDays: number
  minimumOrderQuantity: number
  purchaseMultiple: number
  preferredSupplierId: string | null
  isActive: boolean
  version: string | null
}

export type StockPolicy = StockPolicyInput & { preferredSupplierName: string | null; version: string }
export type Severity = 'none' | 'low' | 'critical'
export type RecommendationIssue = 'missing_policy' | 'inactive_policy' | 'supplier_required' | 'supplier_inactive' | 'proposed_coverage' | 'maximum_exceeded' | 'quantity_limit'

export type PlanningRow = {
  warehouseId: string
  warehouseName: string
  productId: string
  sku: string
  productName: string
  categoryId: string
  unitName: string
  onHand: number
  reserved: number
  available: number
  outstandingDemand: number
  unreservedDemand: number
  incoming: number
  proposed: number
  projected: number
  minimumStock: number
  severity: Severity
  recommendationQuantity: number
  recommendationIssue: RecommendationIssue | null
  expectedReceiptDate: string | null
  policy: StockPolicy | null
}

type PlanningPeriod = { asOfUtc: string; businessDate: string; untilDate: string }
export type PlanningPageData = Page<PlanningRow> & PlanningPeriod
export type Source = {
  orderId: number
  number: string
  kind: 'demand' | 'incoming' | 'proposed' | 'reservation'
  status: number
  quantity: number
  reservedQuantity: number
  expectedDate: string | null
}
export type PlanningDetail = PlanningPeriod & {
  row: PlanningRow
  sources: Source[]
  sourceTotal: number
  sourcePageNumber: number
  sourcePageSize: number
}

export type PlanningOption = { id: string; name: string; isActive: boolean }
export type PlanningOptions = { warehouses: PlanningOption[]; categories: PlanningOption[]; suppliers: PlanningOption[] }
export type PurchaseDraftInput = {
  requestId: string
  untilDate: string
  items: { warehouseId: string; productId: string; expectedPolicyVersion: string; expectedRecommendationQuantity: number }[]
}
export type PurchaseDraftResult = { requestId: string; orders: { id: number; number: string }[] }
