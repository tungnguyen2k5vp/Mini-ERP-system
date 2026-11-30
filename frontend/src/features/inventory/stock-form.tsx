import { ConflictNotice } from '../../components/document-workflow'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { useFieldArray, useForm, useWatch } from 'react-hook-form'
import { useBeforeUnload, useNavigate } from 'react-router'
import { z } from 'zod'
import { ErrorNotice, Loading } from '../../components/feedback'
import { BarcodeScanner, type BarcodeScan } from '../../components/barcode-scanner'
import { Button } from '../../components/ui/button'
import { api, json } from '../../lib/api'
import { queryClient } from '../../lib/query'
import { useLookupOptions } from '../catalog/listing'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { amountAtFactor, ProductUnitSelect, UnitPriceBasis } from '../../components/product-unit-select'
import { LotEditor, lotInputsMatch, lotTrackingPath, stockLotMode, type LotTrackingStatus } from '../lots/lot-editor'
import type { StockDetail } from './inventory'

const schema = (kind: number, editing = false) => z.object({
  warehouseId: z.uuid('Chọn kho.'),
  destinationId: z.string(),
  note: z.string().max(300),
  lines: z.array(z.object({
    productId: z.uuid('Chọn sản phẩm.'),
    unitId: z.string(),
    unitName: z.string(),
    unitFactor: z.number(),
    barcode: z.string().optional(),
    label: z.string().optional(),
    quantity: z.number('Nhập số lượng.').min(-999_999_999_999).max(999_999_999_999),
    unitCost: z.number('Nhập giá vốn.').min(0).max(999_999_999_999).optional(),
    lots: z.array(z.object({ lotCode: z.string(), quantity: z.number().nullable(),
      manufactureDate: z.string().nullable().optional(), expiryDate: z.string().nullable().optional(),
    })).optional(),
  })).min(1).max(50),
}).superRefine((value, ctx) => {
  if (kind === 3 && (!value.destinationId || value.destinationId === value.warehouseId)) {
    ctx.addIssue({ code: 'custom', path: ['destinationId'], message: 'Chọn kho đích khác kho nguồn.' })
  }
  if ((kind === 4 || kind === 5) && !value.note.trim()) {
    ctx.addIssue({ code: 'custom', path: ['note'], message: 'Nhập lý do điều chỉnh hoặc kiểm kê.' })
  }
  value.lines.forEach((line, index) => {
    if ((kind === 4 && line.quantity === 0) || (kind === 5 && line.quantity < 0) ||
        (kind <= 3 && line.quantity <= 0)) {
      ctx.addIssue({ code: 'custom', path: ['lines', index, 'quantity'], message: 'Số lượng chưa phù hợp với loại phiếu.' })
    }
    if (kind === 1 && !editing && line.unitCost === undefined) {
      ctx.addIssue({ code: 'custom', path: ['lines', index, 'unitCost'], message: 'Nhập giá vốn hàng nhập.' })
    }
    if (value.lines.findIndex(previous => previous.productId === line.productId) !== index) {
      ctx.addIssue({ code: 'custom', path: ['lines', index, 'productId'], message: 'Sản phẩm đã có trên phiếu.' })
    }
    const mode = stockLotMode(kind)
    const tracked = queryClient.getQueryData<LotTrackingStatus>([lotTrackingPath(line.productId)])?.isEnabled
    const needsLots = tracked && mode !== 'automatic' && (mode !== 'count' || line.quantity !== 0)
    if ((line.lots?.length || needsLots) && !lotInputsMatch(line.lots ?? [], line.quantity * line.unitFactor, mode)) {
      ctx.addIssue({ code: 'custom', path: ['lines', index, 'lots'], message: 'Kiểm tra mã lô, ngày và tổng số lượng theo đơn vị cơ sở.' })
    }
  })
})

type StockInput = z.infer<ReturnType<typeof schema>>
const blankLine = { productId: '', unitId: '', unitName: '', unitFactor: 1, quantity: 1, unitCost: undefined }

