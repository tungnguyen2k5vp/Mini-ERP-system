export type QuoteLine = {
  productId: string; sku: string; productName: string; unitName: string; unitFactor: number
  selectedUnitId?: string | null; baseUnitId?: string | null
  enteredQuantity?: number | null; enteredUnitPrice?: number | null
  quantity: number; unitPrice: number; discountPercent: number; discountAmount: number
  grossAmount: number; lineDiscount: number; documentDiscount: number; netAmount: number
  referencePrice: number; priceListId: string | null; priceListCode: string | null; priceSource: string | null
}
export type QuoteRow = {
  id: number; number: string; customerId: string; customerName: string; status: number
  issueDate: string; validUntil: string; grossAmount: number; netAmount: number
  responsibleName: string; version: string; salesOrderId: number | null
}
export type QuoteDetail = {
  quotation: QuoteRow; warehouseId: string; deliveryAddress: string | null; paymentTermsDays: number
  note: string | null; commercialTerms: string | null; discountPercent: number; discountAmount: number
  lineDiscount: number; documentDiscount: number; lines: QuoteLine[]
  history: { action: string; atUtc: string; actorId: string | null; actorName: string | null; reason: string | null }[]
}
export const quoteStatuses = ['', 'Nháp', 'Chờ duyệt', 'Đã duyệt', 'Đã gửi khách', 'Khách chấp nhận', 'Đã tạo đơn bán', 'Từ chối', 'Yêu cầu sửa', 'Hết hạn', 'Đã hủy']
