import { Link } from 'react-router'
import { money } from '../../lib/format'
import { quoteStatuses } from '../quotations/types'

export type AuditEvent = {
  id: number; timestampUtc: string; actor: string; action: string; entity: string
  entityId: string; result: string; correlationId: string
  before: string | null; after: string | null; changedFields: string | null
  reason: string | null; requestId: string | null; sourceHref: string | null
}

const fields: Record<string, string> = {
  sku: 'SKU', code: 'Mã', name: 'Tên', categoryId: 'Nhóm hàng', unitId: 'Đơn vị tính',
  purchasePrice: 'Giá mua', salePrice: 'Giá bán', minimumStock: 'Tồn kho tối thiểu',
  creditLimit: 'Hạn mức tín dụng', paymentTermsDays: 'Hạn thanh toán (ngày)', isActive: 'Đang sử dụng',
  isDisabled: 'Đã khóa', permissions: 'Quyền', roles: 'Vai trò', status: 'Trạng thái', kind: 'Loại chứng từ',
  note: 'Ghi chú', expectedDate: 'Ngày dự kiến', warehouseId: 'Kho', partnerId: 'Đối tác',
  customerId: 'Khách hàng', issueDate: 'Ngày phát hành', validUntil: 'Ngày hết hiệu lực',
  grossAmount: 'Giá trị trước chiết khấu', netAmount: 'Giá trị sau chiết khấu',
  validFrom: 'Ngày bắt đầu', priority: 'Ưu tiên', customerGroupId: 'Nhóm khách hàng',
  rows: 'Mức giá', customerIds: 'Khách hàng trong nhóm',
  factor: 'Hệ số quy đổi', minimum: 'Tồn tối thiểu', maximum: 'Tồn tối đa', safety: 'Tồn an toàn',
  reorderPoint: 'Điểm đặt hàng', target: 'Tồn mục tiêu', leadDays: 'Thời gian nhập hàng',
  minimumOrderQuantity: 'Lượng đặt tối thiểu', purchaseMultiple: 'Bội số đặt hàng', preferredSupplierId: 'Nhà cung cấp ưu tiên',
}

function object(text: string | null): Record<string, unknown> {
  try { return text ? JSON.parse(text) as Record<string, unknown> : {} } catch { return {} }
}

function display(value: unknown, field: string, entity: string) {
  if (value === null || value === undefined) return 'Chưa có'
  if (typeof value === 'boolean') return value ? 'Có' : 'Không'
  if (Array.isArray(value)) return value.map(item => item && typeof item === 'object'
    ? `${item.productId ?? item.product} · Từ ${item.minimumQuantity ?? item.qty} · ${money(item.unitPrice ?? item.price)} VND${item.factor ? ' · Hệ số ' + item.factor : ''}` : String(item)).join('; ') || 'Không có'
  if (field === 'status' && entity === 'Quotation' && typeof value === 'number') return quoteStatuses[value] ?? String(value)
  if (typeof value === 'number') return ['purchasePrice', 'salePrice', 'creditLimit', 'grossAmount', 'netAmount'].includes(field)
    ? money(value) + ' VND' : value.toLocaleString('vi-VN', { maximumFractionDigits: 4 })
  return String(value)
}

export function AuditChanges({ entry }: { entry: AuditEvent }) {
  const before = object(entry.before), after = object(entry.after)
  let changed: string[] = []
  try { changed = entry.changedFields ? JSON.parse(entry.changedFields) as string[] : [] } catch { /* Legacy event. */ }
  return <div className="audit-changes">
    {changed.length ? <dl>{changed.map(field => <div key={field}>
      <dt>{fields[field] ?? field}</dt>
      <dd><span className="muted">Trước: </span>{display(before[field], field, entry.entity)}</dd>
      <dd><span className="muted">Sau: </span><strong>{display(after[field], field, entry.entity)}</strong></dd>
    </div>)}</dl> : <p className="muted">{entry.changedFields ? 'Không có trường thay đổi trong phạm vi quyền xem.' : 'Sự kiện này chỉ có thông tin thao tác, chưa có chi tiết thay đổi theo trường.'}</p>}
    {entry.reason && <p><strong>Lý do: </strong>{entry.reason}</p>}
    {entry.sourceHref && <Link className="text-link" to={entry.sourceHref}>Mở bản ghi gốc</Link>}
    <p className="muted audit-request">Yêu cầu: {entry.requestId ?? entry.correlationId}</p>
  </div>
}
