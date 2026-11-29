import { useMutation } from '@tanstack/react-query'
import { useEffect, useState, type FormEvent } from 'react'
import { useBeforeUnload, useBlocker } from 'react-router'
import { ErrorNotice, Loading } from '../../components/feedback'
import { useProductUnits, type ProductUnit } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, ApiError, json } from '../../lib/api'
import { formatQuantity } from '../../lib/labels'
import { queryClient } from '../../lib/query'
import { ActiveBadge, useLookupOptions } from './listing'

export function ProductUnits({ productId, canEdit }: { productId: string; canEdit: boolean }) {
  const units = useProductUnits(productId)
  const options = useLookupOptions('units', undefined, canEdit)
  const [editing, setEditing] = useState<ProductUnit>()
  const [adding, setAdding] = useState(false)
  const [dirty, setDirty] = useState(false)
  function closeEditor() {
    setDirty(false)
    setAdding(false)
    setEditing(undefined)
  }
  const save = useMutation({
    mutationFn: ({ unitId, factor, isActive, version }: { unitId: string; factor: number; isActive: boolean; version: string | null }) =>
      api<ProductUnit[]>('/products/' + productId + '/units/' + unitId, json('PUT', { factor, isActive, version })),
    onSuccess: result => {
      queryClient.setQueryData(['product-units', productId], result)
      void queryClient.invalidateQueries({ queryKey: ['product-barcodes', productId] })
      void queryClient.invalidateQueries({ queryKey: ['quotation-preview'] })
      closeEditor()
    },
  })
  const blocker = useBlocker(dirty)
  useEffect(() => {
    if (blocker.state !== 'blocked') return
    if (!save.isPending && window.confirm('Bỏ thay đổi quy cách chưa lưu và rời trang?')) blocker.proceed()
    else blocker.reset()
  }, [blocker, save.isPending])
  useBeforeUnload(event => {
    if (dirty) { event.preventDefault(); event.returnValue = true }
  })
  const base = units.data?.find(unit => unit.isBase)
  const alternates = units.data?.filter(unit => !unit.isBase) ?? []
  const available = options.data?.filter(option => option.isActive && !units.data?.some(unit => unit.unitId === option.id)) ?? []
  const editorOpen = adding || Boolean(editing)

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    save.mutate({ unitId: editing?.unitId ?? String(form.get('unitId') ?? ''), factor: Number(form.get('factor')),
      isActive: form.get('active') === 'on', version: editing?.version ?? null })
  }

  return <section className="panel record-panel section-gap" aria-labelledby="product-units-heading">
    <h2 id="product-units-heading">Quy cách &amp; đơn vị</h2>
    {units.isPending && <Loading label="Đang tải quy cách" />}
    <ErrorNotice error={units.error} />
    {base && <div className="form-stack">
      <p><strong>Đơn vị cơ sở</strong> · {base.name}</p>
      {alternates.length > 0 && <ul className="divide-y" aria-label="Đơn vị quy đổi">{alternates.map(unit =>
        <li key={unit.unitId} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-2">
          <span>1 {unit.name} = {formatQuantity(unit.factor)} {base.name}</span><ActiveBadge active={unit.isActive} />
          {canEdit && <Button type="button" variant="ghost" aria-label={'Sửa quy cách ' + unit.name} disabled={editorOpen}
            onClick={() => { save.reset(); setEditing(unit) }}>Sửa</Button>}
        </li>)}</ul>}
      {canEdit && !editorOpen && alternates.length < 20 && <div>
        <Button variant="outline" type="button" disabled={options.isPending || available.length === 0}
          onClick={() => { save.reset(); setAdding(true) }}>Thêm đơn vị quy đổi</Button>
        {options.isSuccess && !available.length && <p className="muted mt-2">Thêm đơn vị trong danh mục để tạo quy cách mới.</p>}
        <ErrorNotice error={options.error} />
      </div>}
      {canEdit && alternates.length >= 20 && <p className="muted">Đã dùng đủ 20 đơn vị quy đổi.</p>}
      {editorOpen && <form className="form-stack" onSubmit={submit} onChange={event => {
        const form = new FormData(event.currentTarget)
        setDirty(Boolean(form.get('unitId')) || Number(form.get('factor')) !== (editing?.factor ?? 0) ||
          (form.get('active') === 'on') !== (editing?.isActive ?? true))
      }}>
        <fieldset disabled={save.isPending} className="form-stack">
          <div className="form-grid">
            <div className="field"><label htmlFor="product-unit-id">Đơn vị quy đổi</label>
              {editing ? <input id="product-unit-id" readOnly value={editing.name} /> :
                <select id="product-unit-id" name="unitId" required defaultValue=""><option value="">Chọn đơn vị</option>
                  {available.map(unit => <option key={unit.id} value={unit.id}>{unit.name}</option>)}
                </select>}
            </div>
            <div className="field"><label htmlFor="product-unit-factor">Số {base.name} trong một đơn vị quy đổi</label>
              <input id="product-unit-factor" name="factor" type="number" min=".0001" max="999999999999" step=".0001" required defaultValue={editing?.factor} />
            </div>
          </div>
          <label className="checkbox-row"><input type="checkbox" name="active" defaultChecked={editing?.isActive ?? true} /> Đang sử dụng</label>
          <ErrorNotice error={save.error} />
          <div className="form-actions">
            {save.error instanceof ApiError && save.error.status === 409 && <Button type="button" variant="outline" onClick={() => {
              void units.refetch().then(result => {
                if (result.isSuccess) { save.reset(); closeEditor() }
              })
            }}>Tải lại quy cách</Button>}
            <Button variant="outline" type="button" onClick={closeEditor}>Hủy</Button>
            <Button type="submit">{save.isPending ? 'Đang lưu…' : 'Lưu quy cách'}</Button>
          </div>
        </fieldset>
      </form>}
    </div>}
  </section>
}
