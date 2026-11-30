import { useMutation } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useRef, useState, type FormEvent } from 'react'
import { Link, useBeforeUnload, useNavigate } from 'react-router'
import { ConflictNotice } from '../../components/document-workflow'
import { ErrorNotice, Loading } from '../../components/feedback'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { amountAtFactor, ProductUnitSelect, UnitPriceBasis } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, json } from '../../lib/api'
import { money } from '../../lib/format'
import { queryClient } from '../../lib/query'
import { orderBase as base, useOrderOptions } from './order-options'
import type { Detail } from './orders'

const blankLine = () => ({ key: crypto.randomUUID(), label: '', productId: '', unitId: '', unitName: '', unitFactor: 1, quantity: 1, unitPrice: 0 })

export function OrderForm({ kind, initial, onSaved, onReload }: { kind: number; initial?: Detail; onSaved?: () => void; onReload?: () => void }) {
  const navigate = useNavigate()
  const request = useRef({ id: crypto.randomUUID(), signature: '' })
  const [dirty, setDirty] = useState(false)
  useBeforeUnload((e) => {
    if (dirty) {
      e.preventDefault()
      e.returnValue = true
    }
  })
  const [lines, setLines] = useState(initial?.lines.map(l => ({ ...blankLine(), label: l.sku + ' · ' + l.productName,
    productId: l.productId, unitId: l.selectedUnitId ?? '', unitName: l.unitName ?? '',
    unitFactor: l.unitFactor ?? 1, quantity: l.enteredQuantity ?? l.quantity, unitPrice: l.enteredUnitPrice ?? l.unitPrice ?? 0 })) ?? [blankLine()])
  const options = useOrderOptions(kind)
  const partners = { ...options, data: options.data?.partners }
  const warehouses = { ...options, data: options.data?.warehouses }
  const save = useMutation({
    mutationFn: (value: object) => api<Detail>(initial ? '/orders/' + initial.order.id : '/orders', json(initial ? 'PUT' : 'POST', value)),
    onSuccess: (result) => {
      setDirty(false)
      onSaved?.()
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      void navigate(base(kind) + '/' + result.order.id)
    },
  })
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    const body = {
      partnerId: form.get('partnerId'),
      warehouseId: form.get('warehouseId'),
      note: form.get('note'),
      expectedDate: form.get('expectedDate') || null,
      lines: lines.map(({ productId, quantity, unitPrice, unitId }) => ({ productId, quantity, unitPrice, unitId: unitId || undefined })),
    }
    const signature = JSON.stringify(body)
    if (request.current.signature !== signature)
      request.current = { id: crypto.randomUUID(), signature }
    save.mutate(initial ? { ...body, version: initial.order.version } : { ...body, kind, requestId: request.current.id })
  }
  return (
    <>
      <Link className="back-link" to={base(kind)}>
        Quay lại danh sách
      </Link>
      <header className="page-heading">
        <div>
          <h1>{initial ? 'Sửa đơn' : 'Lập đơn'} {kind === 1 ? 'mua' : 'bán'} hàng</h1>
          <p className="page-description">Đơn nháp chưa tác động đến tồn kho hoặc công nợ.</p>
        </div>
      </header>
      <ErrorNotice error={partners.error ?? warehouses.error} />
      {partners.isPending || warehouses.isPending ? (
        <Loading />
      ) : (
        <form className="panel" onChange={() => setDirty(true)} onSubmit={submit}>
          <fieldset className="form-stack" disabled={save.isPending}>
            <div className="form-grid">
              <div className="field">
                <label htmlFor="order-partner">{kind === 1 ? 'Nhà cung cấp' : 'Khách hàng'}</label>
                <select id="order-partner" name="partnerId" defaultValue={initial?.order.partnerId} required>
                  <option value="">Chọn đối tác</option>
                  {partners.data
                    ?.filter((p) => p.isActive)
                    .map((p) => (
                      <option key={p.id} value={p.id}>
                        {p.name}
                      </option>
                    ))}
                </select>
              </div>
              <div className="field">
                <label htmlFor="order-warehouse">Kho thực hiện</label>
                <select id="order-warehouse" name="warehouseId" defaultValue={initial?.order.warehouseId} required>
                  <option value="">Chọn kho</option>
                  {warehouses.data?.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </div>
              <div className="field">
                <label htmlFor="order-note">Ghi chú</label>
                <input id="order-note" name="note" maxLength={300} defaultValue={initial?.note ?? ''} />
              </div>
              <div className="field"><label htmlFor="order-expected">Ngày dự kiến</label><input id="order-expected" name="expectedDate" type="date" defaultValue={initial?.order.expectedDate?.slice(0, 10) ?? ''} />
              </div>
            </div>
            <fieldset className="stock-lines">
              <legend>Hàng hóa</legend>
              {lines.map((line, i) => (
                <div className="stock-line" key={line.key}>
                  <div className="field stock-line-product">
                    <label htmlFor={'ol-product-' + i}>Sản phẩm {i + 1}</label>
                    <ProductAutocomplete id={'ol-product-' + i} value={line.productId}
                      initialLabel={line.label} endpoint={'/orders/product-search?kind=' + kind}
                      excludedIds={lines.map(item => item.productId)} onChange={product => {
                        setDirty(true)
                        setLines(lines.map((item, index) => index === i ? { ...item,
                          productId: product?.id ?? '', label: product ? product.sku + ' · ' + product.name : '',
                          unitId: product?.unitId ?? '', unitName: product?.unitName ?? '', unitFactor: 1,
                          unitPrice: product ? (kind === 1 ? product.purchasePrice ?? 0 : product.salePrice) : item.unitPrice,
                        } : item))
                      }} />
                  </div>
                  <ProductUnitSelect id={'ol-unit-' + i} label={'Đơn vị dòng ' + (i + 1)} productId={line.productId} value={line.unitId}
                    canRefresh={!initial?.lines.some(l => l.productId === line.productId && l.selectedUnitId === line.unitId)}
                    historical={line.unitName ? { unitId: line.unitId, factor: line.unitFactor, name: line.unitName } : undefined}
                    onChange={unit => {
                      setDirty(true)
                      setLines(previous => previous.map(item => item.key === line.key ? { ...item,
                        unitId: unit?.unitId ?? '', unitName: unit?.name ?? '', unitFactor: unit?.factor ?? 1,
                        unitPrice: amountAtFactor(item.unitPrice, item.unitFactor, unit?.factor ?? 1),
                      } : item))
                    }} />
                  <div className="field">
                    <label htmlFor={'ol-qty-' + i}>Số lượng</label>
                    <input
                      id={'ol-qty-' + i}
                      type="number"
                      min="0.0001"
                      max="999999999"
                      step="0.0001"
                      required
                      value={Number.isFinite(line.quantity) ? line.quantity : ''}
                      onChange={(e) =>
                        setLines(
                          lines.map((l, j) =>
                            j === i ? { ...l, quantity: e.target.valueAsNumber } : l,
                          ),
                        )
                      }
                    />
                  </div>
                  <div className="field">
                    <label htmlFor={'ol-price-' + i}>Đơn giá (VND)</label>
                    <input
                      id={'ol-price-' + i}
                      aria-describedby={'ol-price-basis-' + i}
                      type="number"
                      min="0"
                      max="999999999999"
                      step="0.0001"
                      required
                      value={Number.isFinite(line.unitPrice) ? line.unitPrice : ''}
                      onChange={(e) =>
                        setLines(
                          lines.map((l, j) =>
                            j === i ? { ...l, unitPrice: e.target.valueAsNumber } : l,
                          ),
                        )
                      }
                    />
                    <UnitPriceBasis id={'ol-price-basis-' + i} productId={line.productId} unitId={line.unitId} unitName={line.unitName} />
                  </div>
                  <Button
                    type="button"
                    variant="ghost"
                    className="icon-button"
                    disabled={lines.length === 1}
                    aria-label={'Xóa dòng ' + (i + 1)}
                    onClick={() => { setDirty(true); setLines(lines.filter((_, j) => j !== i)) }}
                  >
                    <Trash2 size={17} />
                  </Button>
                </div>
              ))}
            </fieldset>
            <div>
              <Button
                type="button"
                variant="outline"
                disabled={lines.length >= 50}
                onClick={() => { setDirty(true); setLines([...lines, blankLine()]) }}
              >
                <Plus size={17} /> Thêm dòng
              </Button>
            </div>
            <div className="document-total">
              Giá trị tạm tính{' '}
              <strong>
                {money(lines.reduce((n, l) => n + (l.quantity * l.unitPrice || 0), 0))} VND
              </strong>
            </div>
            <ErrorNotice error={save.error} />
            {save.error && initial && <ConflictNotice onReload={() => onReload?.()} /> }
            <div className="form-actions">
              <Button type="button" variant="outline" onClick={() => {
                if (!dirty || window.confirm('Bỏ thay đổi chưa lưu?')) {
                  if (onSaved) onSaved()
                  else void navigate(base(kind))
                }
              }}>Hủy</Button>
              <Button disabled={save.isPending}>
                {save.isPending ? 'Đang lưu…' : 'Lưu đơn nháp'}
              </Button>
            </div>
          </fieldset>
        </form>
      )}
    </>
  )
}
