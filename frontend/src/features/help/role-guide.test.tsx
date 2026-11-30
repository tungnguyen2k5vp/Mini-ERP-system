import '@testing-library/jest-dom/vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, expect, it } from 'vitest'
import type { Profile } from '../../lib/api'
import { RoleGuidePage } from './role-guide'

afterEach(cleanup)

it('shows assigned guides and keeps shortcuts within the current grants', async () => {
  const profile: Profile = {
    id: 'staff', email: 'staff@minierp.example', displayName: 'Nhân viên',
    roles: ['Sales Staff', 'Viewer'], permissions: ['Sales.View', 'Sales.Create', 'Inventory.View'],
  }
  const { rerender } = render(<RoleGuidePage profile={profile} />, { wrapper: MemoryRouter })
  const selector = screen.getByRole('combobox', { name: 'Vai trò đang xem' })
  expect(within(selector).getAllByRole('option').map(option => option.textContent)).toEqual(['Nhân viên bán hàng', 'Người xem'])
  expect(screen.getByRole('link', { name: 'Lập đơn bán' })).toHaveAttribute('href', '/ban-hang/moi')

  rerender(<RoleGuidePage profile={{ ...profile, permissions: ['Sales.View', 'Inventory.View'] }} />)
  expect(screen.queryByRole('link', { name: 'Lập đơn bán' })).not.toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Xem đơn bán hàng' })).toBeVisible()

  await userEvent.selectOptions(selector, 'Viewer')
  expect(screen.getByRole('heading', { name: 'Người xem' })).toBeVisible()
  expect(screen.getByRole('link', { name: 'Mở tồn kho' })).toBeVisible()
  expect(screen.queryByRole('link', { name: 'Mở báo cáo tồn kho' })).not.toBeInTheDocument()

  rerender(<RoleGuidePage profile={{ ...profile, roles: ['Custom'], permissions: [] }} />)
  expect(screen.getByRole('link', { name: 'Xem quyền của tôi' })).toHaveAttribute('href', '/tai-khoan')
})
