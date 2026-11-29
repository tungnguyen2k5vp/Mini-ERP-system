import { useQuery } from '@tanstack/react-query'
import { api } from '../../lib/api'

export const orderBase = (kind: number) => (kind === 1 ? '/mua-hang' : '/ban-hang')

export function useOrderOptions(kind: number) {
  return useQuery({
    queryKey: ['orders', 'options', kind],
    queryFn: ({ signal }) =>
      api<{
        partners: { id: string; name: string; isActive: boolean }[]
        warehouses: { id: string; name: string }[]
        products: {
          id: string
          sku: string
          name: string
          purchasePrice: number | null
          salePrice: number
        }[]
      }>('/orders/options?includeProducts=false&kind=' + kind, { signal }),
  })
}
