import { useMutation, useQuery } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useBeforeUnload, useBlocker, useNavigate } from 'react-router'
import { ConflictNotice } from '../../components/document-workflow'
import { ErrorNotice, Loading } from '../../components/feedback'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { amountAtFactor, ProductUnitSelect, UnitPriceBasis } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Profile } from '../../lib/api'
import { businessDate, money } from '../../lib/format'
import { queryClient } from '../../lib/query'
import { useDebouncedValue } from '../../lib/use-debounced-value'
import { useOrderOptions } from '../orders/order-options'
import type { QuoteDetail } from './types'

const blank = () => ({ key: crypto.randomUUID(), productId: '', label: '', unitId: '', unitName: '', unitFactor: 1,
  quantity: 1, unitPrice: 0, manual: false, refreshPrice: false, discountPercent: 0, discountAmount: 0 })
type PricePreview = { totals: { netAmount: number }; lines: {
  productId: string; unitId: string; unitPrice: number; referencePrice: number; unitFactor: number
  priceListCode: string | null; priceSource: string | null; pricingToken: string
}[] }

export function QuotationForm({ profile, initial, onCancel }: { profile: Profile; initial?: QuoteDetail; onCancel?: () => void }) {
  const navigate = useNavigate()
  const options = useOrderOptions(2)
  const [dirty, setDirty] = useState(false)
  const saved = useRef(false)
  const blocker = useBlocker(() => dirty && !saved.current)
  useEffect(() => {
    if (blocker.state === 'blocked') {
      if (window.confirm('Bỏ nội dung báo giá chưa lưu và rời trang?')) blocker.proceed()
      else blocker.reset()
    }
  }, [blocker])
  const request = useRef({ id: crypto.randomUUID(), signature: '' })
  const [lines, setLines] = useState(initial?.lines.map(line => ({ key: crypto.randomUUID(), productId: line.productId,
    label: line.sku + ' · ' + line.productName, unitId: line.selectedUnitId ?? '', unitName: line.unitName, unitFactor: line.unitFactor,
    quantity: line.enteredQuantity ?? line.quantity, unitPrice: line.enteredUnitPrice ?? line.unitPrice,
    manual: (line.enteredUnitPrice ?? line.unitPrice) !== line.referencePrice, refreshPrice: false,
    discountPercent: line.discountPercent, discountAmount: line.discountAmount })) ?? [blank()])
  const [customerId, setCustomerId] = useState(initial?.quotation.customerId ?? '')
  const [issueDate, setIssueDate] = useState(initial?.quotation.issueDate ?? businessDate())
  const [discountPercent, setDiscountPercent] = useState(initial?.discountPercent ?? 0)
  const [discountAmount, setDiscountAmount] = useState(initial?.discountAmount ?? 0)
  const terms = JSON.stringify({ lines: lines.map(({ productId, quantity, unitPrice, unitId, manual, refreshPrice, discountPercent, discountAmount }) =>
    ({ productId, quantity, unitId: unitId || undefined, unitPrice: manual ? unitPrice : null, refreshPrice, discountPercent, discountAmount })), discountPercent, discountAmount,
    customerId, issueDate, ...(initial ? { quotationId: initial.quotation.id, version: initial.quotation.version } : {}) })
  const debounced = useDebouncedValue(terms, 350)
  const preview = useQuery({
    queryKey: ['quotation-preview', debounced],
    queryFn: ({ signal }) => api<PricePreview>(
      '/quotations/preview', { ...json('POST', JSON.parse(debounced) as unknown), signal }),
    enabled: Boolean(customerId && issueDate) && lines.every(line => Boolean(line.productId) && line.quantity > 0 && Number.isFinite(line.unitPrice)),
    retry: false, refetchOnWindowFocus: false, staleTime: Infinity,
  })
  const save = useMutation({
    mutationFn: (body: object) => api<QuoteDetail>(initial ? '/quotations/' + initial.quotation.id : '/quotations', json(initial ? 'PUT' : 'POST', body)),
    onSuccess: result => { saved.current = true; setDirty(false); void queryClient.invalidateQueries({ queryKey: ['quotations'] });
      void navigate('/bao-gia/' + result.quotation.id); onCancel?.() },
  })
  useBeforeUnload(event => { if (dirty && !save.isSuccess) { event.preventDefault(); event.returnValue = true } })
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    if (!preview.data || terms !== debounced || preview.isFetching || preview.isError) return
    const values = JSON.parse(terms) as { lines: object[] }
    const body = { ...values, lines: values.lines.map((line, index) => ({ ...line,
      expectedUnitPrice: preview.data.lines[index]!.unitPrice, expectedUnitId: preview.data.lines[index]!.unitId,
      expectedPricingToken: preview.data.lines[index]!.pricingToken })),
      customerId, warehouseId: data.get('warehouseId'),
      issueDate, validUntil: data.get('validUntil'), deliveryAddress: data.get('deliveryAddress'),
      paymentTermsDays: Number(data.get('paymentTermsDays')), note: data.get('note'), commercialTerms: data.get('commercialTerms'),
      ...(initial ? { version: initial.quotation.version } : {}) }
    const signature = JSON.stringify({ ...body, lines: values.lines })
    if (request.current.signature !== signature) request.current = { id: crypto.randomUUID(), signature }
    save.mutate({ ...body, requestId: request.current.id })
  }
  if (options.isPending) return <Loading />
  return <>
    <header className="page-heading"><div><h1>{initial ? 'Sửa báo giá' : 'Lập báo giá'}</h1>
      <p className="page-description">Chốt giá, chiết khấu và thời hạn với khách hàng. Báo giá chưa tác động đến tồn kho hoặc công nợ.</p></div></header>
    <ErrorNotice error={options.error} />
    <form className="panel form-stack" onSubmit={submit} onChange={() => setDirty(true)}>
      <fieldset disabled={save.isPending} className="form-stack">
        <div className="form-grid">
          <div className="field"><label htmlFor="quote-customer">Khách hàng</label><select id="quote-customer" name="customerId" required value={customerId} onChange={event => setCustomerId(event.target.value)}>
            <option value="">Chọn khách hàng</option>{options.data?.partners.filter(p => p.isActive || p.id === initial?.quotation.customerId).map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select></div>
          <div className="field"><label htmlFor="quote-warehouse">Kho thực hiện</label><select id="quote-warehouse" name="warehouseId" required defaultValue={initial?.warehouseId}>
            <option value="">Chọn kho</option>{options.data?.warehouses.map(w => <option key={w.id} value={w.id}>{w.name}</option>)}
          </select></div>
          <div className="field"><label htmlFor="quote-issued">Ngày phát hành</label><input id="quote-issued" name="issueDate" type="date" required value={issueDate} onChange={event => setIssueDate(event.target.value)} /></div>
          <div className="field"><label htmlFor="quote-until">Có hiệu lực đến</label><input id="quote-until" name="validUntil" type="date" required defaultValue={initial?.quotation.validUntil ?? businessDate()} /></div>
          <div className="field"><label htmlFor="quote-address">Địa chỉ giao hàng</label><input id="quote-address" name="deliveryAddress" maxLength={250} defaultValue={initial?.deliveryAddress ?? ''} /></div>
          <div className="field"><label htmlFor="quote-payment">Hạn thanh toán (ngày)</label><input id="quote-payment" name="paymentTermsDays" type="number" min="0" max="365" step="1" required defaultValue={initial?.paymentTermsDays ?? 0} /></div>
        </div>
        <fieldset className="stock-lines"><legend>Hàng hóa và chiết khấu</legend>
          {lines.map((line, index) => {
            const priced = terms === debounced && !preview.isError ? preview.data?.lines.find(p => p.productId === line.productId) : undefined
            return <div key={line.key} className="quotation-line">
            <div className="form-grid col-span-full"><div className="field"><label htmlFor={'quote-product-' + line.key}>Sản phẩm {index + 1}</label>
              <ProductAutocomplete id={'quote-product-' + line.key} value={line.productId} initialLabel={line.label}
                endpoint="/orders/product-search?kind=2" excludedIds={lines.map(l => l.productId)} onChange={product => {
                  setDirty(true); setLines(lines.map((row, i) => i === index ? { ...row, productId: product?.id ?? '',
                    label: product ? product.sku + ' · ' + product.name : '', unitPrice: product?.salePrice ?? row.unitPrice,
                    unitId: product?.unitId ?? '', unitName: product?.unitName ?? '', unitFactor: 1, manual: false, refreshPrice: true } : row))
                }} /></div>
              <ProductUnitSelect id={'quote-unit-' + line.key} label={'Đơn vị dòng ' + (index + 1)} productId={line.productId} value={line.unitId}
                historical={line.unitName ? { unitId: line.unitId, factor: line.unitFactor, name: line.unitName } : undefined}
                onChange={unit => {
                  setDirty(true)
                  setLines(previous => previous.map(row => row.key === line.key ? { ...row,
                    unitId: unit?.unitId ?? '', unitName: unit?.name ?? '', unitFactor: unit?.factor ?? 1,
                    unitPrice: amountAtFactor(priced?.referencePrice ?? row.unitPrice, priced?.unitFactor ?? row.unitFactor, unit?.factor ?? 1),
                    manual: false, refreshPrice: true,
                  } : row))
                }} />
            </div>
            <div className="quotation-line-values">{([
              ['quantity', 'Số lượng', .0001, 999_999_999_999, .0001], ['unitPrice', 'Đơn giá (VND)', 0, 999_999_999_999, .0001],
              ['discountPercent', 'Chiết khấu dòng (%)', 0, 100, .01], ['discountAmount', 'Chiết khấu dòng (VND)', 0, 999_999_999_999, .01],
            ] as const).map(([field, label, min, max, step]) => <div className="field" key={field}>
              <label htmlFor={field + '-' + line.key}>{label}</label><input id={field + '-' + line.key} type="number" min={min} max={max} step={step}
                aria-describedby={field === 'unitPrice' ? 'quote-price-basis-' + line.key : undefined}
                required disabled={field === 'unitPrice' && !profile.permissions.includes('Pricing.OverridePrice')}
                value={field === 'unitPrice' && !line.manual ? priced?.unitPrice ?? line.unitPrice : Number.isFinite(line[field]) ? line[field] : ''}
                onChange={event => setLines(lines.map((row, i) => i === index ? { ...row, [field]: event.target.valueAsNumber,
                  manual: field === 'unitPrice' || (row.manual && (field !== 'quantity' || profile.permissions.includes('Pricing.OverridePrice'))) } : row))} />
              {field === 'unitPrice' && <UnitPriceBasis id={'quote-price-basis-' + line.key} productId={line.productId}
                unitId={line.unitId} unitName={line.unitName} />}
            </div>)}</div>
            {line.productId && <div className="quotation-price-source"><p className="muted">{line.manual ? 'Giá sửa thủ công' : 'Giá tự động'} · {priced?.priceListCode ?? priced?.priceSource ?? 'Đang xác định bảng giá'}</p>
              <Button type="button" variant="ghost" onClick={() => { setDirty(true); setLines(lines.map((row, i) => i === index ? { ...row, manual: false, refreshPrice: true } : row)); void preview.refetch() }}>Dùng giá hiện hành</Button></div>}
            <Button type="button" className="icon-button" variant="ghost" aria-label={'Xóa dòng ' + (index + 1)} disabled={lines.length === 1}
              onClick={() => { setDirty(true); setLines(lines.filter((_, i) => i !== index)) }}><Trash2 size={17} /></Button>
          </div>})}
        </fieldset>
        <div><Button type="button" variant="outline" disabled={lines.length >= 50} onClick={() => { setDirty(true); setLines([...lines, blank()]) }}><Plus size={17} />Thêm dòng</Button></div>
        <div className="form-grid">
          <div className="field"><label htmlFor="quote-discount-percent">Chiết khấu chứng từ (%)</label><input id="quote-discount-percent" type="number" required min="0" max="100" step=".01" value={discountPercent} onChange={event => setDiscountPercent(event.target.valueAsNumber)} /></div>
          <div className="field"><label htmlFor="quote-discount-amount">Chiết khấu chứng từ (VND)</label><input id="quote-discount-amount" type="number" required min="0" max="999999999999" step=".01" value={discountAmount} onChange={event => setDiscountAmount(event.target.valueAsNumber)} /></div>
          <div className="field"><label htmlFor="quote-note">Ghi chú</label><textarea id="quote-note" name="note" maxLength={300} defaultValue={initial?.note ?? ''} /></div>
          <div className="field"><label htmlFor="quote-terms">Điều kiện thương mại</label><textarea id="quote-terms" name="commercialTerms" maxLength={1000} defaultValue={initial?.commercialTerms ?? ''} /></div>
        </div>
        <p className="muted">Tính chiết khấu phần trăm trước, số tiền sau; chiết khấu chứng từ áp dụng trên tổng sau chiết khấu dòng. Mức trên 10% cần duyệt ngoại lệ.</p>
        <ErrorNotice error={preview.error ?? save.error} />
        {preview.data && terms === debounced && <div className="document-total" role="status">Tổng sau chiết khấu <strong>{money(preview.data.totals.netAmount)} VND</strong></div>}
        {preview.isFetching && <p className="muted" role="status">Đang tính giá trị báo giá…</p>}
        {(preview.isError || save.error instanceof ApiError && save.error.problem.code === 'pricing_changed') && <Button type="button" variant="outline" onClick={() => { save.reset(); void preview.refetch() }}>Tính lại báo giá</Button>}
        {save.error instanceof ApiError && save.error.status === 409 && save.error.problem.code === 'stale_version' && initial && <ConflictNotice onReload={() => { saved.current = true; onCancel?.() }} />}
        <div className="form-actions"><Button type="button" variant="outline" onClick={() => { if (!dirty || window.confirm('Bỏ thay đổi chưa lưu?')) {
          saved.current = true; if (onCancel) onCancel(); else void navigate('/bao-gia')
        } }}>Hủy</Button><Button type="submit" disabled={save.isPending || preview.isFetching || preview.isError || !preview.data || terms !== debounced || !lines.every(line => line.productId)}>{save.isPending ? 'Đang lưu…' : 'Lưu báo giá nháp'}</Button></div>
      </fieldset>
    </form>
  </>
}
