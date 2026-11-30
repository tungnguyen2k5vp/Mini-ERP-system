import { useMutation, useQueries, useQuery } from '@tanstack/react-query'
import { Plus, Search, Trash2 } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent, type RefObject } from 'react'
import { Link, useBeforeUnload, useBlocker, useNavigate, useParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { ConflictNotice } from '../../components/document-workflow'
import { ErrorNotice, Loading } from '../../components/feedback'
import { ProductAutocomplete, type ProductChoice } from '../../components/product-autocomplete'
import { amountAtFactor, ProductUnitSelect, UnitPriceBasis, useProductUnits } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Page, type Profile } from '../../lib/api'
import { businessDate, calendarDate, money } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { queryClient } from '../../lib/query'
import { useDebouncedValue } from '../../lib/use-debounced-value'
import { useOrderOptions } from '../orders/order-options'
import type { CustomerGroupDetail, CustomerGroupInput, CustomerGroupRow, PriceListDetail, PriceListInput, PriceListRow, PriceTier } from './types'

const listRoute = '/bang-gia'
const priceLists = '/pricing/price-lists'
const groups = '/pricing/groups'
const productSearch = '/orders/product-search?kind=2'
const managePricing = 'Pricing.Manage'
const pageSize = 20
const maxTiers = 20
const maxMembers = 30

function usePricingPage<T>(endpoint: string) {
  const [text, setText] = useState('')
  const [page, setPage] = useState(1)
  const search = useDebouncedValue(text)
  const query = useQuery({
    queryKey: [endpoint, 'page', search, page],
    queryFn: ({ signal }) => api<Page<T>>(endpoint + '?' + new URLSearchParams({
      search, page: String(page), pageSize: String(pageSize),
    }), { signal }),
  })
  return { text, setText: (value: string) => { setText(value); setPage(1) }, query, setPage }
}

function SearchField({ label, text, setText }: { label: string; text: string; setText: (text: string) => void }) {
  return <label className="search-box">
    <span className="sr-only">{label}</span><Search size={17} aria-hidden />
    <input type="search" maxLength={120} placeholder={label} value={text} onChange={event => setText(event.target.value)}
      onKeyDown={event => { if (event.key === 'Enter') event.preventDefault() }} />
  </label>
}

function Status({ active }: { active: boolean }) {
  return <span className={'badge ' + (active ? 'badge-good' : 'badge-neutral')}>{active ? 'Đang bật' : 'Đã tắt'}</span>
}

function QueryError({ error, retry }: { error: unknown; retry: () => void }) {
  if (!error) return null
  return <div className="form-stack"><ErrorNotice error={error} /><div><Button type="button" variant="outline" onClick={retry}>Thử tải lại</Button></div></div>
}

function useExactGroup(id: string | null | undefined) {
  return useQuery({
    queryKey: [groups, 'name', id],
    queryFn: async ({ signal }) => (await api<Page<CustomerGroupRow>>(groups + '?includedId=' + id + '&pageSize=1', { signal })).items[0] ?? null,
    enabled: Boolean(id),
  })
}

function PriceScope({ row, customerName }: { row: PriceListRow; customerName?: string }) {
  const group = useExactGroup(row.customerGroupId)
  if (row.customerGroupId) {
    if (group.data) return 'Nhóm · ' + group.data.name + (group.data.isActive ? '' : ' · Đã tắt')
    if (group.error) return <div className="form-stack"><span>Chưa tải được tên nhóm</span>
      <div><Button type="button" variant="outline" onClick={() => { void group.refetch() }}>Tải lại nhóm</Button></div></div>
    return 'Nhóm khách hàng'
  }
  return row.customerId ? customerName ? 'Riêng · ' + customerName : 'Khách hàng riêng' : 'Áp dụng chung'
}

function PricingRules() {
  return <p className="muted max-w-[72ch]">Vào ngày áp dụng, giá riêng của khách hàng được xét trước, tiếp đến là giá nhóm rồi giá chung. Nếu có nhiều mức phù hợp, chọn ưu tiên cao hơn, số lượng tối thiểu cao hơn, ngày bắt đầu mới hơn rồi đến mã bảng giá theo thứ tự tăng dần. Khi không có mức phù hợp, dùng giá bán danh mục.</p>
}

