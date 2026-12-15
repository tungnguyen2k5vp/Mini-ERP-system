import { useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { api, type Page } from '../lib/api'
import { useDebouncedValue } from '../lib/use-debounced-value'
import { Button } from './ui/button'
import './product-autocomplete.css'

type ProductIdentity = {
  id: string; sku: string; name: string; unitName: string; unitId: string; isActive: boolean
}

export type ProductChoice = ProductIdentity & {
  purchasePrice: number | null; salePrice: number
}

export function ProductAutocomplete<T extends ProductIdentity = ProductChoice>({
  id, value, initialLabel = '', endpoint, onChange, excludedIds = [], invalid = false, required = true, disabled = false,
}: {
  id: string; value: string; initialLabel?: string; endpoint: string
  onChange: (product: T | null) => void; excludedIds?: string[]; invalid?: boolean; required?: boolean; disabled?: boolean
}) {
  const [text, setText] = useState(value ? initialLabel : '')
  const [lastValue, setLastValue] = useState(value)
  if (value !== lastValue) {
    setLastValue(value)
    setText(value ? initialLabel : '')
  }
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [expanded, setOpen] = useState(false)
  const open = expanded && !disabled
  const [active, setActive] = useState(-1)
  const input = useRef<HTMLInputElement>(null)
  const term = useDebouncedValue(search, 350)
  const query = useQuery({
    queryKey: ['product-search', endpoint, term, page],
    queryFn: ({ signal }) => api<Page<T>>(endpoint + (endpoint.includes('?') ? '&' : '?') +
      new URLSearchParams({ search: term, page: String(page), pageSize: '25' }), { signal }),
    enabled: open,
    staleTime: 30_000,
    retry: false,
  })
  useEffect(() => {
    input.current?.setCustomValidity(value || (!required && !text.trim()) ? '' : 'Chọn sản phẩm từ danh sách kết quả.')
  }, [required, text, value])
  const waiting = search !== term || query.isPending
  const rows = waiting || query.isError ? [] : query.data?.items.filter(row => !excludedIds.includes(row.id) || row.id === value) ?? []
  const cursor = Math.min(active, rows.length - 1)
  const listId = id + '-results'
  function select(product: T) {
    setLastValue(product.id)
    setText(product.sku + ' · ' + product.name)
    onChange(product)
    setOpen(false)
  }
  return <div className="product-lookup" onBlur={event => {
    if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false)
  }}>
    <input id={id} ref={input} role="combobox" autoComplete="off" required={required} disabled={disabled} maxLength={180}
      aria-autocomplete="list" aria-expanded={open} aria-controls={open ? listId : undefined}
      aria-activedescendant={open && cursor >= 0 ? listId + '-' + cursor : undefined}
      aria-describedby={id + '-hint'} aria-invalid={invalid} value={text}
      placeholder="Nhập SKU hoặc tên sản phẩm" onFocus={() => setOpen(true)}
      onChange={event => {
        const next = event.target.value
        setText(next); setSearch(next.slice(0, 120)); setPage(1); setActive(-1); setOpen(true)
        if (value) { setLastValue(''); onChange(null) }
      }}
      onKeyDown={event => {
        if (event.key === 'Escape') { event.preventDefault(); setOpen(false) }
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
          event.preventDefault(); setOpen(true)
          setActive(Math.max(0, Math.min(rows.length - 1, cursor + (event.key === 'ArrowDown' ? 1 : -1))))
        }
        if (event.key === 'Enter' && open) {
          event.preventDefault()
          if (rows[cursor]) select(rows[cursor])
        }
      }} />
    <span id={id + '-hint'} className="sr-only">Gõ để tìm. Dùng phím mũi tên và Enter để chọn, Escape để đóng.</span>
    {open && <div className="product-lookup-popup">
      <div id={listId} role="listbox" aria-label="Kết quả sản phẩm" aria-busy={waiting}>
        {rows.map((row, index) => <div key={row.id} id={listId + '-' + index} role="option"
          aria-selected={index === cursor} onPointerDown={event => event.preventDefault()}
          onPointerMove={() => setActive(index)} onClick={() => select(row)}>
          <strong>{row.sku}</strong><span>{row.name}</span>
          <small>{row.unitName}{row.isActive ? '' : ' · Ngừng sử dụng'}</small>
        </div>)}
      </div>
      <div className="product-lookup-status" role="status">
        {waiting ? 'Đang tìm sản phẩm…' : query.isError ? 'Không tải được sản phẩm.' : rows.length === 0 ? 'Không có sản phẩm phù hợp.' : `${query.data?.total ?? 0} sản phẩm · Trang ${page}`}
      </div>
      {query.isError && <Button type="button" variant="outline" onClick={() => void query.refetch()}>Thử lại tìm sản phẩm</Button>}
      {!waiting && !query.isError && (page > 1 || (query.data?.total ?? 0) > 25) && <div className="product-lookup-pages">
        <Button type="button" variant="ghost" disabled={page === 1} onClick={() => { setPage(page - 1); setActive(0) }}>Trang trước</Button>
        <Button type="button" variant="ghost" disabled={page * 25 >= (query.data?.total ?? 0)} onClick={() => { setPage(page + 1); setActive(0) }}>Trang sau</Button>
      </div>}
    </div>}
  </div>
}
