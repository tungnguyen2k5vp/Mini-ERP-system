import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Send } from 'lucide-react'
import { Button } from '../../components/ui/button'
import { ProductAutocomplete } from '../../components/product-autocomplete'
import { api, type Profile } from '../../lib/api'
import { businessDate } from '../../lib/format'
import { useLookupOptions, type LookupOption } from '../catalog/listing'
import type { Ask, Mode, Source } from './contracts'

type Filter = 'period' | 'cutoff' | 'warehouse' | 'product' | 'partner'
type Topic = { id: string; label: string; question: string; grants?: string[]; filters?: Filter[] }
const topics: Record<Exclude<Mode, 'knowledge'>, Topic[]> = {
  business: [
    { id: 'revenue', label: 'Doanh thu trong kỳ', question: 'Doanh thu thuần trong kỳ là bao nhiêu?', grants: ['Reports.View', 'Sales.View', 'Reports.Sensitive'], filters: ['period', 'warehouse', 'product', 'partner'] },
    { id: 'revenue-comparison', label: 'So sánh doanh thu hai kỳ', question: 'Doanh thu kỳ này thay đổi ra sao so với kỳ liền trước cùng độ dài?', grants: ['Reports.View', 'Sales.View', 'Reports.Sensitive'], filters: ['period', 'warehouse', 'product', 'partner'] },
    { id: 'top-products', label: 'Sản phẩm nổi bật', question: 'Sản phẩm nào có doanh thu thuần cao nhất trong kỳ?', grants: ['Reports.View', 'Sales.View', 'Reports.Sensitive'], filters: ['period', 'warehouse', 'product', 'partner'] },
    { id: 'aging', label: 'Tuổi nợ khách hàng', question: 'Những khoản phải thu nào đã quá hạn?', grants: ['Finance.View'], filters: ['cutoff', 'partner'] },
    { id: 'late-purchases', label: 'Đơn mua trễ hạn', question: 'Đơn mua nào đã qua ngày nhận dự kiến?', grants: ['Purchasing.View'], filters: ['partner'] },
    { id: 'open-orders', label: 'Đơn hàng đang mở', question: 'Còn những đơn nào đang chờ giao hoặc nhận?', filters: ['partner'] },
  ],
  inventory: [
    { id: 'shortages', label: 'Hàng có nguy cơ thiếu', question: 'Mặt hàng nào có nguy cơ thiếu trong kỳ hoạch định?', grants: ['Inventory.View'], filters: ['warehouse', 'product'] },
    { id: 'overstock', label: 'Tồn vượt mức tối đa', question: 'Mặt hàng nào đang có tồn thực tế vượt mức tối đa đã thiết lập?', grants: ['Inventory.View'], filters: ['warehouse', 'product'] },
    { id: 'movements', label: 'Biến động nhập xuất tồn', question: 'Số lượng đầu kỳ, nhập, xuất và cuối kỳ thay đổi thế nào?', grants: ['Inventory.View', 'Reports.View'], filters: ['period', 'warehouse'] },
    { id: 'slow-stock', label: 'Tồn kho ít luân chuyển', question: 'Mặt hàng nào đang tồn và ít luân chuyển?', grants: ['Inventory.View', 'Reports.View'], filters: ['period', 'warehouse'] },
    { id: 'warehouse-comparison', label: 'So sánh tồn giữa các kho', question: 'Lượng tồn của sản phẩm này giữa các kho chênh lệch thế nào?', grants: ['Inventory.View'], filters: ['product'] },
    { id: 'reconciliation', label: 'Đối soát tồn hiện tại', question: 'Tồn sổ và lượng đang giữ của các sản phẩm có chênh lệch không?', grants: ['Inventory.View', 'Reports.View'], filters: ['warehouse', 'product'] },
  ],
}

