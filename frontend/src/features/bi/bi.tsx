import { useMutation, useQuery } from '@tanstack/react-query'
import { Download, X } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { EmptyState, ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, download, type Profile } from '../../lib/api'
import { calendarDate, date } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { BiFilters } from './bi-filters'
import { reportFilters, reports, type BiMetric, type BiReport, type BiRow, type BiSources, type ReportView, type Unit } from './types'

const root = '/reports/bi/'
const units: Partial<Record<Unit, string>> = { vnd: ' VND', days: ' ngày', percent: '%', ratio: '×' }
const sourceKinds: Record<string, string> = {
  purchaseOrder: 'Đơn mua', purchaseReceipt: 'Nhận hàng', purchaseReceiptReversal: 'Đảo nhận hàng',
  purchaseReturn: 'Trả hàng mua', purchaseReturnReversal: 'Đảo trả hàng mua', purchaseCredit: 'Giảm công nợ mua',
  purchaseInvoice: 'Hóa đơn mua nội bộ', supplierPayment: 'Chi nhà cung cấp', supplierPaymentReversal: 'Đảo chi nhà cung cấp',
  payablePriorInvoice: 'Hóa đơn mua kỳ trước', payablePriorCredit: 'Giảm công nợ mua kỳ trước',
  supplierPriorPayment: 'Chi nhà cung cấp kỳ trước', supplierPriorPaymentReversal: 'Đảo chi nhà cung cấp kỳ trước',
  stockReceipt: 'Nhập kho', stockIssue: 'Xuất kho', stockTransfer: 'Chuyển kho', stockAdjustment: 'Điều chỉnh',
  stockCount: 'Kiểm kê', stockReversal: 'Đảo chứng từ kho', salesCredit: 'Giảm công nợ bán', salesInvoice: 'Hóa đơn bán nội bộ',
}
const reportDescriptions: Record<ReportView, string> = {
  sales: 'Theo dõi kết quả bán hàng và kiểm tra chứng từ trong từng nhóm.',
  purchasing: 'Đối chiếu đơn mua, tiến độ giao và kết quả theo nhà cung cấp.',
  warehouse: 'Kiểm tra tồn cuối kỳ, mức tồn và biến động theo kho, sản phẩm.',
}
const detailLinks = [
  { label: 'Nhập xuất tồn', to: '/bao-cao', grant: 'Reports.View' },
  { label: 'Đối soát tồn hiện tại', to: '/bao-cao?view=reconciliation', grant: 'Inventory.View' },
  { label: 'Lô và hạn dùng', to: '/lo-hang', grant: 'Inventory.View' },
  { label: 'Công nợ', to: '/tai-chinh', grant: 'Finance.View' },
]
const sourceTriggerId = (key: string) => 'bi-source-trigger-' + encodeURIComponent(key)

function valueText(value: number | null | undefined, unit: Unit) {
  return value == null ? 'Chưa đủ dữ liệu' : formatQuantity(value) + (units[unit] ?? '')
}