export function PriceListsPage({ profile }: { profile: Profile }) {
  const list = usePricingPage<PriceListRow>(priceLists)
  const options = useOrderOptions(2)
  return <>
    <header className="page-heading"><div><h1>Bảng giá</h1><p className="page-description">Quản lý giá bán theo khách hàng, thời hạn và số lượng.</p></div>
      {profile.permissions.includes(managePricing) && <Button asChild><Link to={listRoute + '/moi'}><Plus size={17} aria-hidden />Tạo bảng giá</Link></Button>}
    </header>
    <div className="table-toolbar"><SearchField label="Tìm mã hoặc tên bảng giá" {...list} /></div>
    <QueryError error={list.query.error} retry={() => { void list.query.refetch() }} />
    <QueryError error={options.error} retry={() => { void options.refetch() }} />
    {list.query.isPending ? <Loading /> : list.query.data && <DataTable label="Danh sách bảng giá" page={list.query.data} onPage={list.setPage} columns={[
      { accessorKey: 'code', header: 'Mã / Tên bảng giá', cell: ({ row: { original } }) => <div className="table-identity">
        <Link className="record-link" to={listRoute + '/' + original.id}>{original.code}</Link><span>{original.name}</span>
      </div> },
      { id: 'scope', header: 'Phạm vi', cell: ({ row: { original } }) => <PriceScope row={original} customerName={options.data?.partners.find(p => p.id === original.customerId)?.name} /> },
      { accessorKey: 'validFrom', header: 'Bắt đầu', cell: ({ row }) => calendarDate(row.original.validFrom) },
      { accessorKey: 'validUntil', header: 'Kết thúc', cell: ({ row }) => row.original.validUntil ? calendarDate(row.original.validUntil) : 'Không giới hạn' },
      { accessorKey: 'priority', header: 'Ưu tiên' },
      { accessorKey: 'isActive', header: 'Trạng thái', cell: ({ row }) => <Status active={row.original.isActive} /> },
    ]} />}
    {profile.permissions.includes(managePricing) && <CustomerGroups />}
  </>
}

function useProducts(rows: PriceTier[] | undefined) {
  const ids = [...new Set(rows?.map(row => row.productId))]
  const queries = useQueries({ queries: ids.map(id => ({
    queryKey: [productSearch, id],
    queryFn: async ({ signal }: { signal: AbortSignal }) => (await api<Page<ProductChoice>>(
      productSearch + '&includedId=' + id + '&pageSize=1', { signal })).items[0] ?? null,
    staleTime: 30_000,
  })) })
  return {
    find: (id: string) => queries[ids.indexOf(id)]?.data,
    loading: queries.some(query => query.isPending),
    error: queries.find(query => query.error)?.error,
    retry: () => { queries.filter(query => query.isError).forEach(query => { void query.refetch() }) },
  }
}

function TierUnit({ tier, product }: { tier: PriceTier; product?: ProductChoice | null }) {
  const units = useProductUnits(tier.productId)
  const selected = units.data?.find(unit => unit.unitId === tier.unitId)
  const base = units.data?.find(unit => unit.isBase)
  const factor = tier.unitFactor ?? 1
  const name = selected?.name ?? (product?.unitId === tier.unitId ? product.unitName : 'Đơn vị đã lưu')
  return <>{name}
    {(factor !== 1 || base && tier.unitId !== base.unitId) &&
      <small className="muted block">1 {name} = {formatQuantity(factor)} {base?.name ?? 'đơn vị cơ sở'}</small>}
    {units.data && (!selected?.isActive || selected.factor !== factor) && <small className="muted block">Cần cập nhật quy cách để áp dụng</small>}
  </>
}

export function PriceListPage({ profile }: { profile: Profile }) {
  const { id } = useParams()
  return <PriceListContent key={id} id={id!} profile={profile} />
}

