import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { selectProduct } from './product'
import { login } from './session'

async function inspect(page: Page, browserName: string, file: string) {
  if (browserName !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: file + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

test('package quantities and prices stay on saved orders when the catalog factor changes', async ({ page, browserName }) => {
  test.setTimeout(120_000)
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const sku = 'ZZ-UOM-' + suffix
  const base = 'Chai ' + suffix
  const alternate = 'Thùng ' + suffix
  await login(page)

  for (const [code, name] of [['CHAI-', base], ['THUNG-', alternate]]) {
    await page.goto('/don-vi/moi')
    await page.getByLabel('Mã', { exact: true }).fill(code! + suffix)
    await page.getByLabel('Tên', { exact: true }).fill(name!)
    await page.getByRole('button', { name: 'Lưu đơn vị tính', exact: true }).click()
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }
  await page.goto('/san-pham/moi')
  await page.getByLabel('SKU', { exact: true }).fill(sku)
  await page.getByLabel('Tên sản phẩm', { exact: true }).fill('Sản phẩm ' + sku)
  await page.getByLabel('Nhóm hàng', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Đơn vị tính', { exact: true }).selectOption({ label: base })
  await page.getByLabel('Giá bán (VND)', { exact: true }).fill('12')
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()
  const registry = page.getByRole('region', { name: 'Quy cách & đơn vị' })
  await registry.getByRole('button', { name: 'Thêm đơn vị quy đổi' }).click()
  await registry.getByLabel('Đơn vị quy đổi', { exact: true }).selectOption({ label: alternate })
  const factor = registry.getByLabel('Số ' + base + ' trong một đơn vị quy đổi')
  await factor.fill('3')
  await Promise.all([
    page.waitForEvent('dialog').then(dialog => dialog.dismiss()),
    page.getByRole('navigation', { name: 'Điều hướng chính' }).getByRole('link', { name: 'Đơn mua hàng', exact: true }).click(),
  ])
  await expect(factor).toHaveValue('3')
  await registry.getByRole('button', { name: 'Lưu quy cách', exact: true }).click()
  await expect(registry.getByText('1 ' + alternate + ' = 3 ' + base, { exact: true })).toBeVisible()
  const productUrl = page.url()
  await inspect(page, browserName, '../docs/screenshots/v3-c-units')

  await page.goto('/mua-hang/moi')
  await page.getByLabel('Nhà cung cấp', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Kho thực hiện', { exact: true }).selectOption({ index: 1 })
  await selectProduct(page, sku)
  await page.getByLabel('Đơn vị dòng 1', { exact: true }).selectOption({ label: alternate })
  await page.getByLabel('Đơn giá (VND)', { exact: true }).fill('1')
  await expect(page.getByLabel('Đơn giá (VND)', { exact: true })).toHaveAccessibleDescription('VND / ' + alternate)
  await inspect(page, browserName, '../.work/v3/review/c-order-form')
  const created = page.waitForResponse(result => result.request().method() === 'POST' && new URL(result.url()).pathname.endsWith('/orders'))
  await page.getByRole('button', { name: 'Lưu đơn nháp', exact: true }).click()
  const saved = await created
  expect(saved.status()).toBe(201)
  expect(await saved.json()).toMatchObject({
    order: { total: 1 }, lines: [{ quantity: 3, enteredQuantity: 1, enteredUnitPrice: 1, unitFactor: 3 }],
  })
  await expect(page.getByRole('heading', { name: /^PO-/ })).toBeVisible()
  const orderUrl = page.url()

  await page.goto(productUrl)
  await registry.getByRole('button', { name: 'Sửa quy cách ' + alternate, exact: true }).click()
  await factor.fill('5')
  await inspect(page, browserName, '../.work/v3/review/c-unit-registry')
  await registry.getByRole('button', { name: 'Lưu quy cách', exact: true }).click()
  await expect(registry.getByText('1 ' + alternate + ' = 5 ' + base, { exact: true })).toBeVisible()
  await page.goto(orderUrl)
  await expect(page.getByRole('table', { name: 'Dòng đơn hàng' })).toContainText('1 ' + alternate + ' = 3 đơn vị cơ sở')

  await page.goto('/bao-gia/moi')
  await page.getByLabel('Khách hàng', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Kho thực hiện', { exact: true }).selectOption({ index: 1 })
  await selectProduct(page, sku)
  await page.getByLabel('Đơn vị dòng 1', { exact: true }).selectOption({ label: alternate })
  await expect(page.getByLabel('Đơn giá (VND)', { exact: true })).toHaveValue('60')
  await expect(page.getByLabel('Đơn giá (VND)', { exact: true })).toHaveAccessibleDescription('VND / ' + alternate)
  await expect(page.getByRole('status').filter({ hasText: 'Tổng sau chiết khấu' })).toContainText('60 VND')
  await inspect(page, browserName, '../.work/v3/review/c-quote-form')
  page.once('dialog', dialog => void dialog.accept())
  await page.getByRole('button', { name: 'Hủy', exact: true }).click()
  await page.waitForURL('**/bao-gia')

  await page.goto('/ton-kho/chung-tu/moi')
  await page.getByLabel('Kho', { exact: true }).selectOption({ index: 1 })
  await selectProduct(page, sku)
  await page.getByLabel('Đơn vị dòng 1', { exact: true }).selectOption({ label: alternate })
  await page.getByLabel('Số lượng', { exact: true }).fill('1')
  await page.getByLabel('Giá vốn (VND)', { exact: true }).fill('30')
  await expect(page.getByLabel('Giá vốn (VND)', { exact: true })).toHaveAccessibleDescription('VND / ' + alternate)
  await expect(page.getByText('1 ' + alternate + ' = 5 ' + base, { exact: true })).toBeVisible()
  await inspect(page, browserName, '../.work/v3/review/c-stock-form')
})