export function StockForm({ initial, onSaved, onReload, canEditCost = true }: { initial?: StockDetail; onSaved?: () => void; onReload?: () => void; canEditCost?: boolean }) {
  const [requestId] = useState(() => crypto.randomUUID())
  const [kind, setKind] = useState(initial?.document.kind ?? 1)
  const [recount, setRecount] = useState(false)
  const navigate = useNavigate()
  const warehouses = useLookupOptions('warehouses')
  const form = useForm<StockInput>({
    resolver: zodResolver(schema(kind, Boolean(initial))),
    defaultValues: initial ? { warehouseId: initial.document.warehouseId, destinationId: initial.destinationId ?? '', note: initial.note ?? '',
      lines: initial.lines.map(line => ({ productId: line.productId, unitId: line.unitId ?? '', unitName: line.unitName ?? '',
        unitFactor: line.unitFactor ?? 1, quantity: line.enteredQuantity ?? line.quantity, unitCost: line.enteredUnitCost ?? line.unitCost ?? undefined,
        lots: line.lots?.map(({ lotCode, quantity, manufactureDate, expiryDate }) => ({ lotCode, quantity, manufactureDate, expiryDate })) })) }
      : { warehouseId: '', destinationId: '', note: '', lines: [blankLine] },
  })
  const warehouseId = useWatch({ control: form.control, name: 'warehouseId' })
  const values = useWatch({ control: form.control, name: 'lines' })
  const lines = useFieldArray({ control: form.control, name: 'lines' })
  const { errors, isDirty } = form.formState
  const dirty = isDirty || kind !== 1
  const save = useMutation({
    mutationFn: (value: StockInput) => api<StockDetail>(initial ? '/inventory/documents/' + initial.document.id : '/inventory/documents', json(initial ? 'PUT' : 'POST', {
      ...value, ...(initial ? { version: initial.document.version, recount } : { requestId, kind }), destinationId: kind === 3 ? value.destinationId : null,
      lines: value.lines.map(({ productId, quantity, unitId, unitCost, barcode, lots }) => ({ productId, quantity, unitId: unitId || undefined,
        barcode: barcode || undefined, lots: lots?.length ? lots : undefined,
        unitCost: !canEditCost || kind === 2 || kind === 3 ? null : unitCost ?? null })),
    })),
    onSuccess: result => {
      onSaved?.()
      form.reset()
      void queryClient.invalidateQueries({ queryKey: ['inventory', 'documents'] })
      queryClient.setQueryData(['inventory', 'document', String(result.document.id)], result)
      void navigate('/ton-kho/chung-tu/' + result.document.id, { replace: true })
    },
  })
  useBeforeUnload(event => {
    if (dirty && !save.isSuccess) { event.preventDefault(); event.returnValue = true }
  })

  const costEditable = canEditCost && (kind === 1 || kind === 4 || kind === 5)
  function applyScan(scan: BarcodeScan) {
    const current = form.getValues('lines')
    const index = current.findIndex(line => line.productId === scan.productId)
    const saved = current[index]
    if (saved) {
      if ((saved.unitId || scan.baseUnitId) !== scan.unitId || saved.unitFactor !== scan.unitFactor)
        throw new Error(scan.sku + ' đã có trên phiếu với quy cách khác. Chọn đơn vị trên dòng hàng rồi quét lại.')
      form.setValue(`lines.${index}.quantity`, (Number.isFinite(saved.quantity) ? saved.quantity : 0) + 1, { shouldDirty: true, shouldValidate: true })
      form.setValue(`lines.${index}.unitId`, scan.unitId, { shouldDirty: true })
      form.setValue(`lines.${index}.barcode`, scan.code, { shouldDirty: true })
    } else {
      const line = { ...blankLine, productId: scan.productId, unitId: scan.unitId, unitName: scan.unitName,
        unitFactor: scan.unitFactor, barcode: scan.code, label: scan.sku + ' · ' + scan.productName }
      const blank = current.findIndex(row => !row.productId)
      if (blank >= 0) lines.update(blank, line)
      else if (current.length < 50) lines.append(line, { shouldFocus: false })
      else throw new Error('Phiếu đã có 50 dòng hàng. Xóa dòng hoặc lập phiếu mới.')
    }
    return '+1 ' + scan.unitName + ' · ' + scan.sku
  }

  return <>
    <header className="page-heading"><div><h1>{initial ? 'Sửa phiếu nháp' : 'Lập phiếu kho'}</h1>
      <p className="page-description">Phiếu nháp chỉ tác động đến tồn kho sau khi ghi sổ.</p></div></header>
    <ErrorNotice error={warehouses.error} />
    {warehouses.isPending ? <Loading /> : <form className="panel form-stack"
      noValidate onSubmit={form.handleSubmit(value => save.mutate(value))}>
      <fieldset disabled={save.isPending} className="form-stack"><div className="form-grid">
        <div className="field">
          <label htmlFor="stock-kind">Loại phiếu</label>
          <select id="stock-kind" disabled={Boolean(initial) || save.isPending} value={kind} onChange={event => {
            const nextKind = Number(event.target.value)
            if (form.getValues('lines').some(line => line.lots?.length)) {
              if (!window.confirm('Đổi loại phiếu sẽ xóa các dòng lô đã nhập. Tiếp tục đổi?')) return
              form.getValues('lines').forEach((_, index) => form.setValue(`lines.${index}.lots`, [], { shouldDirty: true }))
            }
            setKind(nextKind)
          }}>
            <option value="1">Nhập kho</option><option value="2">Xuất kho</option><option value="3">Chuyển kho</option>
            <option value="4">Điều chỉnh</option><option value="5">Kiểm kê</option>
          </select>
        </div>
        <div className="field">
          <label htmlFor="stock-warehouse">{kind === 3 ? 'Kho nguồn' : 'Kho'}</label>
          <select id="stock-warehouse" aria-invalid={Boolean(errors.warehouseId)} {...form.register('warehouseId')}>
            <option value="">Chọn kho</option>
            {warehouses.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}
          </select>
          {errors.warehouseId && <p className="field-error" role="alert">{errors.warehouseId.message}</p>}
        </div>
        {kind === 3 && <div className="field">
          <label htmlFor="stock-destination">Kho đích</label>
          <select id="stock-destination" aria-invalid={Boolean(errors.destinationId)} {...form.register('destinationId')}>
            <option value="">Chọn kho đích</option>
            {warehouses.data?.filter(row => row.id !== warehouseId).map(row => <option key={row.id} value={row.id}>{row.name}</option>)}
          </select>
          {errors.destinationId && <p className="field-error" role="alert">{errors.destinationId.message}</p>}
        </div>}
        <div className="field"><label htmlFor="stock-note">Ghi chú</label>
          <input id="stock-note" maxLength={300} aria-invalid={Boolean(errors.note)} {...form.register('note')} />
          {errors.note && <p className="field-error" role="alert">{errors.note.message}</p>}
        </div>
      </div>
      <fieldset className="stock-lines">
        <legend>Hàng hóa</legend>
        {(kind === 1 || kind === 2 || kind === 5) && <BarcodeScanner context="inventory" onScan={applyScan} />}
        {lines.fields.map((line, index) => {
          const error = errors.lines?.[index]
          const current = values?.[index] ?? line
          const original = initial?.lines.find(saved => saved.productId === line.productId)
          return <div key={line.id} className="min-w-0">
            <div className="stock-line">
            <div className="field stock-line-product">
              <label htmlFor={'product-' + line.id}>Sản phẩm {index + 1}</label>
              <ProductAutocomplete id={'product-' + line.id} value={current.productId}
                initialLabel={line.label ?? (original ? original.sku + ' · ' + original.productName : '')}
                endpoint="/inventory/product-search" invalid={Boolean(error?.productId)}
                onChange={selected => {
                  form.setValue(`lines.${index}.productId`, selected?.id ?? '', { shouldDirty: true, shouldValidate: true })
                  form.setValue(`lines.${index}.unitId`, selected?.unitId ?? '', { shouldDirty: true })
                  form.setValue(`lines.${index}.unitName`, selected?.unitName ?? '')
                  form.setValue(`lines.${index}.unitFactor`, 1)
                  form.setValue(`lines.${index}.barcode`, '')
                  form.setValue(`lines.${index}.lots`, [], { shouldDirty: true })
                  if (selected && kind === 1 && canEditCost) form.setValue(`lines.${index}.unitCost`, selected.purchasePrice ?? undefined, { shouldDirty: true })
                }} />
              {error?.productId && <p className="field-error" role="alert">{error.productId.message}</p>}
            </div>
            <ProductUnitSelect id={'stock-unit-' + line.id} label={'Đơn vị dòng ' + (index + 1)} productId={current.productId} value={current.unitId}
              canRefresh={!initial?.lines.some(saved => saved.productId === current.productId && saved.unitId === current.unitId)}
              historical={current.unitName ? { unitId: current.unitId, name: current.unitName, factor: current.unitFactor } : undefined}
              onChange={unit => {
                form.setValue(`lines.${index}.unitId`, unit?.unitId ?? '', { shouldDirty: true })
                form.setValue(`lines.${index}.unitName`, unit?.name ?? '')
                form.setValue(`lines.${index}.unitFactor`, unit?.factor ?? 1)
                form.setValue(`lines.${index}.barcode`, '')
                if (costEditable && current.unitCost != null) form.setValue(`lines.${index}.unitCost`,
                  amountAtFactor(current.unitCost, current.unitFactor, unit?.factor ?? 1), { shouldDirty: true })
              }} />
            <div className="field">
              <label htmlFor={'quantity-' + line.id}>{kind === 5 ? 'Số lượng đếm' : 'Số lượng'}</label>
              <input id={'quantity-' + line.id} type="number" step="0.0001" aria-invalid={Boolean(error?.quantity)}
                {...form.register(`lines.${index}.quantity`, { valueAsNumber: true })} />
              {error?.quantity && <p className="field-error" role="alert">{error.quantity.message}</p>}
            </div>
            {costEditable && <div className="field">
              <label htmlFor={'cost-' + line.id}>Giá vốn (VND)</label>
              <input id={'cost-' + line.id} type="number" min="0" step="0.0001" aria-invalid={Boolean(error?.unitCost)}
                aria-describedby={'cost-basis-' + line.id}
                {...form.register(`lines.${index}.unitCost`, { setValueAs: value => value === '' ? undefined : Number(value) })} />
              <UnitPriceBasis id={'cost-basis-' + line.id} productId={current.productId} unitId={current.unitId} unitName={current.unitName} />
              {error?.unitCost && <p className="field-error" role="alert">{error.unitCost.message}</p>}
            </div>}
            <Button variant="ghost" className="icon-button" type="button" onClick={() => lines.remove(index)}
              aria-label={'Xóa dòng ' + (index + 1)} disabled={lines.fields.length === 1}><Trash2 size={17} /></Button>
            </div>
            {current.productId && <div className="mt-2 px-1"><LotEditor productId={current.productId} warehouseId={warehouseId}
              mode={stockLotMode(kind)} quantity={current.quantity * current.unitFactor}
              lots={current.lots ?? []}
              onChange={lots => form.setValue(`lines.${index}.lots`, lots, { shouldDirty: true, shouldValidate: Boolean(error?.lots) })} />
              {error?.lots?.message && <p className="field-error" role="alert">{error.lots.message}</p>}
            </div>}
          </div>
        })}
      </fieldset>
      <div><Button type="button" variant="outline" onClick={() => lines.append(blankLine)} disabled={lines.fields.length >= 50}>
        <Plus size={16} aria-hidden /> Thêm dòng
      </Button></div>
      {initial && kind === 5 && <label className="checkbox-row"><input type="checkbox" checked={recount} onChange={e => setRecount(e.target.checked)} /> Tôi đã đếm lại; chụp lại tồn kho hiện tại cho phiếu kiểm kê.</label>}
      <ErrorNotice error={save.error} />
      {save.error && initial && <ConflictNotice onReload={() => onReload?.()} />}
      <div className="form-actions">
        <Button type="button" variant="outline" disabled={save.isPending} onClick={() => {
          if (!dirty || window.confirm('Bỏ thay đổi chưa lưu?')) void navigate('/ton-kho/chung-tu')
        }}>Hủy</Button>
        <Button type="submit" disabled={save.isPending}>{save.isPending ? 'Đang lưu…' : 'Lưu phiếu nháp'}</Button>
      </div>
    </fieldset></form>}
  </>
}
