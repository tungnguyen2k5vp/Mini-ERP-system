import { useMutation, useQuery } from '@tanstack/react-query'
import { Plus, Printer } from 'lucide-react'
import { useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { DataTable } from '../../components/data-table'
import { DocumentTimeline } from '../../components/document-workflow'
import { ErrorNotice, Loading } from '../../components/feedback'
import { UnitQuantity } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, json, type Page, type Profile } from '../../lib/api'
import { calendarDate, money } from '../../lib/format'
import { queryClient } from '../../lib/query'
import { useDebouncedValue } from '../../lib/use-debounced-value'
import { QuotationForm } from './quotation-form'
import { quoteStatuses, type QuoteDetail, type QuoteRow } from './types'

export { QuotationForm } from './quotation-form'
function Status({ value }: { value: number }) {
  return <span className={'badge ' + ([3, 4, 5, 6].includes(value) ? 'badge-good' : [7, 9, 10].includes(value) ? 'badge-neutral' : 'badge-warn')}>{quoteStatuses[value]}</span>
}

export function QuotationsPage({ profile }: { profile: Profile }) {
  const [text, setText] = useState(''), [page, setPage] = useState(1)
  const search = useDebouncedValue(text)
  const query = useQuery({ queryKey: ['quotations', search, page], queryFn: ({ signal }) =>
    api<Page<QuoteRow>>('/quotations?' + new URLSearchParams({ search, page: String(page), pageSize: '20' }), { signal }) })
  return <>
    <header className="page-heading"><div><h1>Báo giá bán hàng</h1><p className="page-description">Từ thỏa thuận với khách hàng đến đơn bán, giữ nguyên giá và điều kiện đã duyệt.</p></div>
      {profile.permissions.includes('Sales.Create') && <Button asChild><Link to="/bao-gia/moi"><Plus size={17} />Lập báo giá</Link></Button>}</header>
    <div className="table-toolbar"><label className="search-box"><span className="sr-only">Tìm báo giá</span><input type="search" maxLength={120}
      placeholder="Số báo giá hoặc tên khách hàng" value={text} onChange={event => { setText(event.target.value); setPage(1) }} /></label></div>
    <ErrorNotice error={query.error} />
    {query.isPending ? <Loading /> : query.data && <DataTable label="Danh sách báo giá" page={query.data} onPage={setPage} columns={[
      { accessorKey: 'number', header: 'Báo giá', cell: ({ row }) => <Link className="record-link" to={'/bao-gia/' + row.original.id}>{row.original.number}</Link> },
      { accessorKey: 'customerName', header: 'Khách hàng' },
      { accessorKey: 'status', header: 'Trạng thái', cell: ({ row }) => <Status value={row.original.status} /> },
      { accessorKey: 'validUntil', header: 'Hiệu lực đến', cell: ({ row }) => calendarDate(row.original.validUntil) },
      { accessorKey: 'netAmount', header: 'Giá trị (VND)', cell: ({ row }) => <span className="number">{money(row.original.netAmount)}</span> },
      { accessorKey: 'responsibleName', header: 'Phụ trách' },
    ]} />}
  </>
}

export function QuotationPage({ profile }: { profile: Profile }) {
  const { id } = useParams()
  return <QuotationContent key={id} id={id!} profile={profile} />
}

