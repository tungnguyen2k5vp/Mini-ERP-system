import { CreditExposurePanel, useCreditExposure } from '../finance/credit-exposure'
import { DocumentTimeline } from '../../components/document-workflow'
import { useMutation, useQueries, useQuery } from '@tanstack/react-query'
import { Plus, Printer, Search } from 'lucide-react'
import type { SortingState } from '@tanstack/react-table'
import { useState } from 'react'
import {
  Link,
  Navigate,
  useParams,
  useSearchParams,
} from 'react-router'
import { DataTable } from '../../components/data-table'
import { ErrorNotice, Loading } from '../../components/feedback'
import { UnitQuantity } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, json, type Page, type Profile } from '../../lib/api'
import { queryClient } from '../../lib/query'
import { useDebouncedValue } from '../../lib/use-debounced-value'
import { LotEditor, lotInputsMatch, lotTrackingQuery, type LotDraft, type LotMode } from '../lots/lot-editor'

import { calendarDate, date, money } from '../../lib/format'
type Order = {
  id: number
  number: string
  kind: number
  status: number
  partnerId: string
  partnerName: string
  warehouseId: string
  expectedDate: string | null
  isOverdue: boolean
  warehouseName: string
  total: number | null
  createdAtUtc: string
  version: string
}
type Line = {
  netAmount?: number | null
  lineDiscount?: number | null
  documentDiscount?: number | null
  productId: string
  sku: string
  productName: string
  quantity: number
  unitPrice: number | null
  selectedUnitId?: string | null
  baseUnitId?: string | null
  unitName?: string | null
  baseUnitName?: string | null
  unitFactor?: number | null
  enteredQuantity?: number | null
  enteredUnitPrice?: number | null
  fulfilledQuantity: number
  returnedQuantity: number
  reservedQuantity: number
}
export type Detail = {
  sourceQuotationId?: number | null
  paymentTermsDays?: number | null
  deliveryAddress?: string | null
  canApprove?: boolean
  history?: { action: string; atUtc: string; actorId: string; actorName: string; reason: string | null }[]
  order: Order
  note: string | null
  lines: Line[]
  fulfillments: {
    id: number
    stockDocumentId: number
    isReturn: boolean
    reversesId: number | null
    createdAtUtc: string
    amount: number | null
  }[]
}
const statuses = ['', 'Nháp', 'Chờ duyệt', 'Đã duyệt', 'Thực hiện một phần', 'Hoàn thành', 'Đã hủy', 'Từ chối', 'Yêu cầu sửa']
import { orderBase as base, useOrderOptions } from './order-options'
import { OrderForm } from './order-form'
export { OrderForm } from './order-form'
const prefix = (kind: number) => (kind === 1 ? 'Purchasing' : 'Sales')
export function OrderBadge({ status }: { status: number }) {
  return (
    <span
      className={
        'badge ' + (status === 5 ? 'badge-good' : status === 7 ? 'badge-error' : status === 8 ? 'badge-revision' : status === 6 ? 'badge-neutral' : 'badge-warn')
      }
    >
      {statuses[status]}
    </span>
  )
}

