import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, ArrowRight } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router'
import { EmptyState, Loading } from '../../components/feedback'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { Button } from '../../components/ui/button'
import { api, type Page } from '../../lib/api'
import { calendarDate } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { useDebouncedValue } from '../../lib/use-debounced-value'
import { endpoint, EventsTable, Facts, filters, pageParams, Retry, route, stageLabels, Time, withPage, type MesOrderDetail } from './shared'
import type { MesEvent, MesOrder, MesProductChoice, MesQualityReport, Stage } from './types'

const productLabel = (product: MesProductChoice) => product.sku + ' · ' + product.name
const reportParams = (params: URLSearchParams) =>
  new URLSearchParams([...params].filter(([key]) => ['from', 'to', 'orderId', 'productId'].includes(key)))

export function MesQualityPage() {
  const [params, setParams] = useSearchParams()
  const { state } = useLocation()
  const base = reportParams(params)
  const report = useQuery({
    queryKey: [endpoint, 'quality', String(base)],
    queryFn: ({ signal }) => api<MesQualityReport>(endpoint + '/quality?' + base, { signal }),
  })
  const source = params.has('source')
  const reportData = report.data
  const sourceParams = pageParams(base)
  if (reportData) {
    sourceParams.set('from', reportData.from)
    sourceParams.set('to', reportData.to)
  }
  for (const [key, value] of params) {
    if (['stage', 'attempt', 'page', 'serial'].includes(key)) sourceParams.set(key, value)
  }
  const events = useQuery({
    queryKey: [endpoint, 'events', String(sourceParams)],
    queryFn: ({ signal }) => api<Page<MesEvent>>(endpoint + '/events?' + sourceParams, { signal }),
    enabled: source && Boolean(reportData),
  })
  const sourceHeading = useRef<HTMLHeadingElement>(null)
  const sourceTrigger = useRef<HTMLButtonElement>(null)
  const stageFilter = params.get('stage')
  const sourceAttempt = params.get('attempt')
  const sourceStage = stageLabels[Number(stageFilter) as Stage]
  useEffect(() => {
    if (source) sourceHeading.current?.focus()
  }, [source, reportData, stageFilter, sourceAttempt])

  function openSource(button: HTMLButtonElement, stage?: Stage, attempt?: number) {
    sourceTrigger.current = button
    const next = new URLSearchParams(base)
    next.set('source', 'true')
    if (stage) next.set('stage', String(stage))
    if (attempt) next.set('attempt', String(attempt))
    setParams(next, { state })
    if (next.toString() === params.toString()) sourceHeading.current?.focus()
  }
  return <>
    <Link className="back-link" to={route}><ArrowLeft size={15} aria-hidden /> Lệnh sản xuất</Link>
    <header className="page-heading"><div><h1>Chất lượng sản xuất</h1>
      <p className="page-description">Đối chiếu chất lượng từng công đoạn và lượng đang sản xuất tại thời điểm chốt.</p>
    </div></header>
    <QualityFilters key={String(base)} base={base} report={reportData}
      selectedProduct={state?.product?.id === base.get('productId') ? state.product : null}
      apply={(next, product) => setParams(next, { state: { product } })} />
    <Retry error={report.error} onRetry={() => void report.refetch()} />
    {report.isPending && <div className="panel"><Loading label="Đang tải báo cáo chất lượng" /></div>}
    {reportData && <div className="form-stack">
      <section aria-labelledby="mes-quality-metrics">
        <div className="action-row justify-between mb-2">
          <h2 id="mes-quality-metrics">Kết quả theo công đoạn</h2>
          <Button variant="outline" onClick={event => openSource(event.currentTarget)}>
            Xem sự kiện trong kỳ <ArrowRight size={16} aria-hidden />
          </Button>
        </div>
        <p className="muted text-sm mb-3">Kỳ báo cáo {calendarDate(reportData.from)} đến {calendarDate(reportData.to)} · Giờ Việt Nam.</p>
        <SummaryTable label="Tỷ lệ theo công đoạn" headers={['Công đoạn', 'Đạt lần đầu (FPY)', 'Đạt theo lượt', 'Lượt thử lại']}>
          {reportData.stages.map(row => <tr key={row.stage}>
            <th scope="row">{row.stageName}</th>
            <td><Rate value={row.firstPassYield} numerator={row.firstPassCount} denominator={row.firstAttemptCount}
              label={'Xem lần đầu · ' + row.stageName} open={button => openSource(button, row.stage, 1)} /></td>
            <td><Rate value={row.passRate} numerator={row.passCount} denominator={row.attemptCount}
              label={'Xem mọi lượt · ' + row.stageName} open={button => openSource(button, row.stage)} /></td>
            <td className="number">{formatQuantity(row.retestCount)}</td>
          </tr>)}
        </SummaryTable>
        <div className="muted text-sm mt-3 max-w-prose">
          <p><strong>FPY</strong> lấy số serial đạt ở lần thử đầu tiên trong lịch sử chia cho số serial có lần thử đầu tiên được ghi nhận trong kỳ.</p>
          <p className="mt-1"><strong>Đạt theo lượt</strong> lấy số lượt PASS chia cho tổng lượt PASS và FAIL ghi nhận trong kỳ. Lượt thử lại có số lần thử từ 2 trở lên.</p>
        </div>
      </section>
      {source && <section className="form-stack" aria-labelledby="mes-quality-sources">
        <div className="action-row justify-between">
          <h2 id="mes-quality-sources" ref={sourceHeading} tabIndex={-1}>Sự kiện nguồn</h2>
          <Button variant="outline" onClick={() => { setParams(base, { state }); sourceTrigger.current?.focus() }}>Đóng sự kiện nguồn</Button>
        </div>
        <p className="muted text-sm">{sourceStage ?? 'Tất cả công đoạn'} · {sourceAttempt ? 'Lần thử ' + sourceAttempt : 'Tất cả lần thử'} · Cùng kỳ, lệnh và sản phẩm với báo cáo.</p>
        <form key={params.get('serial') ?? ''} className="panel form-stack" aria-label="Bộ lọc sự kiện nguồn" onSubmit={event => {
          const serial = filters(event).get('serial')
          const next = withPage(params, 1)
          if (serial) next.set('serial', serial)
          else next.delete('serial')
          setParams(next, { state })
        }}>
          <label className="field max-w-xs"><span className="field-label">Tìm theo serial</span>
            <input name="serial" type="search" maxLength={64} defaultValue={params.get('serial') ?? ''} />
          </label>
          <div><Button variant="outline" type="submit">Lọc sự kiện</Button></div>
        </form>
        <Retry error={events.error} onRetry={() => void events.refetch()} />
        {events.isPending && <div className="panel"><Loading label="Đang tải sự kiện nguồn" /></div>}
        {events.data && <EventsTable events={events.data} label="Sự kiện chất lượng"
          onPage={page => setParams(withPage(params, page), { state })} />}
      </section>}
      <section aria-labelledby="mes-quality-wip">
        <h2 id="mes-quality-wip" className="mb-2">Đang sản xuất (WIP)</h2>
        <div className="panel mb-3">
          <Facts>
            <div><dt>Thời điểm chốt (giờ Việt Nam)</dt><dd><Time value={reportData.asOfUtc} /></dd></div>
            <div><dt>Serial đã phát hành</dt><dd>{formatQuantity(reportData.releasedSerials)}</dd></div>
            <div><dt>Đã đóng gói</dt><dd>{formatQuantity(reportData.completedSerials)}</dd></div>
            <div><dt>Serial WIP</dt><dd>{formatQuantity(reportData.wipSerials)}</dd></div>
          </Facts>
        </div>
        <SummaryTable label="WIP theo công đoạn" headers={['Công đoạn', 'Đang chờ', 'Trong đó chờ làm lại']}>
          {reportData.wip.map(row => <tr key={row.stage}>
            <th scope="row">{row.stageName}</th><td className="number">{formatQuantity(row.waitingCount)}</td>
            <td className="number">{formatQuantity(row.failedCount)}</td>
          </tr>)}
        </SummaryTable>
        <p className="muted text-sm mt-3 max-w-prose">WIP đếm serial thuộc lệnh đã phát hành, còn hiệu lực và chưa đóng gói đạt tại mốc chốt. Hệ thống tính từ lịch sử ghi nhận đến mốc chốt.</p>
      </section>
      <section aria-labelledby="mes-quality-attempts">
        <h2 id="mes-quality-attempts" className="mb-2">Phân bố lần thử</h2>
        {reportData.attempts.length === 0 ?
          <div className="table-panel"><EmptyState>Chưa có lượt thử trong kỳ đã chọn.</EmptyState></div> :
          <SummaryTable label="Lần thử theo công đoạn" headers={['Công đoạn', 'Lần thử', 'PASS', 'FAIL', 'Tỷ lệ đạt']}>
            {reportData.attempts.map(row => <tr key={row.stage + '/' + row.attempt}>
              <th scope="row">{row.stageName}</th><td className="number">{row.attempt}</td>
              <td className="number">{formatQuantity(row.passCount)}</td><td className="number">{formatQuantity(row.failCount)}</td>
              <td><Rate value={row.passRate} numerator={row.passCount} denominator={row.total}
                label={`Xem lần ${row.attempt} · ${row.stageName}`} open={button => openSource(button, row.stage, row.attempt)} /></td>
            </tr>)}
          </SummaryTable>}
      </section>
    </div>}
  </>
}