function PriceListContent({ profile, id }: { profile: Profile; id: string }) {
  const query = useQuery({ queryKey: [priceLists, 'detail', id], queryFn: ({ signal }) => api<PriceListDetail>(priceLists + '/' + id, { signal }) })
  const options = useOrderOptions(2)
  const products = useProducts(query.data?.rows)
  const [editing, setEditing] = useState<PriceListDetail>()
  if (editing) return <PriceListForm profile={profile} initial={editing} onCancel={() => setEditing(undefined)} />
  const detail = query.data
  const row = detail?.priceList
  return <>
    <Link className="back-link" to={listRoute}>Quay lại bảng giá</Link>
    <QueryError error={query.error} retry={() => { void query.refetch() }} />
    {query.isPending ? <Loading /> : row && detail && <>
      <header className="page-heading"><div><h1>{row.name}</h1><p className="page-description record-code">{row.code}</p></div>
        <div className="action-row"><Status active={row.isActive} />
          {profile.permissions.includes('System.Audit') && <Button variant="outline" asChild>
            <Link to={'/nhat-ky?entity=PriceList&search=' + row.id}>Nhật ký thay đổi</Link>
          </Button>}
          {profile.permissions.includes(managePricing) &&
          <Button variant="outline" onClick={() => setEditing(detail)}>Sửa bảng giá</Button>}</div>
      </header>
      <section className="panel"><h2>Phạm vi và hiệu lực</h2>
        {row.customerId && <QueryError error={options.error} retry={() => { void options.refetch() }} />}
        <dl className="key-values">
          <div><dt>Phạm vi</dt><dd><PriceScope row={row} customerName={options.data?.partners.find(p => p.id === row.customerId)?.name} /></dd></div>
          <div><dt>Bắt đầu</dt><dd>{calendarDate(row.validFrom)}</dd></div>
          <div><dt>Kết thúc</dt><dd>{row.validUntil ? calendarDate(row.validUntil) : 'Không giới hạn'}</dd></div>
          <div><dt>Ưu tiên</dt><dd>{row.priority}</dd></div>
        </dl>
      </section>
      <section className="panel section-gap form-stack"><h2>Mức giá theo số lượng</h2>
        <QueryError error={products.error} retry={products.retry} />
        {products.loading ? <Loading label="Đang tải tên sản phẩm" /> : <>
          <div className="table-scroll desktop-price-lines" role="region" aria-label="Các mức giá" tabIndex={0}>
          <table aria-label="Các mức giá"><thead><tr><th scope="col">Sản phẩm</th><th scope="col">Đơn vị tính</th><th scope="col">Số lượng tối thiểu</th><th scope="col">Đơn giá (VND)</th></tr></thead>
            <tbody>{detail.rows.map(tier => {
              const product = products.find(tier.productId)
              return <tr key={[tier.productId, tier.unitId, tier.minimumQuantity].join(':')}>
                <td>{product ? <div className="table-identity"><strong>{product.sku}</strong><span>{product.name}</span></div> : 'Chưa tải được sản phẩm'}</td>
                <td><TierUnit tier={tier} product={product} /></td>
                <td className="number">{money(tier.minimumQuantity)}</td><td className="number">{money(tier.unitPrice)}</td>
              </tr>
            })}</tbody>
          </table>
          </div>
          <ul className="mobile-price-lines" aria-label="Mức giá trên điện thoại">{detail.rows.map(tier => {
            const product = products.find(tier.productId)
            return <li key={[tier.productId, tier.unitId, tier.minimumQuantity].join(':')}>
              <strong>{product?.sku ?? 'Sản phẩm đã lưu'}</strong><p>{product?.name ?? 'Chưa tải được tên sản phẩm'}</p>
              <dl className="key-values">
                <div><dt>Đơn vị</dt><dd><TierUnit tier={tier} product={product} /></dd></div>
                <div><dt>Mua từ</dt><dd>{money(tier.minimumQuantity)}</dd></div>
                <div><dt>Đơn giá</dt><dd><strong>{money(tier.unitPrice)} VND</strong></dd></div>
              </dl>
            </li>
          })}</ul>
        </>}
        <PricingRules />
      </section>
    </>}
  </>
}

function useDraftGuard(busy: boolean) {
  const [dirty, setDirty] = useState(false)
  const allowed = useRef(false)
  const blocker = useBlocker(() => (dirty || busy) && !allowed.current)
  useEffect(() => {
    if (blocker.state !== 'blocked') return
    if (!busy && window.confirm('Bỏ thay đổi chưa lưu và rời trang?')) blocker.proceed()
    else blocker.reset()
  }, [blocker, busy])
  useBeforeUnload(event => {
    if ((dirty || busy) && !allowed.current) {
      event.preventDefault()
      event.returnValue = true
    }
  })
  return {
    mark: () => setDirty(true),
    allow: () => { allowed.current = true },
    canCancel: () => !dirty || window.confirm('Bỏ thay đổi chưa lưu?'),
  }
}

function identified<T extends object>(requests: RefObject<Map<string, string>>, data: T) {
  const signature = JSON.stringify(data)
  const requestId = requests.current.get(signature) ?? crypto.randomUUID()
  requests.current.set(signature, requestId)
  return { ...data, requestId }
}