function Retry({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  return error ? <div className="form-stack"><ErrorNotice error={error} /><div>
    <Button type="button" variant="outline" onClick={onRetry}>Thử tải lại</Button>
  </div></div> : null
}

function Period({ report }: { report: Pick<BiReport, 'from' | 'to' | 'asOfUtc' | 'notes'> }) {
  return <div className="space-y-1">
    <p className="muted text-sm">Kỳ báo cáo <time dateTime={report.from}>{calendarDate(report.from)}</time> – <time dateTime={report.to}>{calendarDate(report.to)}</time>
      {' · Dữ liệu đến '}<time dateTime={report.asOfUtc}>{date(report.asOfUtc)}</time></p>
    {report.notes.length > 0 && <details className="muted max-w-[76ch] text-sm">
      <summary className="font-semibold">Cách đọc số liệu</summary>
      <ul className="mt-2 list-disc space-y-1 pl-5">{report.notes.map(note => <li key={note}>{note}</li>)}</ul>
    </details>}
  </div>
}

function Metrics({ values }: { values: BiMetric[] }) {
  if (!values.length) return null
  return <section className="panel" aria-labelledby="bi-metrics">
    <h2 id="bi-metrics" className="mb-3">Chỉ số trong kỳ</h2>
    <dl className="grid grid-cols-2 gap-x-4 gap-y-3 md:grid-cols-3 xl:grid-cols-4">
      {values.map(metric => <div key={metric.key} className="min-w-0 border-t border-[var(--line)] pt-3">
        <dt className="muted text-sm">{metric.label}</dt>
        <dd className="mt-1">
          <p className={'font-semibold tabular-nums ' + (metric.value == null ? 'muted text-sm' : 'text-lg')}>
            {metric.href ? <Link className="record-link" to={metric.href}>{valueText(metric.value, metric.unit)}</Link> : valueText(metric.value, metric.unit)}
          </p>
        </dd>
      </div>)}
    </dl>
    <details className="muted mt-4 text-sm">
      <summary className="font-semibold">Định nghĩa các chỉ số</summary>
      <dl className="mt-3 max-w-[76ch] space-y-2">
        {values.map(metric => <div key={metric.key}><dt className="font-semibold">{metric.label}</dt><dd>{metric.definition}</dd></div>)}
      </dl>
    </details>
  </section>
}

function SourcePanel({ sourceKey, row, filters, view, scopeKey, page, onPage, close }: {
  sourceKey: string; row?: BiRow; filters: URLSearchParams; view: ReportView; scopeKey: string; page: string
  onPage: (page: number) => void; close: () => void
}) {
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => { heading.current?.focus() }, [sourceKey])
  const parameters = new URLSearchParams(filters)
  parameters.set('key', sourceKey)
  parameters.set('page', page)
  parameters.set('pageSize', '15')
  const query = useQuery({
    queryKey: ['bi', scopeKey, view, 'sources', String(parameters)],
    queryFn: ({ signal }) => api<BiSources>(root + view + '/sources?' + parameters, { signal }),
  })
  const data = query.data
  return <section className="panel form-stack print-hide" aria-labelledby="bi-sources" id="bi-source-panel">
    <div className="flex items-start justify-between gap-3">
      <div className="min-w-0">
        <h2 id="bi-sources" tabIndex={-1} ref={heading}>Chứng từ nguồn</h2>
        {row && <p className="muted mt-1 text-sm wrap-anywhere">{row.label}</p>}
      </div>
      <Button type="button" variant="ghost" onClick={close}><X size={16} aria-hidden /> Đóng nguồn</Button>
    </div>
    {row?.href && <div><Link className="record-link" to={row.href}>Mở hồ sơ liên quan</Link></div>}
    <Retry error={query.error} onRetry={() => void query.refetch()} />
    {query.isPending && <Loading label="Đang tải chứng từ nguồn" />}
    {data && <>
      <Period report={data} />
      {data.total === 0 ? <EmptyState>Không có chứng từ nguồn trong kỳ này.</EmptyState> : <DataTable page={data}
        label="Chứng từ nguồn phân tích" onPage={onPage} columns={[
          { accessorKey: 'number', header: 'Chứng từ', cell: ({ row }) => <div className="min-w-64 max-w-96 wrap-anywhere">
            {row.original.href ? <Link className="record-link" to={row.original.href}>{row.original.number}</Link> : row.original.number}
          </div> },
          { accessorKey: 'kind', header: 'Loại chứng từ', cell: ({ row }) => sourceKinds[row.original.kind] ?? row.original.kind },
          { accessorKey: 'atUtc', header: 'Thời điểm', cell: ({ row }) => date(row.original.atUtc) },
          ...(data.items.some(item => item.amount !== null) ? [{ accessorKey: 'amount', header: 'Giá trị (VND)', cell: ({ getValue }: { getValue: () => unknown }) => {
            const amount = getValue()
            return <span className="number">{typeof amount === 'number' ? formatQuantity(amount) : '—'}</span>
          } }] : []),
        ]} />}
    </>}
  </section>
}

