import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, Plus, Search } from 'lucide-react'
import { useEffect, useState, type FormEvent } from 'react'
import { Link, useBeforeUnload, useBlocker, useNavigate, useSearchParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { EmptyState, ErrorNotice, Loading } from '../../components/feedback'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Page, type Profile } from '../../lib/api'
import { formatQuantity } from '../../lib/labels'
import {
  canManage, canReport, endpoint, filterKey, filters, orderPath, orderStatuses, pageParams, refreshMes,
  Retry, route, Status, statusLabels, Time, uncertain, withPage, type MesOrderDetail,
} from './shared'
import type { MesOrder, MesOrderInput, MesProductChoice } from './types'

export function MesOrdersPage({ profile }: { profile: Profile }) {
  const [params, setParams] = useSearchParams()
  const query = pageParams(params)
  const orders = useQuery({
    queryKey: [endpoint, 'orders', String(query)],
    queryFn: ({ signal }) => api<Page<MesOrder>>(endpoint + '/orders?' + query, { signal }),
  })
  return <>
    <header className="page-heading">
      <div><h1>Lệnh sản xuất</h1><p className="page-description">Mở lệnh để chọn serial và theo dõi từng công đoạn.</p></div>
      <div className="action-row">
        {canReport(profile) && <Button asChild variant="outline"><Link to={route + '/chat-luong'}>Chất lượng sản xuất</Link></Button>}
        {canManage(profile) && <Button asChild><Link to={route + '/moi'}><Plus size={17} aria-hidden /> Tạo lệnh sản xuất</Link></Button>}
      </div>
    </header>
    <form key={filterKey(params)} aria-label="Bộ lọc lệnh sản xuất" className="panel form-stack mb-4"
      onSubmit={event => setParams(filters(event))}>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="field"><span className="field-label">Tìm lệnh</span>
          <input type="search" name="search" placeholder="Mã lệnh, SKU hoặc tên sản phẩm" maxLength={120} defaultValue={params.get('search') ?? ''} />
        </label>
        <label className="field"><span className="field-label">Trạng thái</span>
          <select name="status" defaultValue={params.get('status') ?? ''}>
            <option value="">Tất cả trạng thái</option>
            {orderStatuses.map(status => <option key={status} value={status}>{statusLabels[status]}</option>)}
          </select>
        </label>
      </div>
      <div className="action-row">
        <Button type="submit" variant="outline"><Search size={16} aria-hidden /> Tìm lệnh</Button>
        {filterKey(params) && <Button type="button" variant="ghost" onClick={() => setParams({})}>Xóa lọc</Button>}
      </div>
    </form>
    <Retry error={orders.error} onRetry={() => void orders.refetch()} />
    {orders.isPending && <div className="table-panel"><Loading label="Đang tải lệnh sản xuất" /></div>}
    {orders.data && (orders.data.total === 0 && orders.data.pageNumber === 1 ?
      <div className="table-panel"><EmptyState>{filterKey(params) ? 'Không tìm thấy lệnh phù hợp. Hãy thay đổi bộ lọc.' :
        canManage(profile) ? 'Chưa có lệnh sản xuất. Chọn Tạo lệnh sản xuất để nhập danh sách serial.' : 'Chưa có lệnh sản xuất.'}</EmptyState></div> :
      <DataTable page={orders.data} label="Danh sách lệnh sản xuất" onPage={page => setParams(withPage(params, page))} columns={[
        { accessorKey: 'number', header: 'Lệnh · Sản phẩm', cell: ({ row }) => <div className="mes-table-identity wrap-anywhere">
          <Link className="record-link" to={orderPath(row.original.id)} state={{ list: params.toString() }}>{row.original.number}</Link>
          <span className="muted text-xs">{row.original.sku} · {row.original.productName}</span>
        </div> },
        { accessorKey: 'status', header: 'Trạng thái', cell: ({ row }) => <Status value={row.original.status} /> },
        { accessorKey: 'completedQuantity', header: 'Đã xong / Kế hoạch', cell: ({ row }) =>
          <span className="number">{formatQuantity(row.original.completedQuantity)} / {formatQuantity(row.original.plannedQuantity)}</span> },
        { accessorKey: 'failedQuantity', header: 'Chờ làm lại', cell: ({ row }) =>
          <span className="number">{formatQuantity(row.original.failedQuantity)}</span> },
        { accessorKey: 'createdAtUtc', header: 'Ngày tạo', cell: ({ row }) => <Time value={row.original.createdAtUtc} /> },
      ]} />)}
  </>
}

function validateSerials(text: string) {
  const rows = text.split(/\r\n|\n|\r/).map((value, index) => ({ value: value.trim(), line: index + 1 })).filter(row => row.value)
  const serials: string[] = []
  if (rows.length > 1000) return { count: rows.length, serials, error: 'Danh sách có quá 1.000 serial.' }
  const seen = new Set<string>()
  for (const row of rows) {
    if (!/^[A-Za-z0-9._/-]{1,64}$/.test(row.value))
      return { count: rows.length, serials, error: `Dòng ${row.line} cần 1–64 chữ cái ASCII, chữ số hoặc ký tự - _ . /.` }
    const serial = row.value.toUpperCase()
    if (seen.has(serial)) return { count: rows.length, serials, error: `Dòng ${row.line} có serial trùng ${serial}.` }
    seen.add(serial)
    serials.push(serial)
  }
  return { count: rows.length, serials, error: '' }
}