function getTopics(mode: Mode, profile: Profile, sources: Source[]): Topic[] {
  if (mode === 'knowledge') return sources.map(source => ({ id: source.id, label: source.title, question: 'Hướng dẫn tôi về ' + source.title.toLocaleLowerCase('vi-VN') + '.' }))
  return topics[mode].filter(topic => (topic.grants ?? []).every(grant => profile.permissions.includes(grant)) &&
    (topic.id !== 'open-orders' || profile.permissions.some(grant => grant === 'Sales.View' || grant === 'Purchasing.View')))
}

export function AssistantComposer({ mode, profile, sources, disabled, onAsk }: {
  mode: Mode; profile: Profile; sources: Source[]; disabled: boolean; onAsk: (ask: Omit<Ask, 'requestId'>) => void
}) {
  const available = getTopics(mode, profile, sources)
  const [intent, setIntent] = useState('')
  const [question, setQuestion] = useState('')
  const [pickProduct, setPickProduct] = useState(false)
  const [productId, setProductId] = useState('')
  const [message, setMessage] = useState('')
  const field = useRef<HTMLTextAreaElement>(null)
  const selected = available.find(topic => topic.id === intent)
  const filters = selected?.filters ?? []
  const canSeeCatalog = profile.permissions.includes('Catalog.View')
  const canSeeInventory = profile.permissions.includes('Inventory.View')
  const supplier = selected?.id === 'late-purchases' || (selected?.id === 'open-orders' && !profile.permissions.includes('Sales.View'))
  const partnerName = supplier ? 'Nhà cung cấp' : 'Khách hàng'
  const kind = supplier ? 1 : 2
  const orderOptions = useQuery({
    queryKey: ['orders', 'options', kind], enabled: mode === 'business' && profile.permissions.includes(supplier ? 'Purchasing.View' : 'Sales.View') && filters.includes('partner'),
    queryFn: ({ signal }) => api<{ partners: LookupOption[]; warehouses: LookupOption[] }>('/orders/options?includeProducts=false&kind=' + kind, { signal }),
  })
  const inventoryOptions = useQuery({
    queryKey: ['/inventory/planning', 'options'], enabled: !canSeeCatalog && canSeeInventory && filters.includes('warehouse'),
    queryFn: ({ signal }) => api<{ warehouses: LookupOption[] }>('/inventory/planning/options', { signal }),
  })
  const warehouseOptions = useLookupOptions('warehouses', undefined, canSeeCatalog && filters.includes('warehouse'))
  const partnerOptions = useLookupOptions(supplier ? 'suppliers' : 'customers', undefined, canSeeCatalog && filters.includes('partner') && selected?.id === 'aging')
  const warehouses = warehouseOptions.data ?? inventoryOptions.data?.warehouses ?? orderOptions.data?.warehouses
  const partners = orderOptions.data?.partners ?? partnerOptions.data
  const canProduct = profile.permissions.some(grant => ['Inventory.View', 'Sales.View', 'Purchasing.View'].includes(grant))
  const productEndpoint = profile.permissions.includes('Inventory.View') ? '/inventory/product-search' :
    '/orders/product-search?kind=' + (profile.permissions.includes('Sales.View') ? 2 : 1)
  const requestRequired = selected?.id === 'warehouse-comparison'
  useEffect(() => {
    if (!message) return
    const timeout = setTimeout(() => setMessage(''), 6000)
    return () => clearTimeout(timeout)
  }, [message])
  function choose(next: string) {
    setIntent(next)
    setProductId('')
    setPickProduct(false)
  }
  return <form className="panel form-stack" aria-label="Đặt câu hỏi" onSubmit={event => {
    event.preventDefault()
    if (disabled) return
    if (question.trim().length < 2) { setMessage('Nhập câu hỏi từ 2 ký tự.'); field.current?.focus(); return }
    if (mode !== 'knowledge' && !selected) { setMessage('Chọn chủ đề cho câu hỏi.'); return }
    if (requestRequired && !productId) { setMessage('Chọn sản phẩm để so sánh các kho.'); return }
    const form = new FormData(event.currentTarget)
    const value = (key: string) => String(form.get(key) ?? '') || undefined
    const from = value('from'), to = value('to')
    if (from && to && from > to) { setMessage('Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.'); return }
    setMessage('')
    onAsk({ question: question.trim(), intent: selected?.id, from, to, warehouseId: value('warehouseId'),
      partnerId: value('partnerId'), productId: filters.includes('product') && productId ? productId : undefined })
  }}>
    <fieldset className="form-stack min-w-0" disabled={disabled}>
      <div className="field"><label htmlFor="assistant-intent">Chủ đề</label>
        <select value={selected?.id ?? ''} id="assistant-intent" onChange={event => choose(event.target.value)}>
          <option value="">{mode === 'knowledge' ? 'Tìm trong tài liệu được phép' : 'Chọn chủ đề'}</option>
          {available.map(topic => <option key={topic.id} value={topic.id}>{topic.label}</option>)}
        </select>
      </div>
      {available.length > 0 && <div className="action-row" role="group" aria-label="Câu hỏi gợi ý">
        {(selected ? [selected] : available.slice(0, 3)).map(topic => <Button key={topic.id} type="button" variant="outline"
          className="h-auto! whitespace-normal! text-left!" onClick={() => {
            if (topic.id !== intent) choose(topic.id)
            setQuestion(topic.question)
            field.current?.focus()
          }}>{topic.question}</Button>)}
      </div>}
      {mode !== 'knowledge' && available.length === 0 && <p className="muted text-sm">Tài khoản chưa có quyền tra cứu số liệu trong chế độ này.</p>}
      <div key={selected?.id} className="grid gap-3 sm:grid-cols-2">
        {filters.includes('period') && <label className="field"><span className="field-label">Từ ngày</span><input type="date" name="from" max={businessDate()} /></label>}
        {(filters.includes('period') || filters.includes('cutoff')) && <label className="field"><span className="field-label">{filters.includes('cutoff') ? 'Ngày chốt' : 'Đến ngày'}</span>
          <input type="date" name="to" max={businessDate()} /></label>}
        {filters.includes('warehouse') && warehouses && <label className="field"><span className="field-label">Kho</span>
          <select name="warehouseId"><option value="">Tất cả kho</option>
            {warehouses.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select>
        </label>}
        {filters.includes('partner') && partners && <label className="field"><span className="field-label">{partnerName}</span>
          <select name="partnerId"><option value="">Tất cả {partnerName.toLocaleLowerCase('vi-VN')}</option>
            {partners.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select>
        </label>}
        {filters.includes('product') && canProduct && <div className="field">
          {pickProduct || requestRequired ? <>
            <label htmlFor="assistant-product">Sản phẩm</label>
            <ProductAutocomplete id="assistant-product" endpoint={productEndpoint} value={productId} onChange={product => setProductId(product?.id ?? '')} />
            {!requestRequired && <Button type="button" variant="ghost" className="justify-self-start" onClick={() => {
              setPickProduct(false)
              setProductId('')
            }}>Bỏ lọc sản phẩm</Button>}
          </> : <Button type="button" variant="outline" onClick={() => setPickProduct(true)}>Chọn sản phẩm</Button>}
        </div>}
      </div>
      <div className="field"><label htmlFor="assistant-question">Câu hỏi</label>
        <textarea id="assistant-question" ref={field} rows={3} value={question} onChange={event => setQuestion(event.target.value)}
          maxLength={1000} placeholder="Nhập câu hỏi về MiniErp" required />
      </div>
      {message && <p className="field-error" role="alert">{message}</p>}
      <div className="form-actions"><Button type="submit" disabled={question.trim().length < 2 || (mode !== 'knowledge' && !selected)}>
        <Send size={16} aria-hidden /> Gửi câu hỏi
      </Button></div>
    </fieldset>
  </form>
}
