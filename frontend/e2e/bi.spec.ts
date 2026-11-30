import { randomBytes, randomUUID } from 'node:crypto'
import { inflateRawSync } from 'node:zlib'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { login } from './session'

const apiPath = '/api/v1'
const sales = '/reports/bi/sales'
type Option = { id: string; name: string }
type Order = { order: { id: number; number: string; version: string } }

async function admin(page: Page) {
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await login(page)
  const { accessToken } = await (await signedIn).json()
  return async function request<T>(path: string, data?: unknown): Promise<T> {
    const result = await page.request.fetch(apiPath + path, { method: data ? 'POST' : 'GET', headers: { authorization: 'Bearer ' + accessToken }, data })
    expect(result.ok(), path + ' → ' + result.status() + ': ' + (result.ok() ? '' : await result.text())).toBe(true)
    return result.json()
  }
}

async function inspect(page: Page, label: string, browser: string) {
  if (browser !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    const findings = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()
    expect(findings.violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: '../docs/screenshots/v3-e-bi-' + label + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

function sheet(buffer: Buffer) {
  const end = buffer.lastIndexOf(Buffer.from('504b0506', 'hex'))
  expect(end).toBeGreaterThan(0)
  let offset = buffer.readUInt32LE(end + 16)
  const entries = buffer.readUInt16LE(end + 10)
  for (let index = 0; index < entries; index++) {
    const nameLength = buffer.readUInt16LE(offset + 28)
    const name = buffer.toString('utf8', offset + 46, offset + 46 + nameLength)
    if (name === 'xl/worksheets/sheet1.xml') {
      const local = buffer.readUInt32LE(offset + 42)
      const start = local + 30 + buffer.readUInt16LE(local + 26) + buffer.readUInt16LE(local + 28)
      const contents = buffer.subarray(start, start + buffer.readUInt32LE(offset + 20))
      return (buffer.readUInt16LE(offset + 10) === 0 ? contents : inflateRawSync(contents)).toString('utf8')
    }
    offset += 46 + nameLength + buffer.readUInt16LE(offset + 30) + buffer.readUInt16LE(offset + 32)
  }
  throw new Error('Missing workbook sheet.')
}

test('applied BI filters agree with posted sales, source drill-down and the Excel workbook', async ({ page, browserName }) => {
  test.setTimeout(120_000)
  page.setDefaultTimeout(15_000)
  const request = await admin(page)
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const [categories, units, warehouses] = await Promise.all([
    request<Option[]>('/categories/options'), request<Option[]>('/units/options'), request<Option[]>('/warehouses/options'),
  ])
  const warehouseId = warehouses.find(row => row.name === 'Kho Hà Nội')?.id ?? warehouses[0]!.id
  const [product, customer, other] = await Promise.all([
    request<{ id: string }>('/products', { sku: 'ZZ-BI-' + suffix, name: 'Hàng phân tích ' + suffix, categoryId: categories[0]!.id,
      unitId: units[0]!.id, purchasePrice: 10, salePrice: 20, minimumStock: 0, isActive: true }),
    ...['Dùng', 'Bỏ'].map((name, index) => request<{ id: string }>('/customers', { code: 'ZZ-BI-KH' + index + '-' + suffix,
      name: 'Khách BI ' + name + ' ' + suffix, creditLimit: 10_000, paymentTermsDays: 10, isActive: true })),
  ])
  const productId = product!.id
  const receipt = await request<{ document: { id: number; version: string } }>('/inventory/documents', {
    requestId: randomUUID(), kind: 1, warehouseId, lines: [{ productId, quantity: 3, unitCost: 10 }],
  })
  await request('/inventory/documents/' + receipt.document.id + '/post', { version: receipt.document.version })
  const order = await request<Order>('/orders', { requestId: randomUUID(), kind: 2, partnerId: customer!.id, warehouseId,
    lines: [{ productId, quantity: 3, unitPrice: 20 }] })
  const orderPath = '/orders/' + order.order.id
  const submitted = await request<Order>(orderPath + '/submit', { version: order.order.version })
  await request(orderPath + '/approve', { version: submitted.order.version })
  await request(orderPath + '/fulfill', { requestId: randomUUID(), isReturn: false, lines: [{ productId, quantity: 3 }] })
  await request('/orders', { requestId: randomUUID(), kind: 2, partnerId: other!.id, warehouseId,
    lines: [{ productId, quantity: 2, unitPrice: 20 }] })

  await page.goto('/phan-tich?view=sales')
  await expect(page.getByRole('heading', { name: 'Phân tích hoạt động' })).toBeVisible()
  const filter = page.getByRole('form', { name: 'Bộ lọc phân tích' })
  await filter.getByRole('combobox', { name: 'Kho', exact: true }).selectOption(warehouseId)
  await filter.getByRole('combobox', { name: 'Khách hàng', exact: true }).selectOption(customer!.id)
  await filter.getByRole('combobox', { name: 'Nhóm theo', exact: true }).selectOption('customer')
  const applied = page.waitForResponse(response => {
    const url = new URL(response.url())
    return url.pathname === apiPath + sales && url.searchParams.get('partnerId') === customer!.id
  })
  await filter.getByRole('button', { name: 'Áp dụng lọc' }).click()
  const response = await applied
  expect(response.status(), await response.text()).toBe(200)
  expect(await response.json()).toMatchObject({ total: 1, items: [{ key: customer!.id, values: { revenue: 60, cost: 30 } }] })
  const metrics = page.getByRole('region', { name: 'Chỉ số trong kỳ' })
  await expect(metrics.getByText('60 VND', { exact: true }).first()).toBeVisible()
  const rows = page.getByRole('table', { name: 'Phân tích bán hàng' })
  await expect(rows.getByRole('row')).toHaveCount(2)
  await inspect(page, 'sales', browserName)

  const sources = page.getByRole('region', { name: 'Chứng từ nguồn', exact: true })
  const trigger = rows.getByRole('button', { name: /Xem nguồn.*Khách BI Dùng/ })
  await trigger.click()
  await expect(page).toHaveURL(new RegExp('key=' + customer!.id))
  const orderLink = sources.getByRole('link', { name: order.order.number, exact: true })
  await expect(orderLink).toHaveAttribute('href', '/ban-hang/' + order.order.id)
  await expect(sources.getByRole('heading', { name: 'Chứng từ nguồn' })).toBeFocused()
  await inspect(page, 'drill', browserName)
  await sources.getByRole('button', { name: 'Đóng nguồn' }).press('Enter')
  await expect(trigger).toBeFocused()

  await page.getByRole('button', { name: 'Lưu bộ lọc đang dùng' }).click()
  await expect(page.getByText(/Đã lưu bộ lọc đang áp dụng/)).toBeVisible()
  await filter.getByRole('combobox', { name: 'Khách hàng', exact: true }).selectOption(other!.id)
  const result = page.waitForResponse(res => new URL(res.url()).pathname === apiPath + sales + '/workbook')
  const downloaded = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Xuất Excel', exact: true }).click()
  const workbook = await result
  expect(workbook.status()).toBe(200)
  const filters = new URL(workbook.url()).searchParams
  expect(filters.get('partnerId')).toBe(customer!.id)
  expect(filters.get('page')).toBe(null)
  const xml = sheet(await workbook.body())
  expect(xml).toContain('Khách BI Dùng ' + suffix)
  expect(xml).toContain('Doanh thu thuần')
  expect(xml).toContain('<v>60')
  expect(xml).not.toContain('Khách BI Bỏ ' + suffix)
  expect((await downloaded).suggestedFilename()).toMatch(/\.xlsx$/)

  await filter.getByRole('button', { name: 'Xóa lọc', exact: true }).click()
  await page.getByRole('button', { name: 'Dùng bộ lọc đã lưu', exact: true }).click()
  await expect(filter.getByRole('combobox', { name: 'Khách hàng', exact: true })).toHaveValue(customer!.id)
  await expect(rows.getByRole('row')).toHaveCount(2)
  await page.getByRole('button', { name: 'Xóa bộ lọc đã lưu', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Dùng bộ lọc đã lưu', exact: true })).toHaveCount(0)

  const warehouseResult = page.waitForResponse(res => {
    const url = new URL(res.url())
    return url.pathname === apiPath + '/reports/bi/warehouse' && url.searchParams.get('productId') === productId
  })
  await page.goto('/phan-tich?' + new URLSearchParams({ view: 'warehouse', warehouseId, productId }))
  const warehouse = await warehouseResult
  expect(warehouse.status(), await warehouse.text()).toBe(200)
  expect(await warehouse.json()).toMatchObject({ total: 1, items: [{
    key: warehouseId + '/' + productId, values: { closingQuantity: 0, costOfGoods: 30 },
  }] })
  await expect(page.getByRole('table', { name: 'Phân tích kho hàng' })).toBeVisible()
  await inspect(page, 'warehouse', browserName)
  await page.getByRole('navigation', { name: 'Nhóm báo cáo phân tích' }).getByRole('link', { name: 'Mua hàng', exact: true }).click()
  await expect(page.getByText('Nhận đủ đúng hạn', { exact: true }).first()).toBeVisible()
  await inspect(page, 'purchasing', browserName)
})

test('BI navigation and APIs enforce the report grants and omit restricted measures', async ({ page }) => {
  const request = await admin(page)
  const email = 'bi-' + randomBytes(5).toString('hex') + '@minierp.example'
  const password = randomBytes(24).toString('base64') + 'Aa7!'
  await request('/users', { email, password, role: 'Sales Staff', displayName: 'Nhân viên bán hàng BI' })
  await page.getByRole('button', { name: 'Đăng xuất' }).click()
  await page.getByLabel('Email', { exact: true }).fill(email)
  await page.getByLabel('Mật khẩu', { exact: true }).fill(password)
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  const { accessToken } = await (await signedIn).json()
  await expect(page.getByRole('heading', { name: 'Tổng quan hoạt động' })).toBeVisible()
  await page.goto('/phan-tich?view=purchasing')
  await expect(page.getByText('Báo cáo này chưa có trong quyền truy cập của bạn.')).toBeVisible()
  const navigation = page.getByRole('navigation', { name: 'Nhóm báo cáo phân tích' })
  await expect(navigation.getByRole('link', { name: 'Mua hàng', exact: true })).toHaveCount(0)
  await navigation.getByRole('link', { name: 'Bán hàng', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Chỉ số trong kỳ' })).toBeVisible()
  await expect(page.getByText('Doanh thu thuần', { exact: true })).toHaveCount(0)
  await expect(page.getByText('Giá vốn', { exact: true })).toHaveCount(0)
  const headers = { authorization: 'Bearer ' + accessToken }
  const report = await page.request.get(apiPath + sales, { headers })
  expect(report.ok(), await report.text()).toBe(true)
  expect((await report.json()).columns.map((column: { key: string }) => column.key)).not.toContain('revenue')
  for (const path of ['', '/sources?key=denied', '/workbook']) {
    expect((await page.request.get(apiPath + '/reports/bi/purchasing' + path, { headers })).status()).toBe(403)
  }
})

test('warehouse workspace is useful without granting financial reports', async ({ page, browserName }) => {
  const request = await admin(page)
  const email = 'workspace-' + randomBytes(5).toString('hex') + '@minierp.example'
  const password = randomBytes(24).toString('base64') + 'Aa7!'
  await request('/users', { email, password, role: 'Warehouse Staff', displayName: 'Kho kiểm thử tổng quan' })
  await page.getByRole('button', { name: 'Đăng xuất' }).click()
  await page.getByLabel('Email', { exact: true }).fill(email)
  await page.getByLabel('Mật khẩu', { exact: true }).fill(password)
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  const { accessToken } = await (await signedIn).json()
  await page.goto('/tong-quan')
  await expect(page.getByRole('heading', { name: 'Tổng quan hoạt động', exact: true })).toBeVisible()
  await expect(page.getByText('SKU còn tồn hiện tại', { exact: true })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Lối tắt theo nhiệm vụ' }).getByRole('link', { name: 'Lập phiếu kho' })).toBeVisible()
  await expect(page.getByText('Phải thu cuối kỳ', { exact: true })).toHaveCount(0)
  await expect(page.getByText('Tài khoản hiện tại', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Phân tích quản trị', exact: true })).toHaveCount(0)
  const headers = { authorization: 'Bearer ' + accessToken }
  expect((await page.request.get(apiPath + '/reports/dashboard', { headers })).status()).toBe(403)
  expect((await page.request.get(apiPath + '/reports/bi/warehouse/workbook', { headers })).status()).toBe(403)
  await inspect(page, 'workspace', browserName)
})
