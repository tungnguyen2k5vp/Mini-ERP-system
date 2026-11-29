import { randomBytes, randomUUID } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { selectProduct } from './product'
import { login } from './session'

const apiPath = '/api/v1'
type Option = { id: string; name: string }
type Order = { order: { id: number; number: string; version: string } }

async function fixture(page: Page) {
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await login(page)
  const { accessToken } = await (await signedIn).json()
  const headers = { authorization: 'Bearer ' + accessToken }
  async function request<T>(path: string, data?: unknown): Promise<T> {
    const result = await page.request.fetch(apiPath + path, { method: data ? 'POST' : 'GET', headers, data })
    expect(result.ok(), path + ' → ' + result.status() + ': ' + (result.ok() ? '' : await result.text())).toBe(true)
    return result.json()
  }
  const [categories, units, warehouses] = await Promise.all([
    request<Option[]>('/categories/options'), request<Option[]>('/units/options'),
    request<Option[]>('/warehouses/options'),
  ])
  const warehouse = warehouses.find(row => row.name === 'Kho Hà Nội') ?? warehouses[0]!
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const sku = 'ZZ-LOT-' + suffix
  const [product, customer] = await Promise.all([
    request<{ id: string }>('/products', { sku, name: 'Sản phẩm theo lô ' + suffix,
      categoryId: categories[0]!.id, unitId: units[0]!.id, purchasePrice: 10, salePrice: 20, minimumStock: 0, isActive: true }),
    request<{ id: string }>('/customers', { code: 'ZZ-KH-LOT-' + suffix, name: 'Khách hàng theo lô ' + suffix,
      creditLimit: 10_000, paymentTermsDays: 10, isActive: true }),
  ])
  return { product, sku, warehouse, request, partnerId: customer.id }
}

