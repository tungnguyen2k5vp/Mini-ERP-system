import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, expect, test, vi } from 'vitest'
import { api } from '../lib/api'
import { ProductAutocomplete, type ProductChoice } from './product-autocomplete'

vi.mock('../lib/api', () => ({ api: vi.fn() }))
const lookup = vi.mocked(api)
const product: ProductChoice = { id: 'c180cc39-f894-4a85-b72f-561b90c19dba', sku: 'VP-001',
  name: 'Bút thử', unitName: 'Cái', unitId: 'f2a6a445-bd1e-42c6-b15d-0d069817e5ee', isActive: true, purchasePrice: null, salePrice: 25 }
const page = { items: [product], pageNumber: 1, pageSize: 25, total: 1 }
afterEach(() => { cleanup(); vi.resetAllMocks() })

function mount(initial?: { id: string; label: string }) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: 0 } } })
  const selected = vi.fn()
  function Field() {
    const [value, setValue] = useState(initial?.id ?? '')
    return <><label htmlFor="product">Sản phẩm</label><ProductAutocomplete id="product" endpoint="/inventory/product-search"
      value={value} initialLabel={initial?.label} onChange={next => { setValue(next?.id ?? ''); selected(next) }} /></>
  }
  return { ...render(<QueryClientProvider client={client}><Field /></QueryClientProvider>), selected }
}

test('keyboard selection sets a real product and editing invalidates the previous selection', async () => {
  lookup.mockResolvedValue(page)
  const { selected } = mount()
  const input = screen.getByRole('combobox') as HTMLInputElement
  fireEvent.focus(input)
  await screen.findByRole('option')
  fireEvent.keyDown(input, { key: 'ArrowDown' })
  fireEvent.keyDown(input, { key: 'Enter' })
  expect(selected).toHaveBeenLastCalledWith(product)
  expect(input.value).toBe('VP-001 · Bút thử')
  expect(input.validity.valid).toBe(true)
  fireEvent.change(input, { target: { value: 'Khác' } })
  expect(selected).toHaveBeenLastCalledWith(null)
  expect(input.validity.valid).toBe(false)
})

test('historical selection keeps its document label and loading errors offer retry', async () => {
  lookup.mockRejectedValueOnce(new Error('network')).mockResolvedValue(page)
  mount({ id: product.id, label: 'OLD-SKU · Tên tại thời điểm lập' })
  const input = screen.getByRole('combobox') as HTMLInputElement
  fireEvent.focus(input)
  fireEvent.click(await screen.findByRole('button', { name: 'Thử lại tìm sản phẩm' }))
  await screen.findByRole('option')
  expect(input.value).toBe('OLD-SKU · Tên tại thời điểm lập')
})

test('a blank line ignores a leftover historical label', () => {
  mount({ id: '', label: 'OLD-SKU · Nhãn dòng đã xóa' })
  expect((screen.getByRole('combobox') as HTMLInputElement).value).toBe('')
})

test('an external scan sets the product label and editing preserves the first search character', () => {
  lookup.mockResolvedValue(page)
  const client = new QueryClient()
  function Field({ scan }: { scan?: ProductChoice }) {
    const [cleared, setCleared] = useState(false)
    return <ProductAutocomplete id="product" endpoint="/inventory/product-search" value={cleared ? '' : scan?.id ?? ''}
      initialLabel={scan && scan.sku + ' · ' + scan.name} onChange={next => { if (!next) setCleared(true) }} />
  }
  const view = render(<QueryClientProvider client={client}><Field /></QueryClientProvider>)
  const input = screen.getByRole('combobox') as HTMLInputElement
  expect(input.value).toBe('')
  view.rerender(<QueryClientProvider client={client}><Field scan={product} /></QueryClientProvider>)
  expect(input.value).toBe('VP-001 · Bút thử')
  expect(input.validity.valid).toBe(true)
  fireEvent.change(input, { target: { value: 'M' } })
  expect(input.value).toBe('M')
  expect(input.validity.valid).toBe(false)
})

test('a new search cancels the previous request and unmount cancels the pending request', async () => {
  lookup.mockImplementation(() => new Promise(() => {}))
  const view = mount()
  const input = screen.getByRole('combobox')
  fireEvent.focus(input)
  await waitFor(() => expect(lookup).toHaveBeenCalledTimes(1))
  const first = lookup.mock.calls[0]![1]!.signal!
  fireEvent.change(input, { target: { value: 'VP' } })
  await waitFor(() => expect(lookup).toHaveBeenCalledTimes(2))
  expect(first.aborted).toBe(true)
  const last = lookup.mock.calls[1]![1]!.signal!
  view.unmount()
  expect(last.aborted).toBe(true)
})
