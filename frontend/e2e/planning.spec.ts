import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { login } from './session'

async function inspect(page: Page, browserName: string, name: string) {
  if (browserName !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: '../.work/v3/review/c-planning-' + name + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

test('planning rounds a replenishment need, rechecks stale selections and retries one purchase draft', async ({ page, context, browserName }) => {
  test.setTimeout(180_000)
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const sku = 'ZZ-HD-' + suffix
  const product = 'Giấy in khổ A4 kiểm thử'
  const warehouse = 'ZZ Kho hoạch định ' + suffix
  const supplier = 'ZZ Nhà cung cấp ' + suffix
  await page.setViewportSize({ width: 1280, height: 900 })
  await login(page)
  for (const [path, code, name, action] of [
    ['/kho/moi', 'KHO-', warehouse, 'Lưu kho hàng'],
    ['/nha-cung-cap/moi', 'NCC-', supplier, 'Lưu nhà cung cấp'],
  ]) {
    await page.goto(path!)
    await page.getByLabel('Mã', { exact: true }).fill(code + suffix)
    await page.getByLabel('Tên', { exact: true }).fill(name!)
    await page.getByRole('button', { name: action, exact: true }).click()
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }
  await page.goto('/san-pham/moi')
  await page.getByLabel('SKU', { exact: true }).fill(sku)
  await page.getByLabel('Tên sản phẩm', { exact: true }).fill(product)
  await page.getByLabel('Nhóm hàng', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Đơn vị tính', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Giá mua (VND)', { exact: true }).fill('70000')
  await page.getByLabel('Giá bán (VND)', { exact: true }).fill('100000')
  await page.getByLabel('Tồn tối thiểu', { exact: true }).fill('5')
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()
  await expect(page.getByRole('heading', { name: product, exact: true })).toBeVisible()

  await page.goto('/hoach-dinh-ton-kho')
  await page.getByLabel('SKU hoặc tên sản phẩm', { exact: true }).fill(sku)
  await page.getByRole('combobox', { name: 'Kho', exact: true }).selectOption({ label: warehouse })
  await page.getByRole('button', { name: 'Áp dụng lọc', exact: true }).click()
  const detailLink = page.getByRole('link', { name: sku + ' ' + product, exact: true })
  await detailLink.click()
  const planningDetail = page.url()
  await page.getByRole('button', { name: 'Thiết lập chính sách', exact: true }).click()
  const policy = page.getByRole('form', { name: 'Chính sách bổ sung tồn kho' })
  for (const [label, value] of [
    ['Tồn tối thiểu', '6'], ['Tồn tối đa', '30'], ['Tồn an toàn', '5'], ['Điểm đặt hàng', '10'],
    ['Tồn mục tiêu', '23'], ['Thời gian nhập hàng (ngày)', '4'], ['Số lượng đặt tối thiểu', '8'], ['Bội số đặt hàng', '5'],
  ]) await policy.getByLabel(label!, { exact: true }).fill(value!)
  await policy.getByRole('combobox', { name: 'Nhà cung cấp ưu tiên', exact: true }).selectOption({ label: supplier })
  await inspect(page, browserName, 'policy')
  await policy.getByRole('button', { name: 'Lưu chính sách', exact: true }).click()
  await expect(page.getByText('Đã lưu chính sách bổ sung.', { exact: true })).toBeVisible()
  await expect(page.getByText('Đề xuất mua 25', { exact: true })).toBeVisible()
  await inspect(page, browserName, 'detail')
  await page.getByRole('link', { name: 'Quay lại hoạch định', exact: true }).click()
  const forecast = page.getByRole('list', { name: 'Dự báo tồn kho', exact: true })
  await expect(forecast.getByRole('listitem')).toHaveCount(1)
  await expect(forecast.getByText('Đề xuất mua 25', { exact: true })).toBeVisible()
  const select = forecast.getByRole('checkbox', { name: 'Chọn đề xuất ' + sku + ' tại ' + warehouse, exact: true })
  await select.check()
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    if (browserName === 'chromium') {
      const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()
      expect(axe.violations).toEqual([])
      await page.evaluate(() => window.scrollTo(0, 0))
      await page.screenshot({ path: '../docs/screenshots/v3-c-planning-' + width + '.png', fullPage: true, scale: 'css' })
    }
  }
  await page.setViewportSize({ width: 1280, height: 900 })

  const other = await context.newPage()
  try {
    await other.goto(planningDetail)
    await other.getByRole('button', { name: 'Sửa chính sách', exact: true }).click()
    await other.getByLabel('Tồn mục tiêu', { exact: true }).fill('28')
    await other.getByRole('button', { name: 'Lưu chính sách', exact: true }).click()
    await expect(other.getByText('Đề xuất mua 30', { exact: true })).toBeVisible()
  } finally {
    await other.close()
  }
  const endpoint = '**/api/v1/inventory/planning/purchase-drafts'
  const create = page.getByRole('button', { name: 'Tạo đơn mua nháp', exact: true })
  const stale = page.waitForResponse(response => response.request().method() === 'POST' && response.url().endsWith('/purchase-drafts'))
  await create.click()
  expect((await stale).status()).toBe(409)
  await expect(select).toBeChecked()
  await page.getByRole('button', { name: 'Tải lại và tính lại đề xuất', exact: true }).click()
  await expect(forecast.getByText('Đề xuất mua 30', { exact: true })).toBeVisible()
  await expect(select).toBeChecked()

  const committed: { requestId?: string; orders?: { id: number; number: string }[] } = {}
  await page.route(endpoint, async route => {
    const response = await route.fetch()
    if (response.ok()) Object.assign(committed, await response.json())
    await route.abort()
  }, { times: 1 })
  await create.click()
  await expect(page.getByRole('alert')).toContainText('Mất kết nối')
  expect(committed.orders).toHaveLength(1)
  await expect(select).toBeChecked()
  const retry = page.waitForRequest(request => request.method() === 'POST' && request.url().endsWith('/purchase-drafts'))
  await create.click()
  expect((await retry).postDataJSON().requestId).toBe(committed.requestId)
  const result = page.getByRole('status').filter({ hasText: 'Đã tạo 1 đơn mua nháp.' })
  const order = committed.orders![0]!
  const orderLink = result.getByRole('link', { name: order.number, exact: true })
  await expect(orderLink).toHaveAttribute('href', '/mua-hang/' + order.id)
  await expect(forecast.getByText('Các đơn mua đã có đủ để đáp ứng nhu cầu.', { exact: true })).toBeVisible()
  await expect(select).toHaveCount(0)
  await orderLink.click()
  await expect(page.getByRole('heading', { name: order.number, exact: true })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Tiến trình đơn hàng' }).locator('[aria-current]')).toHaveText('Nháp')
  const lines = page.getByRole('table', { name: 'Dòng đơn hàng', exact: true }).getByRole('row').filter({ hasText: sku })
  await expect(lines.getByRole('cell', { name: '30', exact: true })).toBeVisible()
  await page.goto(planningDetail)
  const source = page.getByRole('list', { name: 'Đơn hàng nguồn', exact: true })
  await expect(source.getByRole('link', { name: order.number, exact: true })).toHaveAttribute('href', '/mua-hang/' + order.id)
  await expect(source.getByText('Đơn mua đang chuẩn bị', { exact: true })).toBeVisible()
  const figures = page.getByRole('region', { name: 'Dự báo số lượng', exact: true })
  await expect(figures.locator('dl > div').filter({ hasText: 'Tồn thực tế' }).locator('dd')).toHaveText('0')
  await expect(figures.locator('dl > div').filter({ hasText: 'Hàng đang về' }).locator('dd')).toHaveText('0')
})