function QuotationContent({ id, profile }: { id: string; profile: Profile }) {
  const navigate = useNavigate()
  const query = useQuery({ queryKey: ['quotations', 'detail', id], queryFn: ({ signal }) => api<QuoteDetail>('/quotations/' + id, { signal }) })
  const [editing, setEditing] = useState<QuoteDetail | null>(null)
  const [reason, setReason] = useState('')
  const copyRequest = useRef<{ requestId: string; version: string } | null>(null)
  const copy = useMutation({ mutationFn: (version: string) => api<QuoteDetail>('/quotations/' + id + '/copy', json('POST', copyRequest.current ??= { requestId: crypto.randomUUID(), version })),
    onSuccess: result => { void queryClient.invalidateQueries({ queryKey: ['quotations'] }); void navigate('/bao-gia/' + result.quotation.id) } })
  const mutation = useMutation({
    mutationFn: ({ action, version }: { action: string; version: string }) => api<QuoteDetail | { order: { id: number } }>('/quotations/' + id + '/' + action, json('POST', { version, reason })),
    onSuccess: result => {
      void queryClient.invalidateQueries({ queryKey: ['quotations'] })
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      if ('order' in result) void navigate('/ban-hang/' + result.order.id)
      else { setReason(''); queryClient.setQueryData(['quotations', 'detail', id], result) }
    },
  })
  if (query.isPending) return <Loading />
  if (!query.data) return <ErrorNotice error={query.error} />
  const detail = query.data, quote = detail.quotation
  if (editing) return <QuotationForm profile={profile} initial={editing} onCancel={() => { setEditing(null); void query.refetch() }} />
  const create = profile.permissions.includes('Sales.Create'), approve = profile.permissions.includes('Sales.Approve')
  const actions = [
    { name: 'submit', label: 'Gửi duyệt', show: create && quote.status === 1 },
    { name: 'approve', label: 'Phê duyệt báo giá', show: approve && quote.status === 2 },
    { name: 'request-revision', label: 'Yêu cầu chỉnh sửa', show: approve && quote.status === 2 },
    { name: 'reject', label: 'Từ chối báo giá', show: approve && quote.status === 2 },
    { name: 'mark-sent', label: 'Ghi nhận đã gửi khách', show: create && quote.status === 3 },
    { name: 'accept', label: 'Khách hàng chấp nhận', show: create && quote.status === 4 },
    { name: 'convert', label: 'Tạo đơn bán từ báo giá', show: create && quote.status === 5 },
    { name: 'cancel', label: 'Hủy báo giá', show: profile.permissions.includes('Sales.Cancel') && ![6, 7, 10].includes(quote.status) },
  ].filter(action => action.show)
  return <>
    <Link className="back-link" to="/bao-gia">Quay lại báo giá</Link>
    <header className="page-heading"><div><h1>{quote.number}</h1><p className="page-description">{quote.customerName} · Phụ trách: {quote.responsibleName}</p></div>
      <div className="action-row"><Status value={quote.status} />{create && <Button variant="outline" disabled={copy.isPending} onClick={() => {
        if (window.confirm('Nhân bản thành báo giá nháp mới, áp dụng bảng giá hiện hành và duyệt lại?')) copy.mutate(quote.version)
      }}>Nhân bản báo giá</Button>}<Button variant="outline" onClick={() => window.print()}><Printer size={17} />In báo giá</Button></div></header>
    <ErrorNotice error={query.error ?? mutation.error ?? copy.error} />
    <section className="panel form-stack">
      <h2>Điều kiện báo giá</h2>
      <dl className="key-values">
        <div><dt>Phát hành</dt><dd>{calendarDate(quote.issueDate)}</dd></div>
        <div><dt>Có hiệu lực đến</dt><dd>{calendarDate(quote.validUntil)}</dd></div>
        <div><dt>Hạn thanh toán</dt><dd>{detail.paymentTermsDays} ngày từ khi giao hàng</dd></div>
        <div><dt>Địa chỉ giao hàng</dt><dd>{detail.deliveryAddress || 'Chưa ghi nhận'}</dd></div>
      </dl>
      {detail.commercialTerms && <p className="preserve-lines">{detail.commercialTerms}</p>}
      {detail.note && <p className="muted">{detail.note}</p>}
      {quote.salesOrderId && <Link className="record-link" to={'/ban-hang/' + quote.salesOrderId}>Mở đơn bán SO-{String(quote.salesOrderId).padStart(6, '0')}</Link>}
    </section>
    <section className="panel section-gap"><h2>Hàng hóa đã chốt</h2><div className="table-scroll desktop-price-lines" role="region" aria-label="Hàng hóa báo giá" tabIndex={0}>
      <table aria-label="Dòng hàng báo giá"><thead><tr><th>SKU / Sản phẩm</th><th>Đơn vị</th><th>Số lượng</th><th>Đơn giá</th><th>Chiết khấu</th><th>Thành tiền (VND)</th></tr></thead>
        <tbody>{detail.lines.map(line => <tr key={line.productId}><td>{line.sku}<br />{line.productName}</td><td>{line.unitName}</td>
          <td className="number"><UnitQuantity {...line} unitName={line.unitName} showUnitName={false} /></td><td className="number">{money(line.enteredUnitPrice ?? line.unitPrice)}<br /><small>{(line.enteredUnitPrice ?? line.unitPrice) !== line.referencePrice ? 'Sửa thủ công · ' : ''}{line.priceListId ? <Link className="text-link" to={'/bang-gia/' + line.priceListId}>{line.priceListCode}</Link> : line.priceSource ?? 'Giá đã lưu'}</small></td>
          <td className="number">{money(line.lineDiscount + line.documentDiscount)}</td><td className="number">{money(line.netAmount)}</td></tr>)}</tbody></table>
    </div><ul className="mobile-price-lines" aria-label="Hàng hóa báo giá trên điện thoại">{detail.lines.map(line => <li key={line.productId}>
      <strong>{line.sku}</strong><p>{line.productName}</p><dl className="key-values">
        <div><dt>Số lượng</dt><dd><UnitQuantity {...line} /></dd></div>
        <div><dt>Đơn giá</dt><dd>{money(line.enteredUnitPrice ?? line.unitPrice)} VND</dd></div>
        <div><dt>Nguồn giá</dt><dd>{(line.enteredUnitPrice ?? line.unitPrice) !== line.referencePrice && <span>Sửa thủ công · </span>}{line.priceListId ? <Link className="text-link" to={'/bang-gia/' + line.priceListId}>{line.priceListCode}</Link> : line.priceSource ?? 'Giá đã lưu'}</dd></div>
        <div><dt>Chiết khấu</dt><dd>{money(line.lineDiscount + line.documentDiscount)} VND</dd></div>
        <div><dt>Thành tiền</dt><dd><strong>{money(line.netAmount)} VND</strong></dd></div>
      </dl></li>)}</ul><dl className="quote-total"><div><dt>Trước chiết khấu</dt><dd>{money(quote.grossAmount)} VND</dd></div>
      <div><dt>Chiết khấu dòng</dt><dd>{money(detail.lineDiscount)} VND</dd></div>
      <div><dt>Chiết khấu chứng từ</dt><dd>{money(detail.documentDiscount)} VND</dd></div>
      <div><dt>Tổng thanh toán</dt><dd><strong>{money(quote.netAmount)} VND</strong></dd></div></dl></section>
    {(actions.length > 0 || create && [1, 8].includes(quote.status)) && <section className="panel form-stack section-gap no-print"><h2>Bước tiếp theo</h2>
      <p className="muted">Ghi nhận gửi hoặc chấp nhận chỉ cập nhật trạng thái; hệ thống không tự gửi email. Đơn bán tạo từ báo giá vẫn cần duyệt và kiểm tra tín dụng.</p>
      <div className="field"><label htmlFor="quote-reason">Lý do / ghi chú xét duyệt</label><input id="quote-reason" maxLength={300} value={reason} onChange={event => setReason(event.target.value)} /></div>
      <div className="action-row">
        {create && [1, 8].includes(quote.status) && <Button variant="outline" disabled={mutation.isPending} onClick={() => setEditing(detail)}>Sửa báo giá</Button>}
        {actions.map(action => <Button key={action.name} variant={action.name === 'convert' || action.name === 'submit' ? 'primary' : 'outline'} disabled={mutation.isPending}
          onClick={() => { if (window.confirm(action.label + '?')) mutation.mutate({ action: action.name, version: quote.version }) }}>{action.label}</Button>)}
      </div>
    </section>}
    <DocumentTimeline title="Lịch sử báo giá" history={detail.history} />
  </>
}