function SaveFeedback({ error, reloadError, onReload }: { error: unknown; reloadError: unknown; onReload: () => void }) {
  return <><ErrorNotice error={error} /><ErrorNotice error={reloadError} />
    {error instanceof ApiError && error.status === 409 && error.problem.code === 'stale_version' &&
      <div className="[&>.notice]:grid"><ConflictNotice onReload={onReload} /></div>}
  </>
}

function HeaderFields({ prefix, initial, focusCode = false }: {
  prefix: string; initial?: { code: string; name: string; isActive: boolean }; focusCode?: boolean
}) {
  const code = useRef<HTMLInputElement>(null)
  useEffect(() => { if (focusCode) code.current?.focus() }, [focusCode])
  return <>
    <div className="form-grid">
      <div className="field"><label htmlFor={prefix + '-code'}>Mã</label><input id={prefix + '-code'} name="code" required minLength={2} maxLength={32}
        pattern={'[A-Za-z0-9_.\\-]{2,32}'} title="Từ 2 đến 32 ký tự, gồm chữ cái, số, dấu gạch ngang, gạch dưới hoặc dấu chấm"
        defaultValue={initial?.code} ref={code} /></div>
      <div className="field"><label htmlFor={prefix + '-name'}>Tên</label><input id={prefix + '-name'} name="name" required maxLength={160} defaultValue={initial?.name} /></div>
    </div>
    <label className="checkbox-row"><input name="isActive" type="checkbox" defaultChecked={initial?.isActive ?? true} />Bật áp dụng</label>
  </>
}

function headerData(data: FormData) {
  return { code: String(data.get('code')).trim().toUpperCase(), name: String(data.get('name')).trim(), isActive: data.has('isActive') }
}

type DraftTier = { key: string; productId: string; unitId: string; unitFactor: number; minimumQuantity: string; unitPrice: string; product?: ProductChoice }

function draftTier(tier?: PriceTier): DraftTier {
  return { key: crypto.randomUUID(), productId: tier?.productId ?? '', unitId: tier?.unitId ?? '',
    unitFactor: tier?.unitFactor ?? 1, minimumQuantity: String(tier?.minimumQuantity ?? 1), unitPrice: tier ? String(tier.unitPrice) : '' }
}

export function PriceListForm({ profile, initial, onCancel }: { profile: Profile; initial?: PriceListDetail; onCancel?: () => void }) {
  const [loaded, setLoaded] = useState(initial)
  const products = useProducts(loaded?.rows)
  if (!profile.permissions.includes(managePricing)) return <ErrorNotice error={new ApiError(403, { title: 'Bạn cần quyền quản lý bảng giá.' })} />
  if (products.loading) return <Loading label="Đang tải các mức giá" />
  return <PriceListEditor key={loaded?.priceList.version ?? 'new'} initial={loaded} onCancel={onCancel}
    products={products} onReload={setLoaded} />
}

