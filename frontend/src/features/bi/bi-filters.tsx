import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { ErrorNotice } from '../../components/feedback'
import { ProductAutocomplete, type ProductChoice } from '../../components/product-autocomplete'
import { Button } from '../../components/ui/button'
import { api, type Page, type Profile } from '../../lib/api'
import { businessDate } from '../../lib/format'
import { useLookupOptions, type LookupOption } from '../catalog/listing'
import { reportFilters, salesGrains, salesGroups, type ReportView } from './types'

type Option = Pick<LookupOption, 'id' | 'name'> & { isActive?: boolean }

function Options({ rows, selected, all }: { rows?: Option[]; selected: string; all: string }) {
  return <>
    <option value="">{all}</option>
    {selected && !rows?.some(row => row.id === selected) && <option value={selected}>Lựa chọn đã lưu</option>}
    {rows?.map(row => <option key={row.id} value={row.id}>{row.name}{row.isActive === false ? ' · Ngừng sử dụng' : ''}</option>)}
  </>
}

function ReportOptions({ view, profile, applied }: { view: ReportView; profile: Profile; applied: URLSearchParams }) {
  const canSeeCatalog = profile.permissions.includes('Catalog.View')
  const kind = view === 'sales' ? 2 : 1
  const order = useQuery({
    queryKey: ['orders', 'options', kind], enabled: view !== 'warehouse',
    queryFn: ({ signal }) => api<{ partners: Option[]; warehouses: Option[] }>(
      '/orders/options?includeProducts=false&kind=' + kind, { signal }),
  })
  const warehouseId = applied.get('warehouseId') || ''
  const partnerId = applied.get('partnerId') || ''
  const categoryId = applied.get('categoryId') || ''
  const warehouses = useLookupOptions('warehouses', warehouseId || undefined, canSeeCatalog && view === 'warehouse')
  const reportWarehouses = useQuery({
    queryKey: ['/inventory/planning', 'options'], enabled: view === 'warehouse' && !canSeeCatalog,
    queryFn: ({ signal }) => api<{ warehouses: LookupOption[] }>('/inventory/planning/options', { signal }),
  })
  const options = view === 'warehouse' ? warehouses.data ?? reportWarehouses.data?.warehouses : order.data?.warehouses
  const categories = useLookupOptions('categories', categoryId || undefined, canSeeCatalog)
  const [warehouse, setWarehouse] = useState(warehouseId)
  const [partner, setPartner] = useState(partnerId)
  const [category, setCategory] = useState(categoryId)
  return <>
    <label className="field self-start"><span className="field-label">Kho</span>
      <select name="warehouseId" value={warehouse} onChange={event => setWarehouse(event.target.value)}>
        <Options rows={options} selected={warehouse} all="Tất cả kho" />
      </select>
    </label>
    {view !== 'warehouse' && <label className="field self-start"><span className="field-label">{view === 'sales' ? 'Khách hàng' : 'Nhà cung cấp'}</span>
      <select name="partnerId" value={partner} onChange={event => setPartner(event.target.value)}>
        <Options rows={order.data?.partners} selected={partner} all={view === 'sales' ? 'Tất cả khách hàng' : 'Tất cả nhà cung cấp'} />
      </select>
    </label>}
    {(canSeeCatalog || categoryId) && <label className="field self-start"><span className="field-label">Nhóm hàng</span>
      <select name="categoryId" value={category} onChange={event => setCategory(event.target.value)}>
        <Options rows={categories.data} selected={category} all="Tất cả nhóm hàng" />
      </select>
    </label>}
    {(order.error || warehouses.error || reportWarehouses.error || categories.error) && <div className="col-span-2 space-y-2 xl:col-span-4">
      <ErrorNotice error={order.error || warehouses.error || reportWarehouses.error || categories.error} />
      <Button type="button" variant="outline" onClick={() => {
        if (order.isError) void order.refetch()
        if (warehouses.isError) void warehouses.refetch()
        if (reportWarehouses.isError) void reportWarehouses.refetch()
        if (categories.isError) void categories.refetch()
      }}>Tải lại lựa chọn</Button>
    </div>}
  </>
}