export function MesCreateOrderPage() {
  const navigate = useNavigate()
  const [product, setProduct] = useState<MesProductChoice | null>(null)
  const [text, setText] = useState('')
  const [note, setNote] = useState('')
  const [pending, setPending] = useState<MesOrderInput | null>(null)
  const [saved, setSaved] = useState<number | null>(null)
  const manifest = validateSerials(text)
  const save = useMutation({
    mutationFn: (input: MesOrderInput) => api<MesOrderDetail>(endpoint + '/orders', json('POST', input)),
    onSuccess: result => {
      setPending(null)
      setSaved(result.order.id)
      void refreshMes()
    },
    onError: (error, input) => {
      if (uncertain(error)) setPending(input)
      else if (error instanceof ApiError &&
        ((error.status === 409 && error.problem.code === 'mes_serial_conflict') ||
          (error.status === 400 && error.problem.code === 'invalid_mes_product'))) setPending(null)
    },
  })
  const guarded = save.isPending || pending !== null
  const blocker = useBlocker(guarded)
  useBeforeUnload(event => {
    if (guarded) { event.preventDefault(); event.returnValue = '' }
  })
  useEffect(() => {
    if (blocker.state === 'blocked') blocker.reset()
  }, [blocker])
  useEffect(() => {
    if (saved !== null) void navigate(orderPath(saved), { replace: true })
  }, [navigate, saved])

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (save.isPending) return
    if (pending) {
      save.mutate(pending)
    } else if (product && !manifest.error && manifest.count) {
      save.mutate({ requestId: crypto.randomUUID(), productId: product.id, serials: manifest.serials, note: note.trim() || undefined })
    }
  }

  return <>
    <Link className="back-link" to={route}><ArrowLeft size={15} aria-hidden /> Lệnh sản xuất</Link>
    <header className="page-heading"><div><h1>Tạo lệnh sản xuất</h1>
      <p className="page-description">Mỗi serial tương ứng một sản phẩm. Danh sách được lưu cố định khi tạo lệnh nháp.</p></div>
    </header>
    <form aria-label="Thông tin lệnh sản xuất" className="panel form-stack record-panel" onSubmit={submit}>
      <fieldset disabled={guarded} className="form-stack">
        <div className="field"><label htmlFor="mes-product">Sản phẩm</label>
          <ProductAutocomplete<MesProductChoice> id="mes-product" endpoint={endpoint + '/products'} value={product?.id ?? ''} disabled={guarded}
            initialLabel={product ? product.sku + ' · ' + product.name : ''} onChange={setProduct} />
        </div>
        <label className="field"><span className="field-label">Danh sách serial</span>
          <textarea rows={7} required value={text} onChange={event => setText(event.target.value)} spellCheck={false}
            aria-invalid={Boolean(manifest.error)} aria-describedby="mes-serial-hint mes-serial-preview"
            placeholder={'0001\n0002\n0003'} />
          <small className="muted" id="mes-serial-hint">Mỗi dòng một serial, tối đa 1.000. Hệ thống chuyển chữ thường thành chữ hoa và giữ số 0 ở đầu.</small>
        </label>
        <div id="mes-serial-preview" role="status">
          {manifest.error ? <>
            <p className="font-semibold">Số dòng đã nhập {formatQuantity(manifest.count)}</p>
            <p className="field-error">{manifest.error}</p>
          </> : manifest.count > 0 && <>
            <p className="font-semibold">Số lượng kế hoạch {formatQuantity(manifest.count)}{product ? ' ' + product.unitName : ''}</p>
            <div className="mes-preview muted text-sm"><span>Serial sẽ lưu</span>
              {manifest.serials.slice(0, 5).map(serial => <code key={serial}>{serial}</code>)}
              {manifest.count > 5 && <span>và {formatQuantity(manifest.count - 5)} serial khác</span>}
            </div>
          </>}
        </div>
        <label className="field"><span className="field-label">Ghi chú (không bắt buộc)</span>
          <textarea rows={2} maxLength={300} value={note} onChange={event => setNote(event.target.value)} />
        </label>
      </fieldset>
      <ErrorNotice error={save.error} />
      {pending && <div className="notice" role="status"><div>
        <p>Chưa xác nhận được lệnh đã lưu. Gửi lại sẽ dùng cùng nội dung và mã yêu cầu.</p>
        <code className="mes-uuid">{pending.requestId}</code>
      </div></div>}
      <div className="form-actions">
        {!guarded && <Button asChild variant="outline"><Link to={route}>Về danh sách</Link></Button>}
        <Button type="submit" disabled={save.isPending || !product || !manifest.count || Boolean(manifest.error)}>
          {save.isPending ? 'Đang lưu…' : pending ? 'Gửi lại yêu cầu tạo lệnh' : 'Lưu lệnh nháp'}
        </Button>
      </div>
    </form>
  </>
}