function PriceListEditor({ initial, onCancel, products, onReload }: {
  initial?: PriceListDetail; onCancel?: () => void; products: ReturnType<typeof useProducts>; onReload: (detail: PriceListDetail) => void
}) {
  const navigate = useNavigate()
  const options = useOrderOptions(2)
  const current = initial?.priceList
  const [scope, setScope] = useState(current?.customerId ? 'customer' : current?.customerGroupId ? 'group' : 'general')
  const [customerId, setCustomerId] = useState(current?.customerId ?? '')
  const [groupId, setGroupId] = useState(current?.customerGroupId ?? '')
  const [validFrom, setValidFrom] = useState(current?.validFrom ?? businessDate())
  const [rows, setRows] = useState(() => initial?.rows.map(draftTier) ?? [draftTier()])
  const [validation, setValidation] = useState('')
  const requests = useRef(new Map<string, string>())
  const path = current ? priceLists + '/' + current.id : priceLists
  const save = useMutation({
    mutationFn: (body: PriceListInput & { requestId: string }) => api<PriceListDetail>(path, json(current ? 'PUT' : 'POST', body)),
    onSuccess: result => {
      draft.allow()
      queryClient.setQueryData([priceLists, 'detail', result.priceList.id], result)
      void queryClient.invalidateQueries({ queryKey: [priceLists, 'page'] })
      if (onCancel) onCancel()
      else void navigate(listRoute + '/' + result.priceList.id)
    },
  })
  const reload = useMutation({
    mutationFn: () => api<PriceListDetail>(path),
    onSuccess: detail => { queryClient.setQueryData([priceLists, 'detail', detail.priceList.id], detail); onReload(detail) },
  })
  const busy = save.isPending || reload.isPending
  const draft = useDraftGuard(busy)
  const eligible = (row: DraftTier) => {
    const product = row.product ?? products.find(row.productId)
    return product?.isActive && Boolean(row.unitId)
  }

  function changeRow(key: string, values: Partial<DraftTier>) {
    draft.mark()
    setValidation('')
    setRows(previous => previous.map(tier => tier.key === key ? { ...tier, ...values } : tier))
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const data = new FormData(event.currentTarget)
    const header = headerData(data)
    const targetCustomer = scope === 'customer' ? customerId : null
    const targetGroup = scope === 'group' ? groupId : null
    const tiers = rows.map(row => ({
      productId: row.productId, unitId: row.unitId, unitFactor: row.unitFactor, minimumQuantity: Number(row.minimumQuantity), unitPrice: Number(row.unitPrice),
    }))
    const archiving = initial && !header.isActive && current?.customerId === targetCustomer && current?.customerGroupId === targetGroup &&
      tiers.length === initial.rows.length && tiers.every(tier => initial.rows.some(saved =>
        saved.productId === tier.productId && saved.unitId === tier.unitId &&
        (saved.unitFactor ?? 1) === tier.unitFactor && saved.minimumQuantity === tier.minimumQuantity && saved.unitPrice === tier.unitPrice))
    if (!archiving && !rows.every(eligible)) {
      setValidation('Chọn sản phẩm đang sử dụng và đơn vị tính cho từng mức giá.')
      return
    }
    if (new Set(tiers.map(row => JSON.stringify([row.productId, row.unitId, row.minimumQuantity]))).size !== tiers.length) {
      setValidation('Các mức giá của cùng một sản phẩm và đơn vị phải có số lượng tối thiểu khác nhau.')
      return
    }
    tiers.sort((a, b) => a.productId.localeCompare(b.productId) || a.unitId.localeCompare(b.unitId) || a.minimumQuantity - b.minimumQuantity)
    save.mutate(identified(requests, {
      ...header, validFrom, validUntil: String(data.get('validUntil') ?? '') || null, priority: Number(data.get('priority')),
      customerId: targetCustomer, customerGroupId: targetGroup,
      rows: tiers, version: current?.version,
    }))
  }

  return <>
    <header className="page-heading"><div><h1>{current ? 'Sửa bảng giá' : 'Tạo bảng giá'}</h1>
      <p className="page-description">Đặt giá theo đơn vị tính và số lượng tối thiểu của từng sản phẩm.</p></div></header>
    <form className="panel form-stack" onSubmit={submit} onChange={() => { draft.mark(); setValidation('') }}>
      <fieldset className="form-stack" disabled={busy}>
        <HeaderFields prefix="price-list" initial={current} focusCode={Boolean(current)} />
        <div className="form-grid">
          <div className="field"><label htmlFor="price-scope">Phạm vi áp dụng</label><select id="price-scope" value={scope} onChange={event => setScope(event.target.value)}>
            <option value="general">Áp dụng chung</option><option value="customer">Khách hàng riêng</option><option value="group">Nhóm khách hàng</option>
          </select></div>
          <div className="field"><label htmlFor="price-priority">Ưu tiên</label><input id="price-priority" name="priority" type="number"
            required min={0} max={1000} step={1} defaultValue={current?.priority ?? 0} /></div>
        </div>
        {scope === 'customer' && <div className="field"><label htmlFor="price-customer">Khách hàng</label>
          <select id="price-customer" required value={customerId} onChange={event => setCustomerId(event.target.value)}>
            <option value="">Chọn khách hàng</option>
            {customerId && !options.data?.partners.some(partner => partner.id === customerId) && <option value={customerId}>Khách hàng đã lưu</option>}
            {options.data?.partners.filter(partner => partner.isActive || partner.id === customerId).map(partner =>
              <option key={partner.id} value={partner.id}>{partner.name}{partner.isActive ? '' : ' · Ngừng sử dụng'}</option>)}
          </select>
          <QueryError error={options.error} retry={() => { void options.refetch() }} />
          {options.data?.partners.some(partner => partner.id === customerId && !partner.isActive) &&
            <p className="field-error">Chọn khách hàng đang sử dụng để tiếp tục áp dụng bảng giá.</p>}
        </div>}
        {scope === 'group' && <GroupSelect id={groupId} onChange={setGroupId} />}
        <div className="form-grid">
          <div className="field"><label htmlFor="price-from">Hiệu lực từ</label><input id="price-from" name="validFrom" type="date" required
            value={validFrom} onChange={event => setValidFrom(event.target.value)} /></div>
          <div className="field"><label htmlFor="price-until">Hiệu lực đến</label><input id="price-until" name="validUntil" type="date"
            min={validFrom || undefined} defaultValue={current?.validUntil ?? ''} aria-describedby="price-period-hint" /></div>
        </div>
        <p id="price-period-hint" className="muted">Tính cả ngày bắt đầu và kết thúc. Để trống ngày kết thúc nếu áp dụng vô thời hạn.</p>
        <fieldset className="stock-lines">
          <legend>Mức giá theo số lượng</legend>
          <QueryError error={products.error} retry={products.retry} />
          {rows.map((row, index) => {
            const product = row.product ?? products.find(row.productId)
            const invalid = Boolean(row.productId) && !eligible(row)
            return <div className="stock-line" key={row.key}>
              <div className="field stock-line-product"><label htmlFor={'tier-product-' + row.key}>Sản phẩm {index + 1}</label>
                {row.productId && !product ? <>
                  <input id={'tier-product-' + row.key} readOnly value="Sản phẩm đã lưu" aria-invalid />
                  <div><Button type="button" variant="outline" onClick={() => changeRow(row.key, { productId: '', unitId: '' })}>Chọn lại sản phẩm</Button></div>
                </> : <ProductAutocomplete id={'tier-product-' + row.key} value={row.productId} endpoint={productSearch}
                  initialLabel={product ? product.sku + ' · ' + product.name : ''}
                  invalid={invalid} onChange={selected => changeRow(row.key, {
                    productId: selected?.id ?? '', unitId: selected?.unitId ?? '', unitFactor: 1, product: selected ?? undefined,
                    unitPrice: selected ? String(selected.salePrice) : row.unitPrice,
                  })} />}
                {invalid && <p className="field-error">{!product ? 'Tải lại hoặc chọn lại sản phẩm.' :
                  product.isActive ? 'Chọn đơn vị tính cho mức giá.' : 'Sản phẩm đã ngừng sử dụng. Thay hoặc bỏ mức giá để tiếp tục áp dụng.'}</p>}
              </div>
              <ProductUnitSelect id={'tier-unit-' + row.key} label={'Đơn vị dòng ' + (index + 1)} productId={row.productId} value={row.unitId} required
                historical={row.unitId ? { unitId: row.unitId, name: row.unitId === product?.unitId ? product.unitName : '', factor: row.unitFactor } : undefined}
                onChange={unit => changeRow(row.key, { unitId: unit?.unitId ?? '', unitFactor: unit?.factor ?? 1,
                  unitPrice: unit && unit.unitId !== row.unitId && product ? String(amountAtFactor(product.salePrice, 1, unit.factor)) : row.unitPrice })} />
              <div className="field"><label htmlFor={'tier-quantity-' + row.key}>Số lượng tối thiểu</label>
                <input id={'tier-quantity-' + row.key} type="number" required min=".0001" max="999999999999" step=".0001" value={row.minimumQuantity}
                  onChange={event => changeRow(row.key, { minimumQuantity: event.target.value })} /></div>
              <div className="field"><label htmlFor={'tier-price-' + row.key}>Đơn giá (VND)</label>
                <input id={'tier-price-' + row.key} type="number" required min="0" max="999999999999" step=".0001" value={row.unitPrice}
                  aria-describedby={'tier-price-basis-' + row.key} onChange={event => changeRow(row.key, { unitPrice: event.target.value })} />
                <UnitPriceBasis id={'tier-price-basis-' + row.key} productId={row.productId} unitId={row.unitId}
                  unitName={row.unitId === product?.unitId ? product.unitName : undefined} /></div>
              <Button type="button" className="icon-button" variant="ghost" aria-label={'Bỏ mức giá ' + (index + 1)} disabled={rows.length === 1}
                onClick={() => { draft.mark(); setValidation(''); setRows(previous => previous.filter(tier => tier.key !== row.key)) }}><Trash2 size={17} aria-hidden /></Button>
            </div>
          })}
          <div><Button type="button" variant="outline" disabled={rows.length >= maxTiers} onClick={() => {
            draft.mark(); setValidation(''); setRows(previous => [...previous, draftTier()])
          }}><Plus size={17} aria-hidden />Thêm mức giá</Button></div>
        </fieldset>
        <PricingRules />
        <p className="muted">Các báo giá và đơn bán đã lưu giữ nguyên giá đã ghi nhận.</p>
        {validation && <p className="field-error" role="alert">{validation}</p>}
        <SaveFeedback error={save.error} reloadError={reload.error} onReload={() => reload.mutate()} />
        <div className="form-actions"><Button type="button" variant="outline" onClick={() => {
          if (!draft.canCancel()) return
          draft.allow()
          if (onCancel) onCancel()
          else void navigate(listRoute)
        }}>Hủy</Button><Button type="submit">{save.isPending ? 'Đang lưu…' : 'Lưu bảng giá'}</Button></div>
      </fieldset>
    </form>
  </>
}

