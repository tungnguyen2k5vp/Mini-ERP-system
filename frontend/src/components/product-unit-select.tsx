import { useQuery } from '@tanstack/react-query'
import { api } from '../lib/api'
import { formatQuantity } from '../lib/labels'

export type ProductUnit = { unitId: string; name: string; factor: number; isBase: boolean; isActive: boolean; version: string | null }
export type UnitSnapshot = { unitId: string; name: string; factor: number }

export const amountAtFactor = (amount: number, from: number, to: number) => Number((amount / from * to).toFixed(4))

export function useProductUnits(productId: string) {
  return useQuery({
    queryKey: ['product-units', productId],
    queryFn: ({ signal }) => api<ProductUnit[]>('/products/' + productId + '/units', { signal }),
    enabled: Boolean(productId),
    retry: false,
  })
}

export function UnitPriceBasis({ id, productId, unitId, unitName }: {
  id: string; productId: string; unitId: string; unitName?: string
}) {
  const units = useProductUnits(unitName ? '' : productId)
  const name = unitName || units.data?.find(unit => unitId ? unit.unitId === unitId : unit.isBase)?.name
  return <small id={id} className="muted">{name ? 'VND / ' + name : ''}</small>
}

export function ProductUnitSelect({ id, label = 'Đơn vị tính', productId, value, onChange, historical, required, canRefresh = true }: {
  id: string; label?: string; productId: string; value: string; onChange: (unit: ProductUnit | undefined) => void
  historical?: UnitSnapshot; required?: boolean; canRefresh?: boolean
}) {
  const units = useProductUnits(productId)
  const base = units.data?.find(unit => unit.isBase)
  const available = units.data?.filter(unit => unit.isActive) ?? []
  const active = available.find(unit => unit.unitId === value)
  const prior = historical?.unitId === value ? historical : undefined
  const selected = prior ?? active
  const selectedName = prior?.name || units.data?.find(unit => unit.unitId === value)?.name || 'Đơn vị đã lưu'
  const staleFactor = active && prior && prior.factor !== active.factor
  const hint = units.isError ? 'Chưa tải được quy cách.' : selected && (base ? selected.unitId !== base.unitId : selected.factor !== 1) ?
    '1 ' + selectedName + ' = ' + formatQuantity(selected.factor) + ' ' + (base?.name ?? 'đơn vị cơ sở') : ''
  return <div className="field min-w-0">
    <label htmlFor={id}>{label}</label>
    <select id={id} value={value} required={required} disabled={!productId || !units.data} aria-describedby={hint ? id + '-hint' : undefined}
      onChange={event => onChange(available.find(unit => unit.unitId === event.target.value))}>
      <option value="" disabled>{!productId ? 'Chọn sản phẩm trước' : units.isError ? 'Đơn vị cơ sở' :
        !units.data ? 'Đang tải đơn vị…' : required ? 'Chọn đơn vị tính' : 'Đơn vị cơ sở của sản phẩm'}</option>
      {value && !active && <option value={value}>{selectedName}{units.data ? ' · Đã lưu' : ''}</option>}
      {available.map(unit => <option key={unit.unitId} value={unit.unitId}>
        {unit.unitId === value && prior?.name ? prior.name : unit.name}{unit.isBase ? ' · Cơ sở' : ''}{unit.unitId === value && staleFactor ? ' · Hệ số đã lưu' : ''}
      </option>)}
    </select>
    {hint && <small className="muted" id={id + '-hint'} role={units.isError ? 'status' : undefined}>{hint}</small>}
    {units.isError && <button className="text-link self-start" type="button" onClick={() => { void units.refetch() }}>Tải lại đơn vị</button>}
    {staleFactor && canRefresh && <button className="text-link self-start" type="button" onClick={() => onChange(active)}>Dùng hệ số hiện hành</button>}
  </div>
}

export function UnitQuantity({ quantity, enteredQuantity, unitName, unitFactor, baseUnitName, baseUnitId, selectedUnitId, unitId, showUnitName = true }: {
  quantity: number; enteredQuantity?: number | null; unitName?: string | null; unitFactor?: number | null; baseUnitName?: string | null
  baseUnitId?: string | null; selectedUnitId?: string | null; unitId?: string | null; showUnitName?: boolean
}) {
  return <>{formatQuantity(enteredQuantity ?? quantity)}{showUnitName && unitName ? ' ' + unitName : ''}
    {enteredQuantity != null && unitName && unitFactor != null && (unitFactor !== 1 || baseUnitId && (selectedUnitId ?? unitId) !== baseUnitId) &&
      <small className="muted block">{formatQuantity(quantity)} {baseUnitName ?? 'đơn vị cơ sở'} · 1 {unitName} = {formatQuantity(unitFactor)} {baseUnitName ?? 'đơn vị cơ sở'}</small>}
  </>
}
