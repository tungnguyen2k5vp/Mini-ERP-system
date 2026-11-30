import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, ArrowRight } from 'lucide-react'
import { Link, useLocation, useParams, useSearchParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { EmptyState, ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, type Page, type Profile } from '../../lib/api'
import { businessDate, calendarDate, date } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { queryClient } from '../../lib/query'
import { lotTrackingPath, useLotTracking, type LotBalance, type LotTrackingStatus } from './lot-editor'

const route = '/lo-hang'
const endpoint = '/inventory/lots'
const canViewInventory = (profile: Profile) => profile.permissions.includes('Inventory.View')
const canEnable = (profile: Profile) => ['Catalog.Update', 'Inventory.Post'].every(grant => profile.permissions.includes(grant))
const expiryLabels = { expired: 'Hết hạn', expiring: 'Sắp hết hạn', valid: 'Còn hạn', undated: 'Chưa có hạn' }
const expiryStyles = { expired: 'badge-error', expiring: 'badge-warn', valid: 'badge-good', undated: 'badge-neutral' }
const kinds: Record<number, string> = {
  1: 'Nhập kho', 2: 'Xuất kho', 3: 'Chuyển kho', 4: 'Điều chỉnh', 5: 'Kiểm kê', 6: 'Đảo chứng từ',
}
type Lots = Page<LotBalance> & { businessDate: string }
type LotMovement = {
  id: number; documentId: number; documentKind: number; documentNumber: string; warehouseId: string; warehouseName: string
  quantityDelta: number; balanceAfter: number; postedAtUtc: string
}

function Expiry({ lot }: { lot: LotBalance }) {
  return <>
    {lot.expiryDate && <time className="block" dateTime={lot.expiryDate}>{calendarDate(lot.expiryDate)}</time>}
    <span className={'badge whitespace-nowrap ' + expiryStyles[lot.expiryState]}>{expiryLabels[lot.expiryState]}</span>
  </>
}

function RetryNotice({ error, retry }: { error: unknown; retry: () => void }) {
  if (!error) return null
  return <div className="form-stack"><ErrorNotice error={error} /><div>
    <Button type="button" variant="outline" onClick={retry}>Thử tải lại</Button>
  </div></div>
}

export function LotsPage({ profile }: { profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const productId = params.get('productId')
  const listParams = new URLSearchParams(params)
  if (!params.has('positiveOnly')) listParams.set('positiveOnly', 'true')
  listParams.set('pageSize', '15')
  const list = useQuery({
    queryKey: ['inventory', 'lots', String(listParams)],
    queryFn: ({ signal }) => api<Lots>(endpoint + '?' + listParams, { signal }), placeholderData: keepPreviousData,
  })
  const options = useQuery({
    queryKey: ['/inventory/planning', 'options'],
    queryFn: ({ signal }) => api<{ warehouses: { id: string; name: string; isActive: boolean }[] }>('/inventory/planning/options', { signal }),
  })
  const filterKey = new URLSearchParams(params)
  filterKey.delete('page')
  const warehouse = params.get('warehouseId') ?? ''
  const today = list.data?.businessDate ?? businessDate()
  const latest = new Date(Date.parse(today) + 365 * 86_400_000).toISOString().slice(0, 10)
  return <>
    <header className="page-heading"><div><h1>Lô hàng</h1>
      <p className="page-description">Kiểm tra tồn theo lô, hạn sử dụng và chứng từ làm thay đổi số lượng.</p></div>
    </header>
    <form key={String(filterKey)} className="panel form-stack mb-4" onSubmit={event => {
      event.preventDefault()
      const next = new URLSearchParams()
      for (const [key, value] of new FormData(event.currentTarget)) {
        if (typeof value === 'string' && value.trim()) next.set(key, value.trim())
      }
      if (!next.has('positiveOnly')) next.set('positiveOnly', 'false')
      setParams(next)
    }}>
      {productId && <input type="hidden" name="productId" value={productId} />}
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <label className="field"><span className="field-label">Mã lô hoặc sản phẩm</span>
          <input name="search" type="search" maxLength={100} placeholder="Mã lô, SKU hoặc tên" defaultValue={params.get('search') ?? ''} />
        </label>
        <label className="field"><span className="field-label">Kho</span>
          <select name="warehouseId" defaultValue={warehouse}>
            <option value="">Tất cả kho</option>
            {warehouse && !options.data?.warehouses.some(row => row.id === warehouse) && <option value={warehouse}>Kho đã chọn</option>}
            {options.data?.warehouses.map(row => <option key={row.id} value={row.id}>{row.name}{row.isActive ? '' : ' · Ngừng sử dụng'}</option>)}
          </select>
        </label>
        <label className="field"><span className="field-label">Tình trạng hạn dùng</span>
          <select name="expiryState" defaultValue={params.get('expiryState') ?? ''}>
            <option value="">Tất cả tình trạng</option>
            {Object.entries(expiryLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
        <label className="field"><span className="field-label">Cảnh báo đến ngày</span>
          <input name="untilDate" type="date" min={today} max={latest} defaultValue={params.get('untilDate') ?? ''}
            aria-describedby="lot-expiry-horizon" />
          <small className="muted" id="lot-expiry-horizon">Mốc “Sắp hết hạn”, mặc định 30 ngày.</small>
        </label>
      </div>
      <div className="action-row">
        <label className="checkbox-row"><input type="checkbox" name="positiveOnly" value="true" defaultChecked={params.get('positiveOnly') !== 'false'} /> Chỉ lô còn tồn</label>
        <Button type="submit">Áp dụng lọc</Button>
        {filterKey.size > 0 && <Button type="button" variant="ghost" onClick={() => setParams(new URLSearchParams())}>Xóa lọc</Button>}
      </div>
      <RetryNotice error={options.error} retry={() => void options.refetch()} />
    </form>
    <RetryNotice error={list.error} retry={() => void list.refetch()} />
    {list.isPending && <Loading label="Đang tải lô hàng" />}
    {list.data && <>
      <p className="muted mb-3 text-sm">Tình trạng hạn dùng tính theo ngày nghiệp vụ <time dateTime={list.data.businessDate}>{calendarDate(list.data.businessDate)}</time>.</p>
      {list.data.total === 0 ? <div className="table-panel"><EmptyState>Không tìm thấy lô phù hợp. Hãy thay đổi bộ lọc hoặc xem cả các lô đã hết tồn.</EmptyState></div> : <DataTable page={list.data}
        label="Tồn kho theo lô" onPage={page => setParams(previous => {
          const next = new URLSearchParams(previous)
          next.set('page', String(page))
          return next
        })} columns={[
          { accessorKey: 'lotCode', header: 'Lô · Sản phẩm', cell: ({ row }) => {
            const lot = row.original
            const trace = new URLSearchParams({ warehouseId: lot.warehouseId })
            return <div className="min-w-32 max-w-64 wrap-anywhere">
              <Link className="record-link" to={route + '/' + lot.lotId + '?' + trace} state={{ list: params.toString() }}>{lot.lotCode}</Link>
              <div className="muted text-xs">{profile.permissions.includes('Catalog.View') ? <Link className="record-link" to={'/san-pham/' + lot.productId}>{lot.sku}</Link> : lot.sku} · {lot.productName}</div>
            </div>
          } },
          { accessorKey: 'expiryDate', header: 'Hạn sử dụng', cell: ({ row }) => <Expiry lot={row.original} /> },
          { accessorKey: 'onHand', header: 'Tồn (đơn vị cơ sở)', cell: ({ row }) => <span className="number">{formatQuantity(row.original.onHand)}</span> },
          { accessorKey: 'warehouseName', header: 'Kho' },
          { accessorKey: 'manufactureDate', header: 'Ngày sản xuất', cell: ({ row }) => row.original.manufactureDate ? calendarDate(row.original.manufactureDate) : '—' },
        ]} />}
    </>}
  </>
}

export function LotTracePage() {
  const { lotId } = useParams()
  const { state } = useLocation()
  const [params, setParams] = useSearchParams()
  const warehouseId = params.get('warehouseId')
  const lotParams = new URLSearchParams({ lotId: lotId ?? '', pageSize: '1', positiveOnly: 'false' })
  const movementParams = new URLSearchParams({ pageSize: '15' })
  if (warehouseId) {
    lotParams.set('warehouseId', warehouseId)
    movementParams.set('warehouseId', warehouseId)
  }
  movementParams.set('page', params.get('page') ?? '1')
  const balance = useQuery({
    queryKey: ['inventory', 'lots', String(lotParams)],
    queryFn: ({ signal }) => api<Lots>(endpoint + '?' + lotParams, { signal }),
  })
  const history = useQuery({
    queryKey: ['inventory', 'lot-movements', lotId, String(movementParams)],
    queryFn: ({ signal }) => api<Page<LotMovement>>(endpoint + '/' + lotId + '/movements?' + movementParams, { signal }),
    placeholderData: keepPreviousData,
  })
  const lot = balance.data?.items[0]
  const back = new URLSearchParams(typeof state?.list === 'string' ? state.list : warehouseId ? { warehouseId } : {})
  return <>
    <Link className="back-link" to={route + (back.size ? '?' + back : '')}><ArrowLeft size={15} aria-hidden /> Danh sách lô hàng</Link>
    <header className="page-heading"><div><h1>{lot ? 'Lô ' + lot.lotCode : 'Truy vết lô hàng'}</h1>
      {lot && <p className="page-description">{lot.sku} · {lot.productName}</p>}</div></header>
    <RetryNotice error={balance.error} retry={() => void balance.refetch()} />
    {balance.isPending && <Loading label="Đang tải thông tin lô" />}
    {balance.data && !lot && <EmptyState>Không tìm thấy lô trong kho đã chọn.</EmptyState>}
    {lot && <div className="panel mb-4"><dl className="grid grid-cols-2 gap-4 sm:grid-cols-4">
      {warehouseId && <>
        <div><dt className="muted text-xs">Kho</dt><dd className="font-semibold wrap-anywhere">{lot.warehouseName}</dd></div>
        <div><dt className="muted text-xs">Tồn (đơn vị cơ sở)</dt><dd className="number font-semibold">{formatQuantity(lot.onHand)}</dd></div>
      </>}
      <div><dt className="muted text-xs">Ngày sản xuất</dt><dd>{lot.manufactureDate ? calendarDate(lot.manufactureDate) : '—'}</dd></div>
      <div><dt className="muted text-xs">Hạn sử dụng</dt><dd><Expiry lot={lot} /></dd></div>
    </dl></div>}
    <h2 className="mb-3">{warehouseId ? 'Chứng từ làm thay đổi tồn' : 'Biến động tại tất cả kho'}</h2>
    <RetryNotice error={history.error} retry={() => void history.refetch()} />
    {history.isPending && <Loading label="Đang tải biến động lô" />}
    {history.data && <DataTable page={history.data} label="Biến động lô hàng" onPage={page => setParams(previous => {
      const next = new URLSearchParams(previous)
      next.set('page', String(page))
      return next
    })} columns={[
      { accessorKey: 'documentNumber', header: 'Chứng từ', cell: ({ row }) => <>
        <Link className="record-link whitespace-nowrap" to={'/ton-kho/chung-tu/' + row.original.documentId}>{row.original.documentNumber}</Link>
        <div className="muted text-xs">{kinds[row.original.documentKind]}</div>
      </> },
      { accessorKey: 'quantityDelta', header: 'Thay đổi', cell: ({ row }) => <span className="number">{row.original.quantityDelta > 0 ? '+' : ''}{formatQuantity(row.original.quantityDelta)}</span> },
      { accessorKey: 'balanceAfter', header: 'Tồn sau', cell: ({ row }) => <span className="number">{formatQuantity(row.original.balanceAfter)}</span> },
      { accessorKey: 'warehouseName', header: 'Kho' },
      { accessorKey: 'postedAtUtc', header: 'Ghi sổ lúc', cell: ({ row }) => date(row.original.postedAtUtc) },
    ]} />}
  </>
}

export function LotTrackingPanel({ productId, profile }: { productId: string; profile: Profile }) {
  const mayEnable = canEnable(profile)
  const mayRead = canViewInventory(profile) || profile.permissions.includes('Inventory.Post')
  const tracking = useLotTracking(mayRead ? productId : '')
  const enable = useMutation({
    mutationFn: () => api<LotTrackingStatus>(lotTrackingPath(productId), { method: 'PUT' }),
    onSuccess: status => {
      queryClient.setQueryData([lotTrackingPath(productId)], status)
      void queryClient.invalidateQueries({ queryKey: ['inventory', 'lots'] })
    },
  })
  if (!mayRead) return null
  const enabled = tracking.data?.isEnabled
  return <section className="panel section-gap form-stack" id="theo-doi-lo" aria-labelledby="lot-tracking-title">
    <div className="action-row"><h2 id="lot-tracking-title">Theo dõi lô và hạn dùng</h2>
      {tracking.data && <span className={'badge ' + (enabled ? 'badge-good' : 'badge-neutral')}>{enabled ? 'Đã bật' : 'Chưa bật'}</span>}
    </div>
    <RetryNotice error={tracking.error} retry={() => void tracking.refetch()} />
    <ErrorNotice error={enable.error} />
    {tracking.isPending && <Loading label="Đang kiểm tra theo dõi lô" />}
    {enabled && <>
      {tracking.data?.enabledAtUtc && <p className="muted text-sm">Bật lúc {date(tracking.data.enabledAtUtc)}.</p>}
      {canViewInventory(profile) && <div><Button asChild variant="outline"><Link to={route + '?' + new URLSearchParams({ productId })}>
        Xem lô của sản phẩm <ArrowRight size={16} aria-hidden />
      </Link></Button></div>}
    </>}
    {tracking.data && !enabled && mayEnable && <>
      <p className="page-description">Sản phẩm phải đang sử dụng, có tồn kho và lượng đang giữ bằng 0, đồng thời không còn đơn hàng mở hoặc phiếu kho nháp.</p>
      <div><Button type="button" variant="outline" disabled={enable.isPending} onClick={() => {
        if (window.confirm('Bật theo dõi lô? Từ lần nhận hàng tiếp theo, bạn cần nhập mã lô. Khi xuất hoặc chuyển kho, hệ thống chọn lô còn hạn theo hạn dùng sớm nhất. Sau khi bật, không thể tắt.')) enable.mutate()
      }}>{enable.isPending ? 'Đang bật theo dõi lô…' : 'Bật theo dõi lô'}</Button></div>
    </>}
  </section>
}
