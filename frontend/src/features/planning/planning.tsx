import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, ChevronLeft, ChevronRight, Search } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useBeforeUnload, useBlocker, useLocation, useParams, useSearchParams } from 'react-router'
import { ConflictNotice } from '../../components/document-workflow'
import { EmptyState, ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Profile } from '../../lib/api'
import { businessDate, calendarDate, date } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { queryClient } from '../../lib/query'
import type {
  PlanningDetail, PlanningOption, PlanningOptions, PlanningPageData, PlanningRow, PurchaseDraftInput,
  PurchaseDraftResult, RecommendationIssue, Severity, Source, StockPolicy, StockPolicyInput,
} from './types'

const route = '/hoach-dinh-ton-kho'
const endpoint = '/inventory/planning'
const plan = 'Inventory.Plan'
const pageSize = 20
const limit = 50
const severityLabels: Record<Severity, string> = { none: 'Đủ hàng', low: 'Dưới ngưỡng', critical: 'Thiếu hàng' }
const issueLabels: Record<RecommendationIssue, string> = {
  missing_policy: 'Chưa có chính sách bổ sung.',
  inactive_policy: 'Chính sách bổ sung đã tắt.',
  supplier_required: 'Cần chọn nhà cung cấp ưu tiên.',
  supplier_inactive: 'Nhà cung cấp ưu tiên đã ngừng sử dụng.',
  proposed_coverage: 'Các đơn mua đã có đủ để đáp ứng nhu cầu.',
  maximum_exceeded: 'Làm tròn theo lô sẽ vượt mức tối đa.',
  quantity_limit: 'Số lượng vượt giới hạn của đơn mua.',
}
const policyFields = [
  ['minimum', 'Tồn tối thiểu', 0], ['maximum', 'Tồn tối đa', 0],
  ['safety', 'Tồn an toàn', 0], ['reorderPoint', 'Điểm đặt hàng', 0],
  ['target', 'Tồn mục tiêu', 0], ['leadDays', 'Thời gian nhập hàng (ngày)', 0],
  ['minimumOrderQuantity', 'Số lượng đặt tối thiểu', 0.0001], ['purchaseMultiple', 'Bội số đặt hàng', 0.0001],
] as const
const sourceLabels: Record<Source['kind'], string> = {
  demand: 'Nhu cầu giao', reservation: 'Đang giữ hàng', incoming: 'Hàng đang về', proposed: 'Đơn mua đang chuẩn bị',
}
const orderStatuses = ['', 'Nháp', 'Chờ duyệt', 'Đã duyệt', 'Thực hiện một phần', 'Hoàn thành', 'Đã hủy', 'Từ chối', 'Yêu cầu sửa']

const rowKey = (row: { warehouseId: string; productId: string }) => row.warehouseId + '/' + row.productId
const isConflict = (error: unknown, code: string) => error instanceof ApiError && error.status === 409 && error.problem.code === code
const canBuy = (row: PlanningRow) => Boolean(row.policy?.version && row.recommendationQuantity > 0 && !row.recommendationIssue)

function usePlanningOptions() {
  return useQuery({ queryKey: [endpoint, 'options'], queryFn: ({ signal }) => api<PlanningOptions>(endpoint + '/options', { signal }) })
}

function RetryNotice({ error, retry }: { error: unknown; retry: () => void }) {
  if (!error) return null
  return <div className="form-stack"><ErrorNotice error={error} />
    <div><Button type="button" variant="outline" onClick={retry}>Thử tải lại</Button></div>
  </div>
}

function Options({ rows }: { rows?: PlanningOption[] }) {
  return rows?.map(row => <option key={row.id} value={row.id}>{row.name}{row.isActive ? '' : ' · Ngừng sử dụng'}</option>)
}

function FilterSelect({ label, name, all, selected, rows }: { label: string; name: string; all: string; selected: string | null; rows?: PlanningOption[] }) {
  const [value, setValue] = useState(selected ?? '')
  return <label className="field"><span className="field-label">{label}</span>
    <select name={name} value={value} onChange={event => setValue(event.target.value)}>
      <option value="">{all}</option>
      {value && !rows?.some(row => row.id === value) && <option value={value}>Lựa chọn đã lưu</option>}
      <Options rows={rows} />
    </select>
  </label>
}

