import { useQuery } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { Link, useParams, useSearchParams } from 'react-router'
import { EmptyState, Loading } from '../../components/feedback'
import { api } from '../../lib/api'
import { endpoint, EventsTable, Facts, orderPath, pageParams, Result, Retry, route, stageLabels, Time, withPage, type MesSerialTrace } from './shared'

export function MesTracePage() {
  const { id } = useParams()
  const [params, setParams] = useSearchParams()
  const query = pageParams(params)
  const trace = useQuery({
    queryKey: [endpoint, 'serials', id, String(query)],
    queryFn: ({ signal }) => api<MesSerialTrace>(endpoint + '/serials/' + encodeURIComponent(id ?? '') + '?' + query, { signal }),
  })
  const { order, serial, events } = trace.data ?? {}
  return <>
    <Link className="back-link" to={order ? orderPath(order.id) : route}><ArrowLeft size={15} aria-hidden />
      {order ? 'Lệnh ' + order.number : 'Lệnh sản xuất'}
    </Link>
    <header className="page-heading"><div className="min-w-0">
      <h1 className="wrap-anywhere">{serial ? 'Serial ' + serial.serial : 'Lịch sử serial'}</h1>
      {order && <p className="page-description wrap-anywhere">{order.sku} · {order.productName}</p>}
    </div></header>
    <Retry error={trace.error} onRetry={() => void trace.refetch()} />
    {trace.isPending && <div className="panel"><Loading label="Đang tải lịch sử serial" /></div>}
    {serial && <section className="panel mb-4" aria-label="Tiến độ serial">
      <Facts>
        <div><dt>Công đoạn hiện tại</dt><dd>{stageLabels[serial.stage]}</dd></div>
        <div><dt>Lần thử tại bước</dt><dd>{serial.stage === 4 ? '—' : serial.stageAttempts}</dd></div>
        <div><dt>Kết quả gần nhất</dt><dd><Result value={serial.lastOutcome} /></dd></div>
        <div><dt>Ghi nhận gần nhất</dt><dd><Time value={serial.lastRecordedAtUtc} /></dd></div>
      </Facts>
    </section>}
    {events && <section aria-labelledby="mes-trace-title">
      <h2 id="mes-trace-title" className="mb-2">Lịch sử công đoạn</h2>
      <p className="muted text-sm mb-3">Giờ Việt Nam. Mỗi lượt PASS hoặc FAIL có UUID và thứ tự riêng trong lịch sử serial.</p>
      {events.total === 0 && events.pageNumber === 1 ?
        <div className="table-panel"><EmptyState>Serial này chưa có kết quả công đoạn.</EmptyState></div> :
        <EventsTable events={events} label="Sự kiện của serial" onPage={page => setParams(withPage(params, page))} trace />}
    </section>}
  </>
}