function GroupSelect({ id, onChange }: { id: string; onChange: (id: string) => void }) {
  const list = usePricingPage<CustomerGroupRow>(groups)
  const selected = useExactGroup(id)
  const page = list.query.data
  const available = page?.items.filter(group => group.isActive || group.id === id) ?? []
  return <div className="form-stack">
    <SearchField label="Tìm nhóm theo mã hoặc tên" {...list} />
    <div className="field"><label htmlFor="price-group">Nhóm khách hàng</label>
      <select id="price-group" required value={id} onChange={event => onChange(event.target.value)}>
        <option value="">Chọn nhóm khách hàng</option>
        {id && !available.some(group => group.id === id) && <option value={id}>
          {selected.data ? selected.data.code + ' · ' + selected.data.name + (selected.data.isActive ? '' : ' · Đã tắt') : 'Nhóm đã chọn'}
        </option>}
        {available.map(group => <option key={group.id} value={group.id}>{group.code} · {group.name}{group.isActive ? '' : ' · Đã tắt'}</option>)}
      </select>
      {list.query.isFetching ? <p role="status" className="muted">Đang tải nhóm…</p> : available.length === 0 && page &&
        <p className="muted">Không có nhóm đang bật trong kết quả trang này.</p>}
    </div>
    <QueryError error={list.query.error} retry={() => { void list.query.refetch() }} />
    <QueryError error={selected.error} retry={() => { void selected.refetch() }} />
    {page && page.total > page.pageSize && <div className="action-row">
      <Button type="button" variant="outline" disabled={page.pageNumber === 1} onClick={() => list.setPage(page.pageNumber - 1)}>Trang trước</Button>
      <span>Trang {page.pageNumber} / {Math.ceil(page.total / page.pageSize)}</span>
      <Button type="button" variant="outline" disabled={page.pageNumber * page.pageSize >= page.total} onClick={() => list.setPage(page.pageNumber + 1)}>Trang sau</Button>
    </div>}
  </div>
}

