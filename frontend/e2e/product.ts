import { expect, type Page } from '@playwright/test'

export async function selectProduct(page: Page, sku = 'VP-01-01', line = 1) {
  const input = page.getByRole('combobox', { name: 'Sản phẩm ' + line, exact: true })
  await input.fill(sku)
  await page.getByRole('option', { name: new RegExp('^' + sku.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '\\b') }).click()
  await expect(input).toHaveValue(new RegExp('^' + sku + ' ·'))
}