function Paging({ page, size, total, disabled, onPage }: { page: number; size: number; total: number; disabled?: boolean; onPage: (page: number) => void }) {
  const count = Math.max(1, Math.ceil(total / size))
  return <div className="pagination">
    <span>{total.toLocaleString('vi-VN')} bản ghi</span><div className="flex items-center gap-2">
      <Button type="button" variant="outline" className="icon-button" aria-label="Trang trước" disabled={disabled || page <= 1}
        onClick={() => onPage(page - 1)}><ChevronLeft size={18} aria-hidden /></Button>
      <span>Trang {page} / {count}</span>
      <Button type="button" variant="outline" className="icon-button" aria-label="Trang sau" disabled={disabled || page >= count}
        onClick={() => onPage(page + 1)}><ChevronRight size={18} aria-hidden /></Button>
    </div>
  </div>
}

function PlanningFilters({ params, options, busy, minDate, onApply }: {
  params: URLSearchParams; options?: PlanningOptions; busy: boolean; minDate: string; onApply: (params: URLSearchParams) => void
}) {
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const next = new URLSearchParams()
    for (const [key, value] of new FormData(event.currentTarget)) {
      if (typeof value === 'string' && value.trim()) next.set(key, value.trim())
    }
    if (params.get('productId') && !next.get('search')) next.set('productId', params.get('productId')!)
    onApply(next)
  }
  return <form className="panel" onSubmit={submit} aria-label="Bộ lọc hoạch định">
    <fieldset className="form-stack" disabled={busy}>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <label className="field"><span className="field-label">SKU hoặc tên sản phẩm</span>
          <span className="search-box"><Search size={17} aria-hidden />
            <input name="search" type="search" maxLength={120} defaultValue={params.get('search') ?? ''} />
          </span>
        </label>
        <FilterSelect label="Kho" name="warehouseId" all="Tất cả kho" selected={params.get('warehouseId')} rows={options?.warehouses} />
        <FilterSelect label="Nhóm hàng" name="categoryId" all="Tất cả nhóm hàng" selected={params.get('categoryId')} rows={options?.categories} />
        <FilterSelect label="Nhà cung cấp ưu tiên" name="supplierId" all="Tất cả nhà cung cấp" selected={params.get('supplierId')} rows={options?.suppliers} />
        <label className="field"><span className="field-label">Dự báo đến ngày</span>
          <input name="untilDate" type="date" min={minDate}
            max={new Date(Date.parse(minDate) + 365 * 86_400_000).toISOString().slice(0, 10)}
            defaultValue={params.get('untilDate') ?? ''} aria-describedby={params.has('untilDate') ? undefined : 'planning-date-hint'} />
        </label>
        <label className="field"><span className="field-label">Mức thiếu hụt</span>
          <select name="severity" defaultValue={params.get('severity') ?? ''}>
            <option value="">Tất cả mức</option>{Object.entries(severityLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
        <label className="checkbox-row self-end"><input type="checkbox" name="onlyShortage" value="true" defaultChecked={params.get('onlyShortage') === 'true'} />
          Chỉ hiện thiếu hụt</label>
        <div className="action-row self-end"><Button type="submit">Áp dụng lọc</Button>
          {params.size > 0 && <Button type="button" variant="ghost" onClick={() => onApply(new URLSearchParams())}>Xóa lọc</Button>}
        </div>
      </div>
      {params.get('untilDate') === null && <p className="muted text-xs" id="planning-date-hint">Để trống ngày kết thúc để dự báo 30 ngày.</p>}
    </fieldset>
  </form>
}

function Period({ value }: { value: Pick<PlanningPageData, 'asOfUtc' | 'untilDate'> }) {
  return <p className="muted text-sm">Số liệu lúc <time dateTime={value.asOfUtc}>{date(value.asOfUtc)}</time>
    {' · Dự báo đến '}{calendarDate(value.untilDate)}</p>
}

function SeverityBadge({ severity }: { severity: Severity }) {
  const tone = severity === 'critical' ? 'badge-error' : severity === 'low' ? 'badge-warn' : 'badge-good'
  return <span className={'badge ' + tone}>{severityLabels[severity]}</span>
}

function Figures({ values }: { values: [string, number][] }) {
  return <dl className="grid grid-cols-2 gap-x-4 gap-y-2 sm:grid-cols-4">
    {values.map(([label, value]) => <div key={label} className="min-w-0">
      <dt className="muted text-xs">{label}</dt><dd className="font-semibold tabular-nums wrap-anywhere">{formatQuantity(value)}</dd>
    </div>)}
  </dl>
}

function Recommendation({ row }: { row: PlanningRow }) {
  return <div className="min-w-0">
    {row.recommendationQuantity > 0 ? <div>
      <p><strong>Đề xuất mua {formatQuantity(row.recommendationQuantity)}</strong> <span className="muted wrap-anywhere">{row.unitName}</span></p>
      {row.policy?.preferredSupplierName && <p className="muted text-xs wrap-anywhere">{row.policy.preferredSupplierName}</p>}
      {row.expectedReceiptDate && <p className="muted text-xs">Dự kiến về {calendarDate(row.expectedReceiptDate)}</p>}
      {row.recommendationIssue && <p className="muted text-sm">{issueLabels[row.recommendationIssue]}</p>}
    </div> : <p className="muted text-sm">{row.recommendationIssue ? issueLabels[row.recommendationIssue] : 'Chưa cần bổ sung.'}</p>}
  </div>
}

function PlanningFormula() {
  return <details className="muted max-w-[72ch] text-sm">
    <summary className="font-semibold">Cách tính tồn dự kiến và đề xuất mua</summary>
    <p className="mt-2">Tồn dự kiến = tồn khả dụng + hàng mua đã duyệt còn về trong kỳ − nhu cầu giao chưa giữ. Tồn khả dụng đã trừ hàng đang giữ, kể cả phần giữ cho đơn sau kỳ dự báo.</p>
    <p className="mt-2">Khi tồn dự kiến chạm điểm đặt hàng, hệ thống tính lượng cần mua đến tồn mục tiêu. Lượng mua đã có kế hoạch gồm đơn mua từ đề xuất đang chuẩn bị và đơn đã duyệt dự kiến về sau kỳ dự báo. Hệ thống trừ lượng này khi tính đề xuất mới, rồi đáp ứng mức đặt tối thiểu và làm tròn theo bội số đặt hàng. Nếu vượt tồn tối đa, cần xem lại chính sách.</p>
  </details>
}

type Picked = PurchaseDraftInput['items'][number] & { label: string }
type Selection = { untilDate: string; items: Picked[] }

function pick(row: PlanningRow): Picked {
  return { warehouseId: row.warehouseId, productId: row.productId, expectedPolicyVersion: row.policy!.version,
    expectedRecommendationQuantity: row.recommendationQuantity, label: row.sku + ' · ' + row.warehouseName }
}

export function PlanningPage({ profile }: { profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const filters = new URLSearchParams(params)
  filters.delete('page')
  filters.delete('pageSize')
  const listParams = new URLSearchParams(params)
  listParams.set('pageSize', String(pageSize))
  const options = usePlanningOptions()
  const query = useQuery({ queryKey: [endpoint, 'list', String(listParams)],
    queryFn: ({ signal }) => api<PlanningPageData>(endpoint + '?' + listParams, { signal }),
    placeholderData: keepPreviousData,
  })
  const [selection, setSelection] = useState<Selection>()
  const [result, setResult] = useState<PurchaseDraftResult>()
  const [refreshMessage, setRefreshMessage] = useState('')
  const requests = useRef(new Map<string, string>())
  const items = selection?.items ?? []
  const mayBuy = [plan, 'Purchasing.Create'].every(permission => profile.permissions.includes(permission))
  const mayReadPurchase = profile.permissions.includes('Purchasing.View')
  const save = useMutation({
    mutationFn: (input: PurchaseDraftInput) => api<PurchaseDraftResult>(endpoint + '/purchase-drafts', json('POST', input)),
    onSuccess: response => {
      setResult(response)
      setSelection(undefined)
      void queryClient.invalidateQueries({ queryKey: [endpoint] })
    },
  })
  const refresh = useMutation({
    mutationFn: async (current: Selection) => {
      const params = new URLSearchParams({ untilDate: current.untilDate, sourcePageSize: '1' })
      const details = await Promise.all(current.items.map(async item => {
        try {
          return await api<PlanningDetail>(endpoint + '/' + rowKey(item) + '?' + params)
        } catch (error) {
          if (error instanceof ApiError && error.status === 404 && error.problem.code === 'planning_pair_missing') return null
          throw error
        }
      }))
      return { untilDate: current.untilDate, items: details.flatMap(detail => detail && canBuy(detail.row) ? [pick(detail.row)] : []) }
    },
    onSuccess: (next, before) => {
      const removed = before.items.length - next.items.length
      setRefreshMessage(next.items.length
        ? (removed > 0 ? 'Đã bỏ ' + removed + ' dòng không còn đủ điều kiện. ' : '') + 'Kiểm tra số lượng cập nhật trước khi tạo đơn.'
        : 'Các dòng đã chọn hiện chưa cần tạo thêm đơn mua.')
      setSelection(next.items.length ? next : undefined)
      save.reset()
      void query.refetch()
    },
  })
  const stale = isConflict(save.error, 'stale_recommendation')
  const data = query.data
  const busy = save.isPending || refresh.isPending

  function applyFilters(next: URLSearchParams) {
    if (selection && next.get('untilDate') !== params.get('untilDate') && next.get('untilDate') !== selection.untilDate) {
      if (!window.confirm('Đổi kỳ dự báo và bỏ các dòng đang chọn?')) return
      setSelection(undefined)
      save.reset()
      refresh.reset()
    }
    setParams(next)
  }

  function toggle(row: PlanningRow, untilDate: string) {
    const key = rowKey(row)
    const current = items.find(item => rowKey(item) === key)
    const next = current ? items.filter(item => rowKey(item) !== key) : [...items, pick(row)]
    setResult(undefined)
    setRefreshMessage('')
    if (!next.length) { save.reset(); refresh.reset() }
    setSelection(next.length ? { untilDate: selection?.untilDate ?? untilDate, items: next } : undefined)
  }

  function submit() {
    if (!selection || busy || stale) return
    const payload = { untilDate: selection.untilDate, items: selection.items
      .map(({ warehouseId, productId, expectedPolicyVersion, expectedRecommendationQuantity }) => ({
        warehouseId, productId, expectedPolicyVersion, expectedRecommendationQuantity,
      })).sort((a, b) => rowKey(a).localeCompare(rowKey(b))) }
    const signature = JSON.stringify(payload)
    const requestId = requests.current.get(signature) ?? crypto.randomUUID()
    requests.current.set(signature, requestId)
    save.mutate({ ...payload, requestId })
  }

  return <>
    <header className="page-heading"><div><h1>Hoạch định tồn kho</h1>
      <p className="page-description">Xem lượng hàng dự kiến theo kho và chọn đề xuất để lập đơn mua nháp.</p></div></header>
    <div className="form-stack">
      <PlanningFilters key={String(filters)} params={filters} options={options.data}
        minDate={data?.businessDate ?? businessDate()} busy={busy} onApply={applyFilters} />
      <RetryNotice error={options.error} retry={() => { void options.refetch() }} />
      <RetryNotice error={query.error} retry={() => { void query.refetch() }} />
      {data && <Period value={data} />}
      {mayBuy && (selection || result || refreshMessage) && <section className="panel form-stack" aria-label="Đơn mua từ đề xuất">
        {result && <div className="notice notice-good" role="status"><div>
          <p>Đã tạo {result.orders.length} đơn mua nháp.</p>
          <ul className="mt-1 flex flex-wrap gap-x-4">{result.orders.map(order => <li key={order.id}>
            {mayReadPurchase ? <Link className="record-link" to={'/mua-hang/' + order.id}>{order.number}</Link> : order.number}
          </li>)}</ul>
        </div></div>}
        {selection && <>
          <div className="action-row justify-between"><strong>{items.length}/{limit} dòng đã chọn</strong>
            <div className="action-row">
              <Button type="button" variant="ghost" disabled={busy} onClick={() => { setSelection(undefined); save.reset(); refresh.reset(); setRefreshMessage('') }}>Bỏ chọn tất cả</Button>
              <Button type="button" disabled={busy || stale} onClick={submit}>{save.isPending ? 'Đang tạo…' : 'Tạo đơn mua nháp'}</Button>
            </div>
          </div>
          <details className="muted text-sm"><summary>Kiểm tra danh sách đã chọn</summary>
            <ul className="mt-2 space-y-1">{items.map(item => <li className="wrap-anywhere" key={rowKey(item)}>
              {item.label} · {formatQuantity(item.expectedRecommendationQuantity)}
            </li>)}</ul>
          </details>
          <p className="muted text-sm">Đơn mua được lưu ở trạng thái nháp để kiểm tra trước khi gửi duyệt.</p>
        </>}
        {refreshMessage && <p className="notice notice-good" role="status">{refreshMessage}</p>}
        <ErrorNotice error={save.error} /><ErrorNotice error={refresh.error} />
        {stale && selection && <div><Button type="button" variant="outline" disabled={busy} onClick={() => refresh.mutate(selection)}>
          {refresh.isPending ? 'Đang tính lại…' : 'Tải lại và tính lại đề xuất'}
        </Button></div>}
      </section>}
      {query.isPending ? <Loading /> : data && <div className="table-panel" aria-busy={query.isFetching}>
        {data.items.length === 0 ? <EmptyState>Không tìm thấy sản phẩm phù hợp với bộ lọc.</EmptyState> :
          <ul className="divide-y divide-[var(--line)]" aria-label="Dự báo tồn kho">
            {data.items.map(row => {
              const key = rowKey(row)
              const selected = items.some(item => rowKey(item) === key)
              return <li key={key} className="grid min-w-0 gap-3 px-4 py-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)_minmax(0,1fr)] lg:items-center">
                <div className="min-w-0">
                  <Link className="record-link wrap-anywhere" to={route + '/' + key + '?untilDate=' + data.untilDate} state={{ returnTo: route + '?' + params }}>
                    {row.sku} <span className="font-normal">{row.productName}</span>
                  </Link>
                  <p className="muted text-xs wrap-anywhere">{row.warehouseName} · {row.unitName}</p>
                </div>
                <Figures values={[
                  ['Khả dụng', row.available], ['Hàng đang về', row.incoming],
                  ['Nhu cầu chưa giữ', row.unreservedDemand], ['Tồn dự kiến', row.projected],
                ]} />
                <div className="grid min-w-0 gap-1 justify-items-start">
                  <SeverityBadge severity={row.severity} /><Recommendation row={row} />
                  {mayBuy && (selected || canBuy(row)) && <label className="checkbox-row text-sm">
                    <input type="checkbox" aria-label={'Chọn đề xuất ' + row.sku + ' tại ' + row.warehouseName}
                      checked={selected} disabled={busy || query.isPlaceholderData || (!selected && (items.length >= limit ||
                        Boolean(selection && selection.untilDate !== data.untilDate)))}
                      onChange={() => toggle(row, data.untilDate)} /> Chọn đề xuất
                  </label>}
                </div>
              </li>
            })}
          </ul>}
        <Paging page={data.pageNumber} size={data.pageSize} total={data.total} disabled={query.isPlaceholderData || busy}
          onPage={page => setParams(new URLSearchParams({ ...Object.fromEntries(filters), page: String(page) }))} />
      </div>}
      <PlanningFormula />
    </div>
  </>
}

export function PlanningDetailPage({ profile }: { profile: Profile }) {
  const { warehouseId, productId } = useParams()
  const [params] = useSearchParams()
  const key = warehouseId + '/' + productId
  const until = params.get('untilDate')
  return <PlanningDetailContent key={key + ':' + until} path={endpoint + '/' + key} until={until} profile={profile} />
}

function PlanningDetailContent({ path, until, profile }: { path: string; until: string | null; profile: Profile }) {
  const { state } = useLocation()
  const back = typeof state?.returnTo === 'string' && state.returnTo.startsWith(route + '?') ? state.returnTo : route
  const [page, setPage] = useState(1)
  const [editing, setEditing] = useState<StockPolicy | null>()
  const [saved, setSaved] = useState(false)
  const policyHeading = useRef<HTMLHeadingElement>(null)
  const params = new URLSearchParams({ sourcePage: String(page), sourcePageSize: String(pageSize) })
  if (until) params.set('untilDate', until)
  const query = useQuery({ queryKey: [endpoint, 'detail', path, String(params)],
    queryFn: ({ signal }) => api<PlanningDetail>(path + '?' + params, { signal }), placeholderData: keepPreviousData })
  const options = usePlanningOptions()
  const row = query.data?.row
  return <>
    <Link className="back-link" to={back}><ArrowLeft size={16} aria-hidden /> Quay lại hoạch định</Link>
    <RetryNotice error={query.error} retry={() => { void query.refetch() }} />
    {query.isPending ? <Loading /> : row && query.data && <>
      <header className="page-heading"><div><h1>{row.productName}</h1>
        <p className="page-description">{row.sku} · {row.warehouseName} · Đơn vị cơ sở {row.unitName}</p></div>
        <SeverityBadge severity={row.severity} /></header>
      <section className="panel form-stack" aria-labelledby="planning-forecast">
        <div><h2 id="planning-forecast">Dự báo số lượng</h2><Period value={query.data} /></div>
        <Figures values={[
          ['Tồn thực tế', row.onHand], ['Đang giữ', row.reserved], ['Khả dụng', row.available], ['Hàng đang về', row.incoming],
          ['Nhu cầu giao còn lại', row.outstandingDemand], ['Nhu cầu chưa giữ', row.unreservedDemand],
          ['Lượng mua đã có kế hoạch', row.proposed], ['Tồn dự kiến', row.projected],
        ]} />
        <Recommendation row={row} /><PlanningFormula />
      </section>
      <section className="panel section-gap form-stack" aria-labelledby="planning-policy">
        <div className="action-row justify-between"><h2 id="planning-policy" tabIndex={-1} ref={policyHeading}>Chính sách bổ sung</h2>
          {profile.permissions.includes(plan) && editing === undefined && <Button variant="outline" onClick={() => {
            setSaved(false); setEditing(row.policy)
          }}>{row.policy ? 'Sửa chính sách' : 'Thiết lập chính sách'}</Button>}
        </div>
        {saved && <p className="notice notice-good" role="status">Đã lưu chính sách bổ sung.</p>}
        {editing !== undefined ? <PolicyEditor key={editing?.version ?? 'new'} path={path} period={query.data.untilDate} initial={editing}
          unitName={row.unitName} supplierOptions={options.data?.suppliers} supplierError={options.error}
          retryOptions={() => { void options.refetch() }} onReload={setEditing} onClose={changed => {
            setEditing(undefined); setSaved(changed); policyHeading.current?.focus()
          }} /> : row.policy ? <PolicySummary policy={row.policy} /> :
          <p className="muted">Chưa thiết lập cho kho này. Định mức danh mục {formatQuantity(row.minimumStock)} {row.unitName}.</p>}
      </section>
      <section className="panel section-gap form-stack" aria-labelledby="planning-sources">
        <h2 id="planning-sources">Đơn hàng nguồn</h2>
        {query.data.sources.length === 0 ? <p className="muted">Chưa có đơn hàng nguồn cho kỳ dự báo này.</p> : <>
          <ul className="divide-y divide-[var(--line)]" aria-label="Đơn hàng nguồn">{query.data.sources.map(source => {
            const sale = source.kind === 'demand' || source.kind === 'reservation'
            const canOpen = profile.permissions.includes(sale ? 'Sales.View' : 'Purchasing.View')
            const sourceLabel = source.kind === 'proposed' && (source.status === 3 || source.status === 4)
              ? 'Đã duyệt · Ngoài kỳ dự báo' : sourceLabels[source.kind]
            return <li key={source.kind + '-' + source.orderId} className="grid gap-2 py-3 sm:grid-cols-3 sm:items-center">
              <div className="min-w-0">
                {canOpen ? <Link className="record-link" to={(sale ? '/ban-hang/' : '/mua-hang/') + source.orderId}>{source.number}</Link> : <strong>{source.number}</strong>}
                <p className="muted text-xs">{orderStatuses[source.status]}</p>
              </div>
              <div><strong>{formatQuantity(source.quantity)} {row.unitName}</strong><p className="muted text-xs">{sourceLabel}
                {source.kind === 'demand' && source.reservedQuantity > 0 ? ' · Đã giữ ' + formatQuantity(source.reservedQuantity) : ''}</p></div>
              <p className="muted text-sm">{source.expectedDate ? calendarDate(source.expectedDate) : 'Chưa hẹn ngày'}</p>
            </li>
          })}</ul>
          <Paging page={query.data.sourcePageNumber} size={query.data.sourcePageSize} total={query.data.sourceTotal}
            onPage={setPage} disabled={query.isPlaceholderData} />
        </>}
      </section>
    </>}
  </>
}

function PolicySummary({ policy }: { policy: StockPolicy }) {
  return <>
    <p className="muted">{policy.preferredSupplierName ?? 'Chưa chọn nhà cung cấp ưu tiên'} · {policy.isActive ? 'Đang áp dụng' : 'Đã tắt'}</p>
    <Figures values={policyFields.map(([field, label]) => [label, policy[field]])} />
  </>
}

function PolicyEditor({ path, period, initial, unitName, supplierOptions, supplierError, retryOptions, onReload, onClose }: {
  path: string; period: string; initial: StockPolicy | null; unitName: string; supplierOptions?: PlanningOption[]
  supplierError: unknown; retryOptions: () => void; onReload: (data: StockPolicy | null) => void; onClose: (changed: boolean) => void
}) {
  const [dirty, setDirty] = useState(false)
  const [supplier, setSupplier] = useState(initial?.preferredSupplierId ?? '')
  const focus = useRef<HTMLInputElement>(null)
  const allowed = useRef(false)
  const save = useMutation({ mutationFn: (body: StockPolicyInput) => api<StockPolicy>(path + '/policy', json('PUT', body)),
    onSuccess: () => { allowed.current = true; void queryClient.invalidateQueries({ queryKey: [endpoint] }); onClose(true) } })
  const reload = useMutation({ mutationFn: () => api<PlanningDetail>(path + '?' + new URLSearchParams({ untilDate: period, sourcePageSize: '1' })),
    onSuccess: detail => { allowed.current = true; onReload(detail.row.policy) } })
  const busy = save.isPending || reload.isPending
  const blocker = useBlocker(() => (dirty || busy) && !allowed.current)
  useEffect(() => { focus.current?.focus() }, [])
  useEffect(() => {
    if (blocker.state !== 'blocked') return
    if (!busy && window.confirm('Bỏ thay đổi chính sách chưa lưu và rời trang?')) blocker.proceed()
    else blocker.reset()
  }, [blocker, busy])
  useBeforeUnload(event => {
    if ((dirty || busy) && !allowed.current) { event.preventDefault(); event.returnValue = true }
  })

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const data = new FormData(event.currentTarget)
    const values = Object.fromEntries(policyFields.map(([field]) => [field, Number(data.get(field))])) as Pick<StockPolicyInput, typeof policyFields[number][0]>
    save.mutate({ ...values, preferredSupplierId: supplier || null, version: initial?.version ?? null, isActive: data.has('isActive') })
  }

  return <form onSubmit={submit} onChange={() => setDirty(true)} aria-label="Chính sách bổ sung tồn kho">
    <fieldset className="form-stack" disabled={busy}>
      <p className="muted text-sm max-w-[72ch]">Nhập số lượng theo {unitName}. Tồn an toàn, điểm đặt hàng, tồn mục tiêu và tồn tối đa phải theo thứ tự tăng dần hoặc bằng nhau.</p>
      <div className="form-grid">{policyFields.map(([field, label, min], index) => <label key={field} className="field">
        <span className="field-label">{label}</span>
        <input name={field} type="number" min={min} max={field === 'leadDays' ? 365 : 999999999999}
          step={field === 'leadDays' ? 1 : 0.0001} required defaultValue={initial?.[field] ?? (min > 0 ? 1 : 0)}
          ref={index === 0 ? focus : undefined} />
      </label>)}</div>
      <label className="field"><span className="field-label">Nhà cung cấp ưu tiên</span>
        <select value={supplier} onChange={event => setSupplier(event.target.value)}>
          <option value="">Chưa chọn nhà cung cấp</option>
          {supplier && !supplierOptions?.some(option => option.id === supplier && option.isActive) &&
            <option value={supplier}>{initial?.preferredSupplierName ?? 'Nhà cung cấp đã lưu'}{supplierOptions ? ' · Ngừng sử dụng' : ''}</option>}
          <Options rows={supplierOptions?.filter(option => option.isActive)} />
        </select>
      </label>
      <RetryNotice error={supplierError} retry={retryOptions} />
      <label className="checkbox-row"><input type="checkbox" name="isActive" defaultChecked={initial?.isActive ?? true} />
        Áp dụng chính sách</label>
      <ErrorNotice error={save.error} /><ErrorNotice error={reload.error} />
      {isConflict(save.error, 'stale_version') && <div className="[&>.notice]:grid"><ConflictNotice onReload={() => reload.mutate()} /></div>}
      <div className="form-actions"><Button type="button" variant="outline" onClick={() => {
        if (dirty && !window.confirm('Bỏ thay đổi chính sách chưa lưu?')) return
        allowed.current = true
        onClose(false)
      }}>Hủy</Button><Button type="submit">{save.isPending ? 'Đang lưu…' : 'Lưu chính sách'}</Button></div>
    </fieldset>
  </form>
}