function CustomerGroups() {
  const list = usePricingPage<CustomerGroupRow>(groups)
  const [editor, setEditor] = useState<string | null>(null)
  const [savedName, setSavedName] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)
  const query = useQuery({
    queryKey: [groups, 'detail', editor], queryFn: ({ signal }) => api<CustomerGroupDetail>(groups + '/' + editor, { signal }),
    enabled: Boolean(editor),
  })
  return <section className="section-gap" aria-labelledby="customer-groups-heading">
    <div className="table-toolbar justify-between"><h2 id="customer-groups-heading" tabIndex={-1} ref={heading}>Nhóm khách hàng</h2>
      {editor === null && <Button variant="outline" onClick={() => { setSavedName(''); setEditor('') }}><Plus size={17} aria-hidden />Tạo nhóm khách hàng</Button>}
    </div>
    {editor === null ? <>
      {savedName && <p className="notice notice-good" role="status">Đã lưu nhóm {savedName}.</p>}
      <div className="table-toolbar"><SearchField label="Tìm mã hoặc tên nhóm" {...list} /></div>
      <QueryError error={list.query.error} retry={() => { void list.query.refetch() }} />
      {list.query.isPending ? <Loading /> : list.query.data && <DataTable label="Danh sách nhóm khách hàng" page={list.query.data} onPage={list.setPage} columns={[
        { accessorKey: 'code', header: 'Mã nhóm' },
        { accessorKey: 'name', header: 'Tên nhóm' },
        { accessorKey: 'isActive', header: 'Trạng thái', cell: ({ row }) => <Status active={row.original.isActive} /> },
        { id: 'edit', header: 'Thao tác', cell: ({ row }) => <Button type="button" variant="ghost"
          aria-label={'Sửa nhóm ' + row.original.name} onClick={() => { setSavedName(''); setEditor(row.original.id) }}>Sửa</Button> },
      ]} />}
    </> : editor === '' || query.data ? <GroupEditor key={editor} initial={editor ? query.data : undefined}
      onClose={name => { if (name) setSavedName(name); setEditor(null); heading.current?.focus() }} /> : <div className="panel form-stack">
      {query.isPending && <Loading label="Đang tải nhóm khách hàng" />}
      <QueryError error={query.error} retry={() => { void query.refetch() }} />
      <div><Button variant="outline" onClick={() => setEditor(null)}>Quay lại nhóm khách hàng</Button></div>
    </div>}
  </section>
}

