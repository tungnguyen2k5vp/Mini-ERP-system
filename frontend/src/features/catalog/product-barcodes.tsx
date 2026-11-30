import { useMutation, useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { ErrorNotice, Loading } from '../../components/feedback'
import { useProductUnits } from '../../components/product-unit-select'
import { Button } from '../../components/ui/button'
import { api, json } from '../../lib/api'
import { formatQuantity } from '../../lib/labels'
import { queryClient } from '../../lib/query'
import { code128Label } from './code128'

type BarcodeRow = {
  code: string; unitId: string; unitName: string; unitFactor: number
  isActive: boolean; canScan: boolean; version: string
}

function Label({ code }: { code: string }) {
  const src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(code128Label(code))
  function print() {
    const frame = document.createElement('iframe')
    frame.className = 'sr-only'
    frame.title = 'Nhãn mã vạch để in'
    frame.tabIndex = -1
    frame.setAttribute('aria-hidden', 'true')
    frame.onload = () => {
      const target = frame.contentWindow
      if (!target) { frame.remove(); return }
      target.addEventListener('afterprint', () => frame.remove(), { once: true })
      target.focus()
      target.print()
    }
    frame.srcdoc = '<!doctype html><html lang="vi"><title>Nhãn mã vạch</title><img alt="Mã vạch" src="' + src + '"></html>'
    document.body.append(frame)
  }
  return <div className="form-stack mt-2 max-w-full">
    <img className="h-auto max-w-full self-start" src={src} alt={'Nhãn Code 128 ' + code} />
    <div className="action-row">
      <Button type="button" variant="outline" onClick={print}>In nhãn</Button>
      <Button asChild variant="outline"><a href={src} download="nhan-ma-vach.svg">Tải nhãn SVG</a></Button>
    </div>
  </div>
}

export function ProductBarcodes({ productId, canEdit }: { productId: string; canEdit: boolean }) {
  const endpoint = '/products/' + productId + '/barcodes'
  const key = ['product-barcodes', productId]
  const rows = useQuery({ queryKey: key, queryFn: ({ signal }) => api<BarcodeRow[]>(endpoint, { signal }) })
  const units = useProductUnits(productId)
  const [adding, setAdding] = useState(false)
  const [preview, setPreview] = useState('')
  const save = useMutation({
    mutationFn: (body: { code: string; unitId: string; isActive: boolean; version?: string }) =>
      api<BarcodeRow>(endpoint, json('PUT', body)),
    onSuccess: result => {
      queryClient.setQueryData<BarcodeRow[]>(key, current =>
        [...(current ?? []).filter(row => row.code !== result.code), result].sort((a, b) => a.code < b.code ? -1 : 1))
      setAdding(false)
    },
  })
  function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const fields = new FormData(event.currentTarget)
    save.mutate({ code: String(fields.get('code')), unitId: String(fields.get('unitId')), isActive: true })
  }
  const base = units.data?.find(unit => unit.isBase)
  const choices = units.data?.filter(unit => unit.isActive) ?? []
  return <section className="panel record-panel section-gap form-stack" aria-labelledby="product-barcode-heading">
    <h2 id="product-barcode-heading">Mã vạch</h2>
    {rows.isPending && <Loading label="Đang tải mã vạch" />}
    <ErrorNotice error={rows.error ?? save.error} />
    {(rows.isError || save.isError) && <div><Button type="button" variant="outline" onClick={() => {
      void rows.refetch().then(result => { if (result.isSuccess) save.reset() })
    }}>Tải lại mã vạch</Button></div>}
    {rows.isSuccess && rows.data.length === 0 && <p className="muted">Sản phẩm chưa có mã vạch.</p>}
    {rows.data && rows.data.length > 0 && <ul className="divide-y" aria-label="Mã đã đăng ký">{rows.data.map(row =>
      <li key={row.code} className="py-2">
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
          <strong className="record-code break-all">{row.code}</strong>
          <span>{row.unitName}{row.unitFactor !== 1 ? ' · ' + formatQuantity(row.unitFactor) + ' ' + (base?.name ?? 'đơn vị cơ sở') : ''}</span>
          <span className={'badge ' + (row.canScan ? 'badge-good' : 'badge-warn')}>
            {row.canScan ? 'Đang sử dụng' : row.isActive ? 'Quy cách không còn phù hợp' : 'Đã ngừng sử dụng'}
          </span>
          {row.canScan && <Button type="button" variant="ghost" aria-label={'Nhãn cho mã ' + row.code}
            onClick={() => setPreview(preview === row.code ? '' : row.code)} aria-expanded={preview === row.code}>Nhãn in</Button>}
          {canEdit && <Button type="button" variant="outline" disabled={save.isPending} onClick={() => {
            save.mutate({ code: row.code, unitId: row.unitId, isActive: !row.isActive, version: row.version })
          }}>{row.isActive ? 'Ngừng sử dụng mã' : 'Bật lại mã'}</Button>}
        </div>
        {row.canScan && preview === row.code && <Label code={row.code} />}
      </li>)}</ul>}
    {canEdit && rows.isSuccess && !adding && choices.length > 0 && <div>
      <Button type="button" variant="outline" onClick={() => { save.reset(); setAdding(true) }}>Đăng ký mã vạch</Button>
    </div>}
    {adding && <form className="form-stack" onSubmit={add}>
      <fieldset className="form-stack" disabled={save.isPending}>
        <div className="form-grid">
          <div className="field"><label htmlFor="barcode-register-code">Giá trị mã vạch</label>
            <input id="barcode-register-code" name="code" required maxLength={80} pattern="[!-~]{1,80}" aria-describedby="barcode-register-hint"
              autoComplete="off" spellCheck={false} />
            <small className="muted" id="barcode-register-hint">Tối đa 80 ký tự ASCII, không có khoảng trắng. Giữ nguyên số 0 đầu mã.</small>
          </div>
          <div className="field"><label htmlFor="barcode-register-unit">Đơn vị gắn với mã</label>
            <select id="barcode-register-unit" name="unitId" required defaultValue={base?.unitId}>
              {choices.map(unit => <option key={unit.unitId} value={unit.unitId}>{unit.name}{unit.isBase ? ' · Cơ sở' : ''}</option>)}
            </select>
          </div>
        </div>
        <div className="form-actions">
          <Button type="button" variant="outline" onClick={() => { save.reset(); setAdding(false) }}>Hủy</Button>
          <Button type="submit">{save.isPending ? 'Đang lưu…' : 'Lưu mã vạch'}</Button>
        </div>
      </fieldset>
    </form>}
  </section>
}