function SavedFilters({ profileId, view, applied, onApply }: { profileId: string; view: ReportView; applied: URLSearchParams;
  onApply: (parameters: URLSearchParams) => void }) {
  const key = 'minierp.bi.filters.' + profileId + '.' + view
  const [saved, setSaved] = useState(() => {
    try { return localStorage.getItem(key) } catch { return null }
  })
  const [message, setMessage] = useState('')
  function save(parameters: string | null) {
    try {
      if (parameters === null) localStorage.removeItem(key)
      else localStorage.setItem(key, parameters)
      setSaved(parameters)
      setMessage(parameters === null ? 'Đã xóa bộ lọc đã lưu.' : 'Đã lưu bộ lọc đang áp dụng trên thiết bị này.')
    } catch {
      setMessage('Không thể dùng bộ nhớ trình duyệt để lưu bộ lọc.')
    }
  }
  return <div className="action-row">
    <Button type="button" variant="ghost" onClick={() => save(String(applied))}>Lưu bộ lọc đang dùng</Button>
    {saved !== null && <>
      <Button type="button" variant="ghost" onClick={() => {
        onApply(reportFilters(new URLSearchParams(saved), view))
        setMessage('Đã áp dụng bộ lọc đã lưu.')
      }}>Dùng bộ lọc đã lưu</Button>
      <Button type="button" variant="ghost" onClick={() => save(null)}>Xóa bộ lọc đã lưu</Button>
    </>}
    {message && <p className="muted text-xs" role="status">{message}</p>}
  </div>
}