function GroupEditor({ initial, onClose }: { initial?: CustomerGroupDetail; onClose: (saved?: string) => void }) {
  const [loaded, setLoaded] = useState(initial)
  return <GroupFields key={loaded?.group.version ?? 'new'} initial={loaded} onReload={setLoaded} onClose={onClose} />
}

function GroupFields({ initial, onClose, onReload }: { initial?: CustomerGroupDetail; onClose: (saved?: string) => void; onReload: (data: CustomerGroupDetail) => void }) {
  const current = initial?.group
  const customers = useOrderOptions(2)
  const [members, setMembers] = useState(initial?.customerIds ?? [])
  const [selected, setSelected] = useState('')
  const requests = useRef(new Map<string, string>())
  const path = current ? groups + '/' + current.id : groups
  const save = useMutation({
    mutationFn: (body: CustomerGroupInput & { requestId: string }) => api<CustomerGroupDetail>(path, json(current ? 'PUT' : 'POST', body)),
    onSuccess: result => {
      draft.allow()
      queryClient.setQueryData([groups, 'detail', result.group.id], result)
      queryClient.setQueryData([groups, 'name', result.group.id], result.group)
      void queryClient.invalidateQueries({ queryKey: [groups, 'page'] })
      onClose(result.group.name)
    },
  })
  const reload = useMutation({ mutationFn: () => api<CustomerGroupDetail>(path), onSuccess: onReload })
  const busy = save.isPending || reload.isPending
  const draft = useDraftGuard(busy)
  const available = customers.data?.partners.filter(partner => partner.isActive && !members.includes(partner.id))
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    save.mutate(identified(requests, {
      ...headerData(new FormData(event.currentTarget)), customerIds: [...members].sort(), version: current?.version,
    }))
  }
  return <form className="panel form-stack" onSubmit={submit} onChange={draft.mark}>
    <fieldset disabled={busy} className="form-stack">
      <h3 className="font-semibold">{current ? 'Sửa nhóm khách hàng' : 'Tạo nhóm khách hàng'}</h3>
      <HeaderFields prefix="customer-group" initial={current} focusCode />
      <div className="field"><label htmlFor="group-member">Khách hàng trong nhóm ({members.length}/{maxMembers})</label>
        <select id="group-member" value={selected} onChange={event => setSelected(event.target.value)}>
          <option value="">Chọn khách hàng để thêm</option>
          {available?.map(partner => <option key={partner.id} value={partner.id}>{partner.name}</option>)}
        </select>
      </div>
      <QueryError error={customers.error} retry={() => { void customers.refetch() }} />
      <div><Button type="button" variant="outline" disabled={!selected || members.length >= maxMembers} onClick={() => {
        draft.mark(); setMembers(previous => [...previous, selected]); setSelected('')
      }}><Plus size={17} aria-hidden />Thêm khách hàng</Button></div>
      {members.length > 0 && <ul aria-label="Thành viên nhóm" className="divide-y divide-[var(--line)]">
        {members.map(id => {
          const member = customers.data?.partners.find(partner => partner.id === id)
          const label = member?.name ?? 'Khách hàng đã lưu'
          return <li key={id} className="flex items-center justify-between gap-2 py-1">
            <span className="min-w-0 wrap-anywhere">{label}{member && !member.isActive ? ' · Ngừng sử dụng' : ''}</span>
            <Button type="button" variant="ghost" className="icon-button shrink-0" aria-label={'Bỏ ' + label} onClick={() => {
              draft.mark(); setMembers(previous => previous.filter(memberId => memberId !== id))
            }}><Trash2 size={17} aria-hidden /></Button>
          </li>
        })}
      </ul>}
      <SaveFeedback error={save.error} reloadError={reload.error} onReload={() => reload.mutate()} />
      <div className="form-actions"><Button type="button" variant="outline" onClick={() => { if (draft.canCancel()) { draft.allow(); onClose() } }}>Hủy</Button>
        <Button type="submit">{save.isPending ? 'Đang lưu…' : 'Lưu nhóm khách hàng'}</Button></div>
    </fieldset>
  </form>
}