function ReportProduct({ view, initial }: { view: ReportView; initial: string }) {
  const [enabled, setEnabled] = useState(Boolean(initial))
  const [product, setProduct] = useState<ProductChoice | null>(null)
  const [productId, setProductId] = useState(initial)
  const endpoint = view === 'warehouse' ? '/inventory/product-search' : '/orders/product-search?kind=' + (view === 'sales' ? 2 : 1)
  const existing = useQuery({
    queryKey: ['bi', 'product', endpoint, productId], enabled: Boolean(productId) && productId !== product?.id,
    queryFn: ({ signal }) => api<Page<ProductChoice>>(endpoint + (endpoint.includes('?') ? '&' : '?') +
      new URLSearchParams({ includedId: productId, pageSize: '1' }), { signal }),
  })
  const choice = product ?? existing.data?.items.find(row => row.id === productId)
  return <div className="field self-start">
    {enabled ? <>
      <input type="hidden" name="productId" value={productId} />
      {productId && productId !== product?.id && existing.isPending ? <p className="muted text-xs" role="status">Đang tải sản phẩm đã chọn…</p> : <>
        <label htmlFor="bi-product">Sản phẩm</label>
        <ProductAutocomplete id="bi-product" value={productId}
          initialLabel={choice ? choice.sku + ' · ' + choice.name : 'Sản phẩm đã chọn'} endpoint={endpoint} onChange={row => {
            setProduct(row)
            setProductId(row?.id ?? '')
          }} />
      </>}
      <Button type="button" variant="ghost" className="justify-self-start" onClick={() => {
        setEnabled(false)
        setProduct(null)
        setProductId('')
      }}>Bỏ lọc sản phẩm</Button>
    </> : <>
      <span className="field-label">Sản phẩm</span>
      <Button type="button" variant="outline" onClick={() => setEnabled(true)}>Chọn sản phẩm</Button>
    </>}
  </div>
}

export function BiFilters({ view, profile, applied, onApply }: {
  view: ReportView; profile: Profile; applied: URLSearchParams; onApply: (parameters: URLSearchParams) => void
}) {
  const today = businessDate()
  const end = Date.parse(applied.get('to') || today)
  const initial = new Date((Number.isFinite(end) ? end : Date.parse(today)) - 29 * 86_400_000).toISOString().slice(0, 10)
  const [from, setFrom] = useState(applied.get('from') || initial)
  const [to, setTo] = useState(applied.get('to') || today)
  const [group, setGroup] = useState(applied.get('group') || 'time')
  const searchPlaceholder = view === 'warehouse' || view === 'sales' && group === 'product' ? 'SKU hoặc tên sản phẩm'
    : view === 'purchasing' ? 'Mã hoặc tên nhà cung cấp'
      : group === 'category' ? 'Mã hoặc tên nhóm hàng' : group === 'responsible' ? 'Tên người phụ trách' : 'Mã hoặc tên khách hàng'
  return <form className="panel form-stack" aria-label="Bộ lọc phân tích" onSubmit={event => {
    event.preventDefault()
    const fields = new URLSearchParams()
    for (const [key, value] of new FormData(event.currentTarget)) {
      if (typeof value === 'string') fields.set(key, value)
    }
    onApply(reportFilters(fields, view))
  }}>
    <div className="grid min-w-0 grid-cols-2 gap-3 xl:grid-cols-4">
      <div className="col-span-2 grid grid-cols-2 gap-3">
        <label className="field self-start"><span className="field-label">Từ ngày</span>
          <input type="date" name="from" required value={from} max={to || today} onChange={event => setFrom(event.target.value)} />
        </label>
        <label className="field self-start"><span className="field-label">Đến ngày</span>
          <input type="date" name="to" required value={to} min={from} max={today} onChange={event => setTo(event.target.value)} />
        </label>
      </div>
      <ReportOptions view={view} profile={profile} applied={applied} />
      {view === 'sales' && <>
        <label className="field self-start"><span className="field-label">Nhóm theo</span>
          <select name="group" value={group} onChange={event => setGroup(event.target.value)}>
            {Object.entries(salesGroups).map(([value, label]) => <option value={value} key={value}>{label}</option>)}
          </select>
        </label>
        {group === 'time' && <label className="field self-start"><span className="field-label">Kỳ hiển thị</span>
          <select name="grain" defaultValue={applied.get('grain') || 'day'}>
            {Object.entries(salesGrains).map(([value, label]) => <option value={value} key={value}>{label}</option>)}
          </select>
        </label>}
      </>}
      {(profile.permissions.includes('Catalog.View') || applied.has('productId')) && <div className="col-span-2 xl:col-span-1">
        <ReportProduct view={view} initial={applied.get('productId') || ''} />
      </div>}
      <label className="field col-span-2 self-start xl:col-span-1"><span className="field-label">Tìm trong báo cáo</span>
        <input type="search" name="search" maxLength={view === 'sales' ? 120 : 100} defaultValue={applied.get('search') ?? ''} placeholder={searchPlaceholder} />
      </label>
    </div>
    <div className="action-row">
      <Button type="submit">Áp dụng lọc</Button>
      <Button type="button" variant="ghost" onClick={() => onApply(new URLSearchParams())}>Xóa lọc</Button>
    </div>
  </form>
}