async function inspect(page: Page, name: string) {
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: name + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

async function confirm(page: Page, label: string) {
  page.once('dialog', dialog => void dialog.accept())
  await page.getByRole('button', { name: label, exact: true }).click()
}

async function postStock(page: Page) {
  const saved = page.waitForResponse(response => new URL(response.url()).pathname.endsWith('/inventory/documents') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Lưu phiếu nháp', exact: true }).click()
  const response = await saved
  expect(response.status(), await response.text()).toBe(201)
  await confirm(page, 'Ghi sổ')
  await expect(page.getByText('Đã ghi sổ', { exact: true })).toBeVisible()
  return (await response.json()).document as { number: string; id: number }
}

const offsetDate = (days: number) => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' })
  .format(new Date(Date.now() + days * 86_400_000))

test('activate lot tracking, post FEFO, return a source lot and count its stock to zero', async ({ page, browserName }) => {
  test.setTimeout(180_000)
  page.setDefaultTimeout(15_000)
  const { product, sku, warehouse, request, partnerId } = await fixture(page)
  const early = 'SOM-' + sku.slice(-8)
  const late = 'MUON-' + sku.slice(-8)
  await page.goto('/san-pham/' + product.id)
  const tracking = page.getByRole('region', { name: 'Theo dõi lô và hạn dùng', exact: true })
  await expect(tracking.getByText('Chưa bật', { exact: true })).toBeVisible()
  await confirm(page, 'Bật theo dõi lô')
  await expect(tracking.getByText('Đã bật', { exact: true })).toBeVisible()
  await tracking.getByRole('link', { name: 'Xem lô của sản phẩm', exact: true }).click()
  await expect(page.getByText(/Không tìm thấy lô phù hợp/)).toBeVisible()

  await page.goto('/ton-kho/chung-tu/moi')
  await page.getByLabel('Kho', { exact: true }).selectOption(warehouse.id)
  await selectProduct(page, sku)
  await page.getByLabel('Số lượng', { exact: true }).fill('6')
  await page.getByLabel('Giá vốn (VND)', { exact: true }).fill('10')
  for (const [index, lot, amount, expiry] of [[1, early, '4', 7], [2, late, '2', 90]] as const) {
    await page.getByRole('button', { name: 'Thêm lô', exact: true }).click()
    const fields = page.getByRole('group', { name: 'Lô ' + index, exact: true })
    await fields.getByLabel('Mã lô', { exact: true }).fill(lot)
    await fields.getByLabel('Số lượng lô', { exact: true }).fill(amount)
    await fields.getByLabel('Hạn sử dụng', { exact: true }).fill(offsetDate(expiry))
  }
  if (browserName === 'chromium') await inspect(page, '../.work/v3/review/d-lot-receipt')
  const receipt = await postStock(page)

  await page.goto('/lo-hang?productId=' + product.id)
  await page.getByRole('combobox', { name: 'Kho', exact: true }).selectOption(warehouse.id)
  await page.getByRole('combobox', { name: 'Tình trạng hạn dùng', exact: true }).selectOption('expiring')
  await page.getByRole('button', { name: 'Áp dụng lọc', exact: true }).click()
  await expect(page).toHaveURL(/expiryState=expiring/)
  const lots = page.getByRole('table', { name: 'Tồn kho theo lô', exact: true })
  await expect(lots.getByRole('row').filter({ hasText: early })).toContainText('Sắp hết hạn')
  await expect(lots.getByRole('row').filter({ hasText: late })).toHaveCount(0)
  if (browserName === 'chromium') await inspect(page, '../docs/screenshots/v3-d-lots')
  await lots.getByRole('link', { name: early, exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Lô ' + early, exact: true })).toBeVisible()
  const movements = page.getByRole('table', { name: 'Biến động lô hàng', exact: true })
  await expect(movements.getByRole('row').filter({ hasText: receipt.number })).toContainText('+4')
  if (browserName === 'chromium') await inspect(page, '../docs/screenshots/v3-d-lot-trace')
  await movements.getByRole('link', { name: receipt.number, exact: true }).click()
  await expect(page.getByRole('heading', { name: receipt.number, exact: true })).toBeVisible()

  const created = await request<Order>('/orders', { requestId: randomUUID(), kind: 2, partnerId, warehouseId: warehouse.id,
    lines: [{ productId: product.id, quantity: 5, unitPrice: 20 }] })
  const orderPath = '/orders/' + created.order.id
  const submitted = await request<Order>(orderPath + '/submit', { version: created.order.version })
  await request<Order>(orderPath + '/approve', { version: submitted.order.version })
  await page.goto('/ban-hang/' + created.order.id)
  await page.getByRole('spinbutton', { name: new RegExp(sku) }).fill('5')
  await expect(page.getByText(/sớm nhất \(FEFO\)/)).toBeVisible()
  await confirm(page, 'Ghi sổ giao hàng')
  await expect(page.getByRole('heading', { name: 'Trả hàng', exact: true })).toBeVisible()
  await page.getByRole('spinbutton', { name: new RegExp(sku) }).fill('2')
  await page.getByRole('button', { name: 'Thêm lô', exact: true }).click()
  const returnedLot = page.getByLabel('Mã lô', { exact: true })
  await returnedLot.fill(late)
  await confirm(page, 'Ghi sổ trả hàng')
  await expect(page.getByRole('alert')).toContainText('Không đủ số lượng lô thực tế')
  await expect(returnedLot).toHaveValue(late)
  await returnedLot.fill(early)
  await confirm(page, 'Ghi sổ trả hàng')
  await expect(page.getByRole('status').filter({ hasText: 'Đã cập nhật chứng từ.' })).toBeVisible()
  const afterReturn = await request<{ items: { lotCode: string; onHand: number }[] }>('/inventory/lots?' + new URLSearchParams({ productId: product.id, warehouseId: warehouse.id }))
  expect(afterReturn.items).toEqual(expect.arrayContaining([
    expect.objectContaining({ lotCode: early, onHand: 2 }), expect.objectContaining({ lotCode: late, onHand: 1 }),
  ]))

  await page.goto('/ton-kho/chung-tu/moi')
  await page.getByLabel('Loại phiếu', { exact: true }).selectOption('5')
  await page.getByLabel('Kho', { exact: true }).selectOption(warehouse.id)
  await page.getByLabel('Ghi chú', { exact: true }).fill('Đếm thực tế từng lô')
  await selectProduct(page, sku)
  await page.getByLabel('Số lượng đếm', { exact: true }).fill('1')
  await page.getByRole('button', { name: 'Thêm 2 lô còn tồn', exact: true }).click()
  const earlyCount = page.getByRole('group', { name: 'Lô 1', exact: true })
  const lateCount = page.getByRole('group', { name: 'Lô 2', exact: true })
  await expect(earlyCount.getByLabel('Mã lô', { exact: true })).toHaveValue(early)
  await expect(lateCount.getByLabel('Mã lô', { exact: true })).toHaveValue(late)
  await expect(earlyCount.getByLabel('Số lượng thực đếm')).toHaveValue('')
  await earlyCount.getByLabel('Số lượng thực đếm').fill('0')
  await lateCount.getByLabel('Số lượng thực đếm').fill('1')
  const count = await postStock(page)

  await page.goto('/lo-hang?productId=' + product.id)
  await expect(lots.getByRole('link', { name: late, exact: true })).toBeVisible()
  await expect(lots.getByRole('link', { name: early, exact: true })).toHaveCount(0)
  await page.getByRole('checkbox', { name: 'Chỉ lô còn tồn', exact: true }).uncheck()
  await page.getByRole('button', { name: 'Áp dụng lọc', exact: true }).click()
  await lots.getByRole('link', { name: early, exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Lô ' + early, exact: true })).toBeVisible()
  await expect(movements.getByRole('row').filter({ hasText: count.number })).toContainText('-2')
})