function ReportBody({ view, profile }: { view: ReportView; profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const [formRevision, setFormRevision] = useState(0)
  const applied = reportFilters(params, view)
  const listParams = new URLSearchParams(applied)
  listParams.set('page', params.get('page') || '1')
  listParams.set('pageSize', '15')
  const sourceKey = params.get('key')
  const restoreKey = useRef<string | null>(null)
  const results = useRef<HTMLDivElement>(null)
  const scopeKey = profile.id + ':' + [...profile.permissions].sort().join(',')
  const query = useQuery({
    queryKey: ['bi', scopeKey, view, String(listParams)],
    queryFn: ({ signal }) => api<BiReport>(root + view + '?' + listParams, { signal }),
  })
  const report = query.data
  useEffect(() => {
    if (sourceKey || !restoreKey.current || !report) return
    const target = document.getElementById(sourceTriggerId(restoreKey.current)) ?? results.current
    target?.focus()
    restoreKey.current = null
  }, [sourceKey, report])
  const reportScope = new URLSearchParams(applied)
  if (report) {
    reportScope.set('from', report.from)
    reportScope.set('to', report.to)
  }
  const workbook = useMutation({
    mutationFn: (parameters: string) => download(root + view + '/workbook?' + parameters, 'minierp-phan-tich-' + view + '.xlsx'),
  })
  function rowLabel(row: BiRow) {
    return view === 'sales' && applied.get('group') === 'time' && applied.get('grain') === 'day' &&
      /^\d{4}-\d{2}-\d{2}$/.test(row.label) ? calendarDate(row.label) : row.label
  }
  const sourceRow = report?.items.find(row => row.key === sourceKey)
  function apply(parameters: URLSearchParams) {
    const next = new URLSearchParams(parameters)
    next.set('view', view)
    setParams(next)
    setFormRevision(value => value + 1)
    workbook.reset()
  }
  function pageTo(key: string, page: number) {
    const next = new URLSearchParams(params)
    next.set(key, String(page))
    setParams(next)
  }
  function openSource(key: string) {
    const next = new URLSearchParams(params)
    next.set('key', key)
    next.delete('sourcePage')
    setParams(next)
  }
  return <div className="form-stack">
    <p className="page-description">{reportDescriptions[view]}</p>
    <BiFilters key={String(applied) + formRevision} view={view} profile={profile} applied={applied} onApply={apply} />
    <div className="flex flex-wrap items-center justify-between gap-2">
      <SavedFilters key={profile.id + view} profileId={profile.id} view={view} applied={reportScope} onApply={apply} />
      <Button type="button" variant="outline" disabled={!report || query.isError || workbook.isPending}
        onClick={() => workbook.mutate(String(reportScope))}><Download size={16} aria-hidden /> {workbook.isPending ? 'Đang xuất Excel…' : 'Xuất Excel'}</Button>
    </div>
    <ErrorNotice error={workbook.error} />
    <Retry error={query.error} onRetry={() => void query.refetch()} />
    {query.isPending && <Loading label="Đang tải báo cáo" />}
    {report && <>
      <Period report={report} />
      <Metrics values={report.metrics} />
      {sourceKey && <SourcePanel sourceKey={sourceKey} row={sourceRow ? { ...sourceRow, label: rowLabel(sourceRow) } : undefined} filters={reportScope}
        view={view} scopeKey={scopeKey} page={params.get('sourcePage') || '1'} onPage={page => pageTo('sourcePage', page)} close={() => {
          restoreKey.current = sourceKey
          const next = new URLSearchParams(params)
          next.delete('key')
          next.delete('sourcePage')
          setParams(next)
        }} />}
      <div ref={results} tabIndex={-1} className="min-w-0" key="bi-results">
      {report.total === 0 ? <div className="table-panel"><EmptyState>Không có dòng số liệu trong kỳ hoặc bộ lọc đã chọn.</EmptyState></div> : <DataTable
        page={report} label={'Phân tích ' + reports[view].label.toLowerCase()} onPage={next => pageTo('page', next)} hiddenColumns columns={[
          { accessorKey: 'label', header: 'Nhóm kết quả', enableHiding: false, cell: ({ row }) => <Button type="button" variant="ghost"
            id={sourceTriggerId(row.original.key)}
            className="record-link! h-auto! min-h-9! min-w-56 max-w-96 justify-start! px-0! whitespace-normal! text-left! wrap-anywhere"
            aria-label={'Xem nguồn ' + rowLabel(row.original)} aria-controls={row.original.key === sourceKey ? 'bi-source-panel' : undefined}
            aria-expanded={row.original.key === sourceKey} onClick={() => openSource(row.original.key)}>{rowLabel(row.original)}</Button> },
          ...report.columns.map(column => ({ id: column.key, header: column.label, accessorFn: (row: BiRow) => row.values[column.key],
            cell: ({ getValue }: { getValue: () => unknown }) => {
              const value = getValue()
              return <span className="number">{valueText(typeof value === 'number' ? value : null, column.unit)}</span>
            } })),
        ]} />}
      </div>
    </>}
  </div>
}

export function BiPage({ profile }: { profile: Profile }) {
  const [params] = useSearchParams()
  const available = (Object.keys(reports) as ReportView[]).filter(view => profile.permissions.includes(reports[view].grant))
  const requested = params.get('view')
  const view = requested ? available.find(view => view === requested) : available[0]
  if (!profile.permissions.includes('Reports.View')) return <EmptyState>Bạn chưa có quyền xem báo cáo phân tích.</EmptyState>
  return <>
    <header className="page-heading"><div><h1>Phân tích hoạt động</h1></div></header>
    <nav aria-label="Nhóm báo cáo phân tích" className="action-row mb-4">
      {available.map(item => <Button asChild key={item} variant={view === item ? 'primary' : 'outline'}>
        <Link to={'/phan-tich?view=' + item} aria-current={view === item ? 'page' : undefined}>{reports[item].label}</Link>
      </Button>)}
    </nav>
    {view ? <ReportBody key={profile.id + view} view={view} profile={profile} /> : <EmptyState>Báo cáo này chưa có trong quyền truy cập của bạn.</EmptyState>}
    <nav className="action-row section-gap" aria-label="Báo cáo liên quan">
      {detailLinks.filter(item => profile.permissions.includes(item.grant)).map(item => <Link key={item.to} className="record-link" to={item.to}>{item.label}</Link>)}
    </nav>
  </>
}