export function OrdersPage({ kind, profile }: { kind: number; profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const [page, setPage] = useState(1)
  const options = useOrderOptions(kind)
  const partners = { ...options, data: options.data?.partners }
  const partnerId = params.get('partnerId') ?? ''
  const [text, setText] = useState('')
  const search = useDebouncedValue(text)
  const onlyOverdue = params.get('overdue') === 'true' || params.get('onlyOverdue') === 'true'
  const status = params.get('status') ?? ''
  function filter(name: string, value: string) {
    setParams(previous => {
      const next = new URLSearchParams(previous)
      if (name === 'onlyOverdue') next.delete('overdue')
      if (value) next.set(name, value)
      else next.delete(name)
      return next
    })
    setPage(1)
  }
  const [sorting, setSorting] = useState<SortingState>([{ id: 'createdAtUtc', desc: true }])
  const parameters = new URLSearchParams({
    kind: String(kind),
    page: String(page),
    pageSize: '15',
    search,
    sort: sorting[0]?.id ?? 'createdAtUtc',
    descending: String(sorting[0]?.desc ?? true),
  })
  if (partnerId) parameters.set('partnerId', partnerId)
  if (status) parameters.set('status', status)
  if (onlyOverdue) parameters.set('onlyOverdue', 'true')
  const query = useQuery({
    queryKey: ['orders', kind, parameters.toString()],
    queryFn: ({ signal }) => api<Page<Order>>('/orders?' + parameters, { signal }),
  })
  return (
    <>
      <header className="page-heading">
        <div>
          <h1>{kind === 1 ? 'Đơn mua hàng' : 'Đơn bán hàng'}</h1>
          <p className="page-description">
            Theo dõi phê duyệt, tiến độ {kind === 1 ? 'nhận' : 'giao'} hàng và chứng từ nguồn.
          </p>
        </div>
        {profile.permissions.includes(prefix(kind) + '.Create') && (
          <Button asChild>
            <Link to={base(kind) + '/moi'}>
              <Plus size={17} /> Lập đơn mới
            </Link>
          </Button>
        )}
      </header>
      <div className="table-toolbar">
        <label className="search-box">
          <Search size={17} aria-hidden />
          <span className="sr-only">Tìm đơn hàng</span>
          <input
            type="search"
            maxLength={120}
            placeholder="Số đơn hoặc tên đối tác"
            value={text}
            onChange={(e) => {
              setText(e.target.value)
              setPage(1)
            }}
          />
        </label>
        <label className="filter-select">
          <span className="sr-only">Lọc đối tác</span>
          <select
            value={partnerId}
            onChange={(e) => {
              filter('partnerId', e.target.value)
              setPage(1)
            }}
          >
            <option value="">Tất cả {kind === 1 ? 'nhà cung cấp' : 'khách hàng'}</option>
            {partners.data?.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </label>
        <label className="filter-select">
          <span className="sr-only">Trạng thái đơn</span>
          <select
            value={status}
            onChange={(e) => {
              filter('status', e.target.value)
              setPage(1)
            }}
          >
            <option value="">Tất cả trạng thái</option>
            {statuses.slice(1).map((s, i) => (
              <option key={i} value={i + 1}>
                {s}
              </option>
            ))}
          </select>
        </label>
        <label className="checkbox-row"><input type="checkbox" checked={onlyOverdue} onChange={e => { filter('onlyOverdue', e.target.checked ? 'true' : '') }} /> Chỉ đơn quá hạn</label>
      </div>
      <ErrorNotice error={query.error ?? partners.error} />
      {query.isPending ? (
        <Loading />
      ) : (
        query.data && (
          <DataTable
            label="Danh sách đơn hàng"
            page={query.data}
            onPage={setPage}
            hiddenColumns
            sorting={sorting}
            onSorting={(value) => {
              setSorting(value)
              setPage(1)
            }}
            columns={[
              {
                accessorKey: 'number',
                header: 'Số đơn',
                cell: ({ row }) => (
                  <Link className="record-link" to={base(kind) + '/' + row.original.id}>
                    {row.original.number}
                  </Link>
                ),
              },
              { accessorKey: 'partnerName', header: 'Đối tác', enableSorting: false },
              { accessorKey: 'warehouseName', header: 'Kho', enableSorting: false },
              { accessorKey: 'expectedDate', header: 'Ngày dự kiến', enableSorting: false, cell: ({ row }) => <>{row.original.expectedDate ? calendarDate(row.original.expectedDate) : '—'} {row.original.isOverdue && <span className="badge badge-warn">Quá hạn</span>}</> },
              {
                accessorKey: 'status',
                header: 'Trạng thái',
                cell: ({ row }) => <OrderBadge status={row.original.status} />,
              },
              {
                accessorKey: 'total',
                header: 'Giá trị (VND)',
                enableSorting: kind === 2 || profile.permissions.some(p =>
                  ['Reports.Sensitive', 'Purchasing.Create', 'Purchasing.Approve'].includes(p)),
                cell: ({ row }) => <span className="number">{money(row.original.total)}</span>,
              },
              {
                accessorKey: 'createdAtUtc',
                header: 'Ngày lập',
                cell: ({ row }) => date(row.original.createdAtUtc),
              },
            ]}
          />
        )
      )}
    </>
  )
}

export function OrderDetail({ kind, profile }: { kind: number; profile: Profile }) {
  const { id } = useParams()
  return <OrderDetailContent key={id} kind={kind} profile={profile} />
}

function OrderDetailContent({ kind, profile }: { kind: number; profile: Profile }) {
  const { id } = useParams()
  const [editing, setEditing] = useState<Detail | null>(null)
  const [reason, setReason] = useState('')
  const [reasonAction, setReasonAction] = useState('')
  const [reasonVersion, setReasonVersion] = useState('')
  const [isReturn, setReturn] = useState(false)
  const [quantities, setQuantities] = useState<Record<string, string>>({})
  const [lots, setLots] = useState<Record<string, LotDraft[]>>({})
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [success, setSuccess] = useState('')
  const query = useQuery({
    queryKey: ['orders', 'detail', id],
    queryFn: ({ signal }) => api<Detail>('/orders/' + id, { signal }),
  })
  const status = query.data?.order.status
  const returning = isReturn || status === 5 || status === 6
  const lotMode: LotMode = returning ? 'return' : kind === 1 ? 'receipt' : 'automatic'
  const mayFulfill = profile.permissions.includes('Inventory.Post') && status !== undefined && [3, 4, 5, 6].includes(status)
  const selected = mayFulfill ? (query.data?.lines ?? []).flatMap(line => {
    const quantity = Number(quantities[line.productId] || 0)
    const max = returning ? line.fulfilledQuantity - line.returnedQuantity : line.quantity - line.fulfilledQuantity
    return quantity > 0 && quantity <= max ? [{ productId: line.productId, quantity }] : []
  }) : []
  const tracking = useQueries({ queries: selected.map(({ productId }) => lotTrackingQuery(productId)) })
  const incompleteLots = selected.some(({ productId, quantity }, index) => tracking[index]?.data?.isEnabled &&
    lotMode !== 'automatic' && !lotInputsMatch(lots[productId] ?? [], quantity, lotMode))
  const canPost = selected.length > 0 && !incompleteLots && tracking.every(result => result.isSuccess)
  const canViewCredit = kind === 2 && (profile.permissions.includes('Sales.Approve') || (profile.permissions.includes('Finance.View') && profile.permissions.includes('Sales.View')))
  const credit = useCreditExposure('/orders/' + id + '/credit-exposure', canViewCredit)
  const action = useMutation({
    mutationFn: ({ path, body }: { path: string; body: unknown }) =>
      api('/orders/' + id + path, json('POST', body)),
    onSuccess: () => {
      setRequestId(crypto.randomUUID())
      setQuantities({})
      setLots({})
      setSuccess('Đã cập nhật chứng từ.')
      setReasonAction('')
      setReason('')
      void queryClient.invalidateQueries()
    },
  })
  if (query.isPending) return <Loading />
  if (!query.data) return <ErrorNotice error={query.error} />
  if (editing) return <OrderForm key={editing.order.id} kind={kind} initial={editing} onSaved={() => setEditing(null)} onReload={() => { void query.refetch().then(result => { if (result.isSuccess) setEditing(null) }) }} />
  const { order, lines, fulfillments } = query.data
  if (order.kind !== kind) return <Navigate to={base(order.kind) + '/' + id} replace />
  const allowed = (grant: string) => profile.permissions.includes(prefix(kind) + '.' + grant)
  const post = (path: string, body: unknown, confirm?: string) => {
    if (!confirm || window.confirm(confirm)) {
      setSuccess('')
      action.mutate({ path, body })
    }
  }
  return (
    <>
      <Link className="back-link" to={base(kind)}>
        Quay lại danh sách
      </Link>
      <header className="page-heading">
        <div>
          <h1>{order.number}</h1>
          <p className="page-description">
            {profile.permissions.includes('Catalog.View') ? (
              <Link
                className="record-link"
                to={(kind === 1 ? '/nha-cung-cap/' : '/khach-hang/') + order.partnerId}
              >
                {order.partnerName}
              </Link>
            ) : (
              order.partnerName
            )}{' '}
            · {order.warehouseName}
          </p>
        </div>
        <div className="action-row">
          <OrderBadge status={order.status} />
          <Button variant="outline" onClick={() => window.print()}>
            <Printer size={16} /> In chứng từ
          </Button>
        </div>
      </header>
      <ErrorNotice error={query.error ?? action.error} />
      {query.data.sourceQuotationId && <p className="notice">Giá và chiết khấu theo <Link className="record-link" to={'/bao-gia/' + query.data.sourceQuotationId}>báo giá QT-{String(query.data.sourceQuotationId).padStart(6, '0')}</Link>.
        Điều khoản thanh toán: {query.data.paymentTermsDays} ngày. {query.data.deliveryAddress}</p>}
      {action.error && (
        <Button
          variant="outline"
          onClick={() => {
            action.reset()
            void query.refetch()
          }}
        >
          Tải lại chứng từ
        </Button>
      )}
      {success && (
        <p className="notice notice-good" role="status">
          {success}
        </p>
      )}
      {[6, 7, 8].includes(order.status) ? <section className="panel section-gap" aria-label="Kết quả xét duyệt">
        <h2>{statuses[order.status]}</h2>
        {query.data.history?.findLast(entry => entry.reason)?.reason &&
          <p>{query.data.history.findLast(entry => entry.reason)?.reason}</p>}
        <p className="muted">{order.status === 8 ? 'Sửa đơn nháp để cập nhật nội dung và gửi duyệt lại.' : order.status === 7 ? 'Đơn đã bị từ chối và không tiếp tục thực hiện.' : 'Phần chưa thực hiện đã dừng; lịch sử đã ghi sổ được giữ lại.'}</p>
      </section> : <ol className="workflow" aria-label="Tiến trình đơn hàng">
        {[1, 2, 3, 4, 5].map((s) => (
          <li
            key={s}
            aria-current={order.status === s ? 'step' : undefined}
            className={order.status >= s && order.status <= 5 ? 'reached' : ''}
          >
            {statuses[s]}
          </li>
        ))}
      </ol>}
      <section className="panel document-summary">
        <div className="summary-strip">
          <div>
            <span>Đối tác</span>
            <strong>{order.partnerName}</strong>
          </div>
          <div>
            <span>Ngày lập</span>
            <strong>{date(order.createdAtUtc)}</strong>
          </div>
          <div>
            <span>Giá trị đơn</span>
            <strong>{money(order.total)} VND</strong>
          </div>
        </div>
        <div className="form-actions">
          {[1, 8].includes(order.status) && allowed('Create') && !query.data.sourceQuotationId && <Button variant="outline" onClick={() => setEditing(query.data)}>Sửa đơn nháp</Button>}
          {order.status === 1 && allowed('Create') && (
            <Button
              disabled={action.isPending}
              onClick={() => post('/submit', { version: order.version })}
            >
              Gửi duyệt
            </Button>
          )}
          {order.status === 2 && allowed('Approve') && query.data.canApprove !== false && (
            <Button
              disabled={action.isPending || (kind === 2 && (!credit.data || credit.isError || credit.isFetching || (credit.data.requiresOverride && !profile.permissions.includes('Sales.OverrideCreditLimit'))))}
              onClick={() => {
                if (kind === 2 && credit.data?.requiresOverride) { setReason(''); setReasonVersion(order.version); setReasonAction('approve'); return }
                post(
                  '/approve',
                  { version: order.version },
                  kind === 1
                    ? 'Phê duyệt đơn mua hàng này?'
                    : 'Phê duyệt đơn bán và giữ hàng trong kho?',
                )
              }}
            >
              Phê duyệt đơn
            </Button>
          )}
          {order.status === 2 && allowed('Approve') && <>
            <Button variant="outline" disabled={action.isPending} onClick={() => { setReason(''); setReasonVersion(order.version); setReasonAction('reject') }}>Từ chối</Button>
            <Button variant="outline" disabled={action.isPending} onClick={() => { setReason(''); setReasonVersion(order.version); setReasonAction('return-for-revision') }}>Yêu cầu sửa</Button>
          </>}
          {[1, 2, 3, 4, 8].includes(order.status) && allowed('Cancel') &&
            <Button variant="outline" disabled={action.isPending} onClick={() => { setReason(''); setReasonVersion(order.version); setReasonAction('cancel') }}>Hủy đơn</Button>}
        </div>
        {order.status === 2 && allowed('Approve') && query.data.canApprove === false &&
          <p className="muted">Đơn cần người duyệt độc lập hoặc người có quyền duyệt theo hạn mức.</p>}
        {reasonAction && <form className="form-stack section-gap" onSubmit={e => {
          e.preventDefault()
          const blockedCredit = reasonAction === 'approve' && (!credit.data || credit.isError || credit.isFetching || !profile.permissions.includes('Sales.OverrideCreditLimit'))
          if (reason.trim() && !blockedCredit) post('/' + reasonAction, { version: reasonVersion, reason: reason.trim() }, 'Xác nhận thay đổi trạng thái đơn hàng?')
        }}>
          <div className="field">
            <label htmlFor="order-action-reason">Lý do {reasonAction === 'approve' ? 'duyệt vượt hạn mức' : reasonAction === 'cancel' ? 'hủy đơn' : reasonAction === 'reject' ? 'từ chối' : 'yêu cầu sửa'}</label>
            <textarea id="order-action-reason" required maxLength={300} value={reason} onChange={e => setReason(e.target.value)} />
          </div>
          <div className="form-actions">
            <Button disabled={action.isPending || !reason.trim() || (reasonAction === 'approve' && (!credit.data || credit.isError || credit.isFetching || !profile.permissions.includes('Sales.OverrideCreditLimit')))}>Xác nhận</Button>
            <Button type="button" variant="outline" onClick={() => { setReasonAction(''); setReason('') }}>Đóng</Button>
          </div>
        </form>}
        {order.expectedDate && <p>Ngày dự kiến: {calendarDate(order.expectedDate)} {order.isOverdue && <span className="badge badge-warn">Quá hạn</span>}</p>}
        {query.data.note && <p className="muted section-gap">{query.data.note}</p>}
      </section>
      {canViewCredit && <CreditExposurePanel query={credit} showProjection={[1, 2, 8].includes(order.status)} />}
      {order.status === 2 && kind === 2 && credit.data?.requiresOverride && <p className="notice notice-error">Đơn vượt hạn mức công nợ. Cần quyền duyệt vượt hạn mức và lý do để tiếp tục.</p>}
      <div className="table-panel">
        <div className="table-scroll" role="region" aria-label="Dòng đơn hàng" tabIndex={0}>
          <table aria-label="Dòng đơn hàng">
            <thead>
              <tr>
                <th>Sản phẩm</th>
                <th>Đặt hàng</th>
                <th>Đã {kind === 1 ? 'nhận' : 'giao'}</th>
                <th>Đã trả</th>
                <th>Đang giữ</th>
                <th>Đơn giá (VND)</th>
                {query.data.sourceQuotationId && <th>Sau chiết khấu (VND)</th>}
              </tr>
            </thead>
            <tbody>
              {lines.map((l) => (
                <tr key={l.productId}>
                  <td>
                    {profile.permissions.includes('Catalog.View') ? (
                      <Link className="record-link" to={'/san-pham/' + l.productId}>
                        {l.sku}
                      </Link>
                    ) : (
                      <strong>{l.sku}</strong>
                    )}
                    <div>{l.productName}</div>
                  </td>
                  <td><UnitQuantity {...l} /></td>
                  <td>{money(l.fulfilledQuantity)}</td>
                  <td>{money(l.returnedQuantity)}</td>
                  <td>{money(l.reservedQuantity)}</td>
                  <td className="number">{money(l.enteredUnitPrice ?? l.unitPrice)}</td>
                  {query.data.sourceQuotationId && <td className="number">{money(l.netAmount ?? null)}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
      {mayFulfill && (
        <section className="panel section-gap">
          <h2>{returning ? 'Trả hàng' : kind === 1 ? 'Nhận hàng' : 'Giao hàng'}</h2>
          <p className="page-description">
            Nhập số lượng thực hiện đợt này theo đơn vị cơ sở. Ghi sổ cập nhật kho và hóa đơn nội bộ cùng giao
            dịch.
          </p>
          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={returning}
              disabled={order.status >= 5}
              onChange={(e) => {
                setReturn(e.target.checked)
                setQuantities({})
                setLots({})
                setRequestId(crypto.randomUUID())
              }}
            />{' '}
            Lập phiếu trả hàng
          </label>
          <form
            className="form-stack"
            onSubmit={(e) => {
              e.preventDefault()
              if (canPost)
                post(
                  '/fulfill',
                  { requestId, isReturn: returning, lines: selected.map((line, index) => ({ ...line,
                    lots: tracking[index]?.data?.isEnabled && lotMode !== 'automatic' ? lots[line.productId] : undefined,
                  })) },
                  'Ghi sổ số lượng đã nhập?',
                )
            }}
          >
            <fieldset className="form-stack" disabled={action.isPending}>
              <div className="form-grid">
                {lines.map((l) => {
                  const max = returning
                    ? l.fulfilledQuantity - l.returnedQuantity
                    : l.quantity - l.fulfilledQuantity
                  return (
                    max > 0 && (
                      <div className="form-stack min-w-0" key={l.productId}>
                        <div className="field">
                        <label htmlFor={'fulfill-' + l.productId}>
                          {l.sku} · {l.productName}{' '}
                          <span className="muted">(tối đa {money(max)} {l.baseUnitName ?? (l.unitFactor === 1 ? l.unitName : null) ?? 'đơn vị cơ sở'})</span>
                        </label>
                        <input
                          id={'fulfill-' + l.productId}
                          type="number"
                          min="0"
                          max={max}
                          step="0.0001"
                          value={quantities[l.productId] ?? ''}
                          placeholder="0"
                          onChange={(e) => {
                            setQuantities({ ...quantities, [l.productId]: e.target.value })
                            setRequestId(crypto.randomUUID())
                          }}
                        />
                        </div>
                        {Number(quantities[l.productId]) > 0 && <LotEditor productId={l.productId} warehouseId={order.warehouseId}
                          mode={lotMode} quantity={Number(quantities[l.productId])}
                          baseUnitName={l.baseUnitName}
                          lots={lots[l.productId] ?? []} onChange={value => {
                            setLots(previous => ({ ...previous, [l.productId]: value }))
                            setRequestId(crypto.randomUUID())
                          }} />}
                      </div>
                    )
                  )
                })}
              </div>
              <div className="form-actions">
                <Button disabled={action.isPending || !canPost}>
                  Ghi sổ {returning ? 'trả hàng' : kind === 1 ? 'nhận hàng' : 'giao hàng'}
                </Button>
              </div>
              {incompleteLots && <p className="muted text-sm" role="status">Kiểm tra mã lô, ngày và tổng số lượng lô trước khi ghi sổ.</p>}
            </fieldset>
          </form>
        </section>
      )}
      <DocumentTimeline title="Lịch sử phê duyệt" history={query.data.history} />
      <section className="panel section-gap">
        <h2>Lịch sử thực hiện</h2>
        {fulfillments.length === 0 ? (
          <p className="muted">{[6, 7].includes(order.status) ? 'Đơn đã kết thúc và chưa có phiếu thực hiện.' : order.status === 8 ? 'Chưa có phiếu thực hiện. Sửa đơn rồi gửi duyệt lại.' : 'Chưa có phiếu thực hiện. Duyệt đơn để bắt đầu.'}</p>
        ) : (
          <ol className="document-timeline" aria-label="Lịch sử thực hiện">
            {fulfillments.map((f) => (
              <li key={f.id}>
                <div>
                  <strong>
                    {f.reversesId
                      ? 'Đảo giao dịch'
                      : f.isReturn
                        ? 'Trả hàng'
                        : kind === 1
                          ? 'Nhận hàng'
                          : 'Giao hàng'}
                  </strong>
                  <small>{date(f.createdAtUtc)}</small>
                </div>
                {profile.permissions.includes('Inventory.View') ? (
                  <Link className="record-link" to={'/ton-kho/chung-tu/' + f.stockDocumentId}>
                    Phiếu kho #{f.stockDocumentId}
                  </Link>
                ) : (
                  <span>Phiếu kho #{f.stockDocumentId}</span>
                )}
                <span className="number">{money(f.amount)} VND</span>
                {profile.permissions.includes('Inventory.Post') &&
                  !f.reversesId &&
                  !fulfillments.some((x) => x.reversesId === f.id) && (
                    <Button
                      variant="outline"
                      disabled={action.isPending}
                      onClick={() =>
                        post(
                          '/fulfillments/' + f.id + '/reverse',
                          { requestId: crypto.randomUUID() },
                          'Đảo giao dịch kho và hóa đơn liên quan?',
                        )
                      }
                    >
                      Đảo giao dịch
                    </Button>
                  )}
              </li>
            ))}
          </ol>
        )}
      </section>
    </>
  )
}
