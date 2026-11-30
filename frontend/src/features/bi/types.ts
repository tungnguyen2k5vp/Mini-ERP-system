import type { Page } from '../../lib/api'

export const reports = {
  sales: { label: 'Bán hàng', grant: 'Sales.View' },
  purchasing: { label: 'Mua hàng', grant: 'Purchasing.View' },
  warehouse: { label: 'Kho hàng', grant: 'Inventory.View' },
} as const
export type ReportView = keyof typeof reports
export type Unit = 'vnd' | 'count' | 'percent' | 'quantity' | 'days' | 'ratio'
type ReportPeriod = { from: string; to: string; asOfUtc: string; notes: string[] }
export type BiColumn = { key: string; label: string; unit: Unit }
export type BiMetric = BiColumn & { value: number | null; definition: string; href?: string | null }
export type BiRow = { key: string; label: string; href: string | null; values: Record<string, number | null> }
export type BiReport = Page<BiRow> & ReportPeriod & { columns: BiColumn[]; metrics: BiMetric[] }
export type BiSource = { id: string; number: string; kind: string; atUtc: string; href: string | null; amount: number | null }
export type BiSources = Page<BiSource> & ReportPeriod

export const salesGroups = { time: 'Thời gian', customer: 'Khách hàng', product: 'Sản phẩm', category: 'Nhóm hàng', responsible: 'Người phụ trách' }
export const salesGrains = { day: 'Ngày', month: 'Tháng', quarter: 'Quý', year: 'Năm' }

export function reportFilters(raw: URLSearchParams, view: ReportView) {
  const result = new URLSearchParams()
  for (const key of ['from', 'to', 'warehouseId', 'partnerId', 'productId', 'categoryId', 'search']) {
    if (key === 'partnerId' && view === 'warehouse') continue
    const value = raw.get(key)?.trim()
    if (value) result.set(key, value)
  }
  if (view === 'sales') {
    const group = raw.get('group') || 'time'
    result.set('group', group)
    if (group === 'time') result.set('grain', raw.get('grain') || 'day')
  }
  return result
}
