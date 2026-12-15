import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, Search } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { Link, useBeforeUnload, useBlocker, useLocation, useParams, useSearchParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Profile } from '../../lib/api'
import { formatQuantity } from '../../lib/labels'
import { MesCsvImport } from './csv'
import {
  canImport, canManage, canReport, endpoint, Facts, filterKey, filters, pageParams, refreshMes, Result,
  Retry, route, stageLabels, stages, Status, Time, withPage, type MesOrderDetail, type MesSerialTrace,
} from './shared'
import { StationSimulator } from './station'
import type { MesEventInput, MesOrder } from './types'

export function MesOrderDetailPage({ profile }: { profile: Profile }) {
  const { id } = useParams()
  return <OrderDetail key={id} id={id ?? ''} profile={profile} />
}

function OrderDetail({ id, profile }: { id: string; profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const { state } = useLocation()
  const [selected, select] = useState('')
  const [pendingEvent, setPendingEvent] = useState<MesEventInput | null>(null)
  const [recording, setRecording] = useState(false)
  const heading = useRef<HTMLHeadingElement>(null)
  const guarded = recording || pendingEvent !== null
  const blocker = useBlocker(({ currentLocation, nextLocation }) =>
    guarded && currentLocation.pathname !== nextLocation.pathname)
  useEffect(() => {
    if (blocker.state === 'blocked') {
      heading.current?.focus()
      blocker.reset()
    }
  }, [blocker])
  useBeforeUnload(event => {
    if (guarded) { event.preventDefault(); event.returnValue = '' }
  })
  const query = pageParams(params)
  const detail = useQuery({
    queryKey: [endpoint, 'orders', id, String(query)],
    queryFn: ({ signal }) => api<MesOrderDetail>(endpoint + '/orders/' + encodeURIComponent(id) + '?' + query, { signal }),
    placeholderData: keepPreviousData,
  })
  const focus = useQuery({
    queryKey: [endpoint, 'serials', selected, 'current'],
    queryFn: ({ signal }) => api<MesSerialTrace>(endpoint + '/serials/' + selected + '?pageSize=1', { signal }),
    enabled: Boolean(selected),
  })
  const order = detail.data?.order
  const serial = focus.data?.serial
  const listPath = route + (typeof state?.list === 'string' && state.list ? '?' + state.list : '')
  const setListParams = (next: URLSearchParams) => setParams(next, { state })

  return <>
    <Link className="back-link" to={listPath}><ArrowLeft size={15} aria-hidden /> Lệnh sản xuất</Link>
    <header className="page-heading"><div className="min-w-0">
      <h1>{order ? 'Lệnh ' + order.number : 'Chi tiết lệnh sản xuất'}</h1>
      {order && <p className="page-description wrap-anywhere">{order.sku} · {order.productName}</p>}
    </div>
      {order && <div className="action-row">
        {canReport(profile) && <Button asChild variant="outline"><Link to={route + '/chat-luong?orderId=' + order.id}>Chất lượng của lệnh</Link></Button>}
        <Status value={order.status} />
      </div>}
    </header>
    <Retry error={detail.error} onRetry={() => void detail.refetch()} />
    {detail.isPending && <div className="panel"><Loading label="Đang tải lệnh sản xuất" /></div>}
    {order && detail.data && <div className="form-stack">
      <section className="panel form-stack" aria-label="Tiến độ lệnh">
        <div>
          <div className="mes-detail-summary">
            <h2 className="mb-0">Tiến độ lệnh</h2>
            <span className="mes-progress-count text-sm">
              <span className="number">{formatQuantity(order.completedQuantity)} / {formatQuantity(order.plannedQuantity)}</span> {order.unitName}
            </span>
          </div>
          <progress className="mes-progress" aria-label="Số serial đã hoàn tất" value={order.completedQuantity} max={order.plannedQuantity} />
        </div>
        <Facts>
          <div><dt>Đang sản xuất (WIP)</dt><dd>{formatQuantity(order.status === 2 ? order.plannedQuantity - order.completedQuantity : 0)}</dd></div>
          <div><dt>Chờ làm lại</dt><dd>{formatQuantity(order.failedQuantity)}</dd></div>
          <div><dt>Ngày tạo</dt><dd><Time value={order.createdAtUtc} /></dd></div>
          {order.releasedAtUtc && <div><dt>Phát hành lúc</dt><dd><Time value={order.releasedAtUtc} /></dd></div>}
          {order.completedAtUtc && <div><dt>Hoàn tất lúc</dt><dd><Time value={order.completedAtUtc} /></dd></div>}
          {order.cancelledAtUtc && <div><dt>Hủy lúc</dt><dd><Time value={order.cancelledAtUtc} /></dd></div>}
        </Facts>
        {order.note && <p className="mes-note muted">{order.note}</p>}
        {order.cancellationReason && <p className="mes-note"><strong>Lý do hủy</strong> · {order.cancellationReason}</p>}
        {canManage(profile) && <OrderActions order={order} />}
      </section>
      <div className="mes-workspace">
        <section className="mes-serials form-stack" aria-labelledby="mes-serials-heading">
          <h2 id="mes-serials-heading">Serial trong lệnh</h2>
          <form key={filterKey(params)} className="panel form-stack" aria-label="Bộ lọc serial"
            onSubmit={event => setListParams(filters(event))}>
            <fieldset className="form-stack" disabled={guarded}>
              <div className="grid gap-3 sm:grid-cols-2">
                <label className="field"><span className="field-label">Mã serial</span>
                  <input name="search" type="search" maxLength={64} defaultValue={params.get('search') ?? ''} />
                </label>
                <label className="field"><span className="field-label">Công đoạn hiện tại</span>
                  <select name="stage" defaultValue={params.get('stage') ?? ''}>
                    <option value="">Tất cả công đoạn</option>
                    {[...stages, 4 as const].map(stage => <option key={stage} value={stage}>{stageLabels[stage]}</option>)}
                  </select>
                </label>
              </div>
              <div className="action-row">
                <Button type="submit" variant="outline"><Search size={16} aria-hidden /> Tìm serial</Button>
                {filterKey(params) && <Button type="button" variant="ghost" onClick={() => setListParams(new URLSearchParams())}>Xóa lọc</Button>}
              </div>
            </fieldset>
          </form>
          <fieldset disabled={guarded} aria-busy={detail.isPlaceholderData}>
            <DataTable page={detail.data.serials} label="Serial trong lệnh" onPage={page => setListParams(withPage(params, page))} columns={[
              { accessorKey: 'serial', header: 'Serial · Công đoạn', cell: ({ row }) => <div className="mes-table-identity">
                <Button variant="outline"
                  aria-pressed={selected === row.original.id}
                  onClick={() => { select(row.original.id); heading.current?.focus() }}>{row.original.serial}</Button>
                <span className="muted text-xs">{stageLabels[row.original.stage]}</span>
              </div> },
              { accessorKey: 'lastOutcome', header: 'Kết quả gần nhất', cell: ({ row }) => <Result value={row.original.lastOutcome} /> },
              { accessorKey: 'stageAttempts', header: 'Lần thử tại bước', cell: ({ row }) => <span className="number">{row.original.stageAttempts}</span> },
              { accessorKey: 'lastRecordedAtUtc', header: 'Ghi nhận lúc', cell: ({ row }) => <Time value={row.original.lastRecordedAtUtc} /> },
            ]} />
          </fieldset>
        </section>
        <section className="panel form-stack mes-selection" aria-labelledby="mes-station-heading">
          <h2 ref={heading} id="mes-station-heading" className="wrap-anywhere !mb-0" tabIndex={-1}>{serial?.serial ?? 'Công đoạn serial'}</h2>
          {!selected && <p className="muted text-sm">Chọn serial trong lệnh để xem bước tiếp theo và lịch sử.</p>}
          {selected && focus.isPending && <Loading label="Đang tải serial" />}
          <Retry error={focus.error} onRetry={() => void focus.refetch()} />
          <StationSimulator order={order} trace={focus.data} profile={profile}
            pending={pendingEvent} setPending={setPendingEvent} setRecording={setRecording} />
        </section>
      </div>
      {canImport(profile) && order.status !== 1 && order.status !== 4 && <MesCsvImport order={order} profile={profile} disabled={guarded} />}
    </div>}
  </>
}

function OrderActions({ order }: { order: MesOrder }) {
  const [cancelOpen, setCancelOpen] = useState(false)
  const [reason, setReason] = useState('')
  const command = useMutation({
    mutationFn: ({ action, body }: { action: 'release' | 'cancel'; body: { version: string; reason?: string } }) =>
      api<MesOrderDetail>(endpoint + '/orders/' + order.id + '/' + action, json('POST', body)),
    onSuccess: async () => {
      setCancelOpen(false)
      setReason('')
      await refreshMes()
    },
    onError: async error => {
      if (error instanceof ApiError && error.status === 409) await refreshMes()
    },
  })
  const canCancel = !order.hasEvents && (order.status === 1 || order.status === 2)
  const canRelease = order.status === 1
  return <>
    <ErrorNotice error={command.error} />
    {command.isSuccess && <p className="text-sm" role="status">{command.variables?.action === 'release' ? 'Đã phát hành lệnh.' : 'Đã hủy lệnh.'}</p>}
    {(canRelease || canCancel) && !cancelOpen && <div className="action-row">
      {canRelease && <Button disabled={command.isPending} onClick={() => command.mutate({ action: 'release', body: { version: order.version } })}>
        {command.isPending ? 'Đang phát hành…' : 'Phát hành lệnh'}
      </Button>}
      {canCancel && <Button variant="outline" disabled={command.isPending} onClick={() => { command.reset(); setCancelOpen(true) }}>Hủy lệnh</Button>}
    </div>}
    {canCancel && cancelOpen && <form className="form-stack" aria-label="Hủy lệnh sản xuất" onSubmit={event => {
      event.preventDefault()
      if (reason.trim() && !command.isPending) command.mutate({ action: 'cancel', body: { version: order.version, reason: reason.trim() } })
    }}>
      <label className="field"><span className="field-label">Lý do hủy</span>
        <textarea required rows={2} maxLength={300} value={reason} disabled={command.isPending} onChange={event => setReason(event.target.value)} />
      </label>
      <div className="action-row">
        <Button type="button" variant="outline" disabled={command.isPending} onClick={() => setCancelOpen(false)}>Giữ lệnh</Button>
        <Button type="submit" disabled={!reason.trim() || command.isPending}>
          {command.isPending ? 'Đang hủy…' : 'Xác nhận hủy lệnh'}
        </Button>
      </div>
    </form>}
  </>
}
