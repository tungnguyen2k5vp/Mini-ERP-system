import { queryOptions, useQuery } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useEffect, useId, useRef } from 'react'
import { ErrorNotice } from '../../components/feedback'
import { useProductUnits } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, type Page } from '../../lib/api'
import { businessDate, calendarDate } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'

export type LotInput = { lotCode: string; quantity: number; manufactureDate?: string | null; expiryDate?: string | null }
export type LotDraft = Omit<LotInput, 'quantity'> & { quantity: number | null }
export type LotRow = LotInput & { lotId?: string | null; warehouseId?: string | null; quantityDelta?: number | null }
export type LotBalance = Omit<LotInput, 'quantity'> & {
  lotId: string; productId: string; sku: string; productName: string; warehouseId: string; warehouseName: string
  onHand: number; expiryState: 'expired' | 'expiring' | 'valid' | 'undated'; version: string
}
export type LotTrackingStatus = { productId: string; isEnabled: boolean; enabledAtUtc: string | null }
export type LotMode = 'receipt' | 'automatic' | 'adjustment' | 'count' | 'return'

export const lotTrackingPath = (productId: string) => '/inventory/lot-tracking/' + productId

export const lotTrackingQuery = (productId: string) => queryOptions({
  queryKey: [lotTrackingPath(productId)], enabled: Boolean(productId),
  queryFn: ({ signal }) => api<LotTrackingStatus>(lotTrackingPath(productId), { signal }),
})

export const useLotTracking = (productId: string) => useQuery(lotTrackingQuery(productId))

export const stockLotMode = (kind: number): LotMode =>
  kind === 1 ? 'receipt' : kind === 4 ? 'adjustment' : kind === 5 ? 'count' : 'automatic'

const decimalUnits = (value: number) => Math.round(value * 10_000)
const sum = (lots: LotDraft[]) => lots.reduce((total, lot) => total + decimalUnits(lot.quantity ?? 0), 0)
const code = (lot: LotDraft) => lot.lotCode.trim().toUpperCase()
const lotLimit = (mode: LotMode) => mode === 'count' ? 1000 : 100

export function lotInputsMatch(lots: LotDraft[], quantity: number, mode: LotMode): lots is LotInput[] {
  if (mode === 'automatic') return lots.length === 0
  return lots.length > 0 && lots.length <= lotLimit(mode) && new Set(lots.map(code)).size === lots.length &&
    lots.every(lot => /^[A-Z0-9._/-]{1,64}$/.test(code(lot)) && lot.quantity !== null &&
      (mode === 'count' ? lot.quantity >= 0 : lot.quantity > 0) &&
      (!lot.manufactureDate || !lot.expiryDate || lot.manufactureDate <= lot.expiryDate)) &&
    sum(lots) === decimalUnits(mode === 'adjustment' ? Math.abs(quantity) : quantity)
}

const descriptions: Record<Exclude<LotMode, 'automatic'>, string> = {
  receipt: 'Nhập mã lô và các ngày ghi trên hàng nhận.',
  return: 'Dùng mã lô trên phiếu kho của đợt giao hoặc nhận thuộc đơn này.',
  adjustment: 'Nhập lượng điều chỉnh từng lô bằng số dương. Dấu của số lượng trên dòng hàng quyết định tăng hay giảm tồn.',
  count: 'Nhập số đếm thực tế cho từng lô đang có tồn. Nhập 0 nếu không còn hàng thực tế.',
}