function QualityFilters({ base, report, selectedProduct, apply }: {
  base: URLSearchParams; report?: MesQualityReport; selectedProduct: MesProductChoice | null
  apply: (params: URLSearchParams, product: MesProductChoice | null) => void
}) {
  const [product, setProduct] = useState<MesProductChoice | null>(selectedProduct)
  const [productId, setProductId] = useState(base.get('productId') ?? '')
  const [search, setSearch] = useState('')
  const keyword = useDebouncedValue(search.trim(), 350)
  const [orderId, setOrderId] = useState(base.get('orderId') ?? '')
  const orders = useQuery({
    queryKey: [endpoint, 'quality-order-search', keyword],
    queryFn: ({ signal }) => api<Page<MesOrder>>(endpoint + '/orders?' + new URLSearchParams({ search: keyword, pageSize: '20' }), { signal }),
    enabled: Boolean(keyword),
  })
  const selected = useQuery({
    queryKey: [endpoint, 'quality-order', orderId],
    queryFn: ({ signal }) => api<MesOrderDetail>(endpoint + '/orders/' + encodeURIComponent(orderId) + '?pageSize=1', { signal }),
    enabled: Boolean(orderId) && !orders.data?.items.some(order => String(order.id) === orderId),
  })
  const choices = keyword === search.trim() ? orders.data?.items ?? [] : []
  const matchingOrder = choices.find(option => String(option.id) === orderId) ?? selected.data?.order

  return <form aria-label="Bộ lọc chất lượng" className="panel form-stack mb-4" onSubmit={event => {
    const next = filters(event)
    if (productId) next.set('productId', productId)
    apply(next, product)
  }}>
    <div className="grid gap-3 sm:grid-cols-2">
      <label className="field"><span className="field-label">Từ ngày</span>
        <input name="from" type="date" defaultValue={base.get('from') ?? report?.from ?? ''} />
      </label>
      <label className="field"><span className="field-label">Đến ngày</span>
        <input name="to" type="date" defaultValue={base.get('to') ?? report?.to ?? ''} />
      </label>
      <label className="field"><span className="field-label">Tìm mã lệnh</span>
        <input type="search" maxLength={120} value={search} onChange={event => setSearch(event.target.value)}
          placeholder="Nhập mã để tìm lệnh" aria-describedby="mes-order-search-status" />
      </label>
      <label className="field"><span className="field-label">Lệnh sản xuất</span>
        <select name="orderId" value={orderId} onChange={event => setOrderId(event.target.value)}>
          <option value="">Tất cả lệnh</option>
          {orderId && !choices.some(order => String(order.id) === orderId) &&
            <option value={orderId}>{matchingOrder?.number ?? 'Lệnh đã chọn (' + orderId + ')'}</option>}
          {choices.map(order => <option key={order.id} value={order.id}>{order.number} · {order.sku}</option>)}
        </select>
      </label>
      <span id="mes-order-search-status" role="status" className="muted text-sm sm:col-span-2 empty:hidden">
        {search.trim() && (search.trim() !== keyword || orders.isPending ? 'Đang tìm lệnh…' : orders.data?.total === 0 ?
          'Không có lệnh khớp với từ khóa.' : (orders.data?.total ?? 0) > 20 ? 'Có hơn 20 kết quả. Nhập thêm ký tự để thu hẹp.' : '')}
      </span>
      <div className="field"><label htmlFor="mes-quality-product">Sản phẩm (tùy chọn)</label>
        <ProductAutocomplete<MesProductChoice> id="mes-quality-product" endpoint={endpoint + '/products?includeInactive=true'} required={false}
          value={productId} initialLabel={product ? productLabel(product) : 'Sản phẩm đã chọn'}
          onChange={value => { setProduct(value); setProductId(value?.id ?? '') }} />
      </div>
    </div>
    <Retry error={keyword && orders.error} onRetry={() => void orders.refetch()} />
    <Retry error={orderId && selected.error} onRetry={() => void selected.refetch()} />
    <div className="action-row">
      <Button type="submit">Áp dụng lọc</Button>
      {base.size > 0 && <Button type="button" variant="ghost" onClick={() => apply(new URLSearchParams(), null)}>Xóa lọc</Button>}
    </div>
  </form>
}

function SummaryTable({ label, headers, children }: { label: string; headers: string[]; children: ReactNode }) {
  return <div className="table-panel">
    <div className="table-scroll" role="region" aria-label={label} tabIndex={0}>
      <table className="mes-quality-table" aria-label={label}>
        <thead><tr>{headers.map(header => <th key={header} scope="col">{header}</th>)}</tr></thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  </div>
}

function Rate({ value, numerator, denominator, label, open }: {
  value: number | null; numerator: number; denominator: number; label: string; open: (button: HTMLButtonElement) => void
}) {
  if (value === null) return <span className="mes-metric-count">Chưa có lượt</span>
  const percent = formatQuantity(value) + '%'
  return <>
    <button type="button" className="record-link number" aria-label={label + ' · ' + percent} onClick={event => open(event.currentTarget)}>{percent}</button>
    <span className="mes-metric-count number">{formatQuantity(numerator)} / {formatQuantity(denominator)}</span>
  </>
}