export function LotEditor({ productId, warehouseId, mode, quantity, baseUnitName, lots, onChange }: {
  productId: string; warehouseId: string; mode: LotMode; quantity: number; baseUnitName?: string | null
  lots: LotDraft[]; onChange: (lots: LotDraft[]) => void
}) {
  const id = useId()
  const nextFocus = useRef<string | null>(null)
  useEffect(() => {
    if (nextFocus.current) document.getElementById(nextFocus.current)?.focus()
    nextFocus.current = null
  }, [lots.length])
  const tracking = useLotTracking(productId)
  const enabled = tracking.data?.isEnabled
  const units = useProductUnits(enabled && mode !== 'automatic' && !baseUnitName ? productId : '')
  const suggest = enabled && Boolean(warehouseId) && (mode === 'count' || mode === 'adjustment')
  const params = new URLSearchParams({ productId, warehouseId, positiveOnly: 'true', pageSize: '100' })
  const available = useQuery({
    queryKey: ['inventory', 'lots', 'editor', String(params), mode], enabled: suggest,
    queryFn: async ({ signal }) => {
      const first = await api<Page<LotBalance>>('/inventory/lots?' + params, { signal })
      if (mode !== 'count' || first.total > lotLimit(mode)) return first
      const rest = await Promise.all(Array.from({ length: Math.max(0, Math.ceil(first.total / first.pageSize) - 1) },
        (_, index) => api<Page<LotBalance>>('/inventory/lots?' + params + '&page=' + (index + 2), { signal })))
      return { ...first, items: [...first.items, ...rest.flatMap(page => page.items)] }
    },
  })
  if (!productId) return null
  if (tracking.isPending) return <p className="muted text-xs" role="status">Đang kiểm tra theo dõi lô…</p>
  if (tracking.error) return <div className="form-stack"><ErrorNotice error={tracking.error} />
    <div><Button type="button" variant="outline" onClick={() => void tracking.refetch()}>Kiểm tra lại theo dõi lô</Button></div>
  </div>
  if (!enabled) return null
  if (mode === 'automatic') return <p className="notice text-sm">Khi ghi sổ, hệ thống chọn lô còn hạn theo thứ tự hết hạn sớm nhất (FEFO).</p>

  const baseName = baseUnitName || units.data?.find(unit => unit.isBase)?.name
  const unit = baseName || 'đơn vị cơ sở'
  const target = Number.isFinite(quantity) ? (mode === 'adjustment' ? Math.abs(quantity) : quantity) : 0
  const assigned = sum(lots) / 10_000
  const showDates = mode === 'receipt' || (mode === 'adjustment' && quantity > 0)
  const suggestions = available.data?.items ?? []
  const missing = mode === 'count' ? suggestions.filter(lot => !lots.some(entry => code(entry) === lot.lotCode)) : []
  const tooMany = (available.data?.total ?? 0) > lotLimit(mode)
  function update(index: number, patch: Partial<LotDraft>) {
    onChange(lots.map((lot, position) => position === index ? { ...lot, ...patch } : lot))
  }

  return <fieldset className="min-w-0 space-y-3 border-t border-[var(--line)] py-3" aria-describedby={id + '-note'}>
    <legend className="m-0! pr-2 text-sm! font-semibold">{mode === 'count' ? 'Kiểm kê theo lô' : 'Phân bổ lô'}</legend>
    <p className="muted text-xs" id={id + '-note'}>{descriptions[mode]} Số lượng tính theo đơn vị cơ sở{baseName ? ' (' + baseName + ')' : ''}.</p>
    {available.error && <div className="space-y-2"><ErrorNotice error={available.error} />
      <Button type="button" variant="outline" onClick={() => void available.refetch()}>Tải lại lô còn tồn</Button>
    </div>}
    {mode === 'count' && warehouseId && <div>
      {available.isPending && <p className="muted text-xs" role="status">Đang tải lô còn tồn…</p>}
      {tooMany && <p className="notice notice-error" role="alert">Sản phẩm có hơn {lotLimit(mode)} lô còn tồn trong kho, vượt giới hạn kiểm kê trên một dòng.</p>}
      {!tooMany && missing.length > 0 && <Button type="button" variant="outline" disabled={lots.length + missing.length > lotLimit(mode)}
        onClick={() => {
          nextFocus.current = id + '-quantity-' + lots.length
          onChange([...lots, ...missing.map(lot => ({ lotCode: lot.lotCode, quantity: null }))])
        }}>
        Thêm {missing.length} lô còn tồn
      </Button>}
    </div>}
    {suggestions.length > 0 && <datalist id={id + '-codes'}>{suggestions.map(lot => <option key={lot.lotId} value={lot.lotCode}>
      {formatQuantity(lot.onHand)} {unit}{lot.expiryDate ? ' · HSD ' + calendarDate(lot.expiryDate) : ''}
    </option>)}</datalist>}
    {lots.map((lot, index) => <div key={index} className="grid min-w-0 gap-2 sm:grid-cols-2" role="group" aria-label={'Lô ' + (index + 1)}>
      <label className="field"><span className="field-label">Mã lô</span>
        <input id={id + '-code-' + index} autoComplete="off" maxLength={64} required value={lot.lotCode} list={suggestions.length ? id + '-codes' : undefined}
          pattern={String.raw`[A-Za-z0-9._\/\-]+`} onChange={event => update(index, { lotCode: event.target.value })} />
      </label>
      <label className="field"><span className="field-label">{mode === 'count' ? 'Số lượng thực đếm' : 'Số lượng lô'}</span>
        <input id={id + '-quantity-' + index} type="number" inputMode="decimal" step="0.0001" required min={mode === 'count' ? 0 : 0.0001}
          value={lot.quantity ?? ''}
          onChange={event => update(index, { quantity: event.target.value === '' ? null : event.target.valueAsNumber })} />
      </label>
      {showDates && <>
        <label className="field"><span className="field-label">Ngày sản xuất</span><input type="date" value={lot.manufactureDate ?? ''}
          max={lot.expiryDate && lot.expiryDate < businessDate() ? lot.expiryDate : businessDate()}
          onChange={event => update(index, { manufactureDate: event.target.value || null })} /></label>
        <label className="field"><span className="field-label">Hạn sử dụng</span><input type="date" value={lot.expiryDate ?? ''}
          min={lot.manufactureDate || undefined} onChange={event => update(index, { expiryDate: event.target.value || null })} /></label>
      </>}
      <div className="flex justify-end sm:col-span-2"><Button type="button" variant="ghost" aria-label={'Bỏ lô ' + (index + 1)}
        onClick={() => {
          nextFocus.current = lots.length > 1 ? id + '-code-' + Math.min(index, lots.length - 2) : id + '-add'
          onChange(lots.filter((_, position) => position !== index))
        }}><Trash2 size={15} aria-hidden /> Bỏ lô</Button></div>
    </div>)}
    <div className="action-row">
      <Button id={id + '-add'} type="button" variant="outline" disabled={lots.length >= lotLimit(mode)} onClick={() => {
        nextFocus.current = id + '-code-' + lots.length
        onChange([...lots, { lotCode: '', quantity: mode === 'count' ? null : Math.max(0, (decimalUnits(target) - sum(lots)) / 10_000) || null }])
      }}>
        <Plus size={16} aria-hidden /> Thêm lô
      </Button>
      <span className="muted text-xs tabular-nums">Đã nhập {formatQuantity(assigned)} / {formatQuantity(target)} {unit}</span>
    </div>
  </fieldset>
}
