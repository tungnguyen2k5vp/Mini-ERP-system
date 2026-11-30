import { expect, test } from '@playwright/test'
import AxeBuilder from '@axe-core/playwright'
import { login } from './session'

test('product lookup uses bounded requests, keyboard selection and a readable mobile layout', async ({ page, browserName }) => {
  await login(page)
  const metadata = page.waitForResponse(response => response.url().includes('/orders/options?') && response.url().includes('includeProducts=false'))
  await page.goto('/mua-hang/moi')
  expect((await (await metadata).json()).products).toEqual([])
  const input = page.getByRole('combobox', { name: 'Sản phẩm 1', exact: true })
  const lookup = page.waitForResponse(response => response.url().includes('/orders/product-search?') && response.url().includes('search=VP-01-02'))
  await input.fill('VP-01-02')
  const result = await (await lookup).json()
  expect(result.items).toHaveLength(1)
  await expect(page.getByRole('option', { name: /^VP-01-02/ })).toBeVisible()
  await input.press('ArrowDown')
  await input.press('Enter')
  await expect(input).toHaveValue(/^VP-01-02 ·/)
  await expect(page.getByLabel('Đơn giá (VND)', { exact: true })).not.toHaveValue('0')
  const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()
  expect(axe.violations).toEqual([])
  if (browserName === 'chromium') await page.screenshot({ path: '../docs/screenshots/v3-a-order-1280.png', fullPage: true, scale: 'css' })
  await page.setViewportSize({ width: 390, height: 844 })
  await input.fill('VP-01')
  await expect(page.getByRole('listbox', { name: 'Kết quả sản phẩm' }).getByRole('option').first()).toBeVisible()
  const geometry = await page.evaluate(() => ({ viewport: innerWidth, width: document.documentElement.scrollWidth,
    overflow: [...document.querySelectorAll('main *')].map(element => ({ tag: element.tagName, id: element.id,
      className: element.className, right: element.getBoundingClientRect().right })).filter(item => item.right > innerWidth + 1).slice(0, 12),
  }))
  expect(geometry.width, JSON.stringify(geometry)).toBeLessThanOrEqual(geometry.viewport)
  if (browserName === 'chromium') await page.screenshot({ path: '../docs/screenshots/v3-a-product-390.png', fullPage: true, scale: 'css' })
  await input.press('Escape')
  await input.fill('V3-NO-SUCH-SKU-000')
  await expect(page.getByText('Không có sản phẩm phù hợp.', { exact: true })).toBeVisible()
})

test('rotating refresh cookie is coordinated between tabs and preserves both forms', async ({ page, context }) => {
  await login(page)
  await page.goto('/mua-hang/moi')
  await page.getByLabel('Ghi chú', { exact: true }).fill('Nháp ở thẻ thứ nhất')
  const other = await context.newPage()
  await other.goto('/mua-hang/moi')
  await other.getByLabel('Ghi chú', { exact: true }).fill('Nháp ở thẻ thứ hai')
  const refreshStatuses: number[] = []
  context.on('response', response => { if (response.url().endsWith('/auth/refresh')) refreshStatuses.push(response.status()) })
  const expired = new WeakSet<object>()
  // Simulate an expired bearer once per tab; rotation and the retried lookup use the real backend.
  await context.route('**/api/v1/orders/product-search?**', async route => {
    const owner = route.request().frame().page()
    if (!expired.has(owner)) { expired.add(owner); await route.fulfill({ status: 401, body: '' }) }
    else await route.continue()
  })
  await Promise.all([page, other].map(tab => tab.getByRole('combobox', { name: 'Sản phẩm 1', exact: true }).fill('VP-01-02')))
  await Promise.all([page, other].map(tab => expect(tab.getByRole('option', { name: /^VP-01-02/ })).toBeVisible()))
  expect(refreshStatuses).toEqual([200, 200])
  await expect(page.getByLabel('Ghi chú', { exact: true })).toHaveValue('Nháp ở thẻ thứ nhất')
  await expect(other.getByLabel('Ghi chú', { exact: true })).toHaveValue('Nháp ở thẻ thứ hai')
})

test('a revoked server session hides private routes and resumes the same draft after login', async ({ page, context }) => {
  await login(page)
  await page.goto('/mua-hang/moi')
  await page.getByLabel('Ghi chú', { exact: true }).fill('Giữ nội dung khi xác thực lại')
  const other = await context.newPage()
  await other.goto('/tai-khoan')
  await other.getByRole('button', { name: 'Đăng xuất', exact: true }).click()
  await expect(other.getByRole('heading', { name: 'Đăng nhập', exact: true })).toBeVisible()
  await page.getByRole('combobox', { name: 'Sản phẩm 1', exact: true }).fill('VP-01-02')
  await expect(page.getByRole('heading', { name: 'Đăng nhập lại', exact: true })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Điều hướng chính' })).not.toBeVisible()
  await page.getByLabel('Mật khẩu', { exact: true }).fill(process.env.MINIERP_E2E_PASSWORD!)
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Lập đơn mua hàng', exact: true })).toBeVisible()
  await expect(page.getByLabel('Ghi chú', { exact: true })).toHaveValue('Giữ nội dung khi xác thực lại')
})

test('audit timeline filters a product and shows actual before and after values', async ({ page, browserName }) => {
  await login(page)
  await page.goto('/san-pham')
  await page.getByRole('searchbox', { name: 'Tìm sản phẩm', exact: true }).fill('VP-01-02')
  await page.getByRole('row').filter({ hasText: 'VP-01-02' }).getByRole('link').first().click()
  await page.getByRole('link', { name: 'Chỉnh sửa', exact: true }).click()
  const minimum = page.getByLabel('Tồn tối thiểu', { exact: true })
  const prior = Number(await minimum.inputValue())
  await minimum.fill(String(prior + 1))
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Chỉnh sửa', exact: true })).toBeVisible()
  const id = page.url().split('/').pop()!
  await page.goto('/nhat-ky')
  const filtered = page.waitForResponse(response => {
    const url = new URL(response.url())
    return url.pathname === '/api/v1/audit' && url.searchParams.get('search') === id && url.searchParams.get('entity') === 'Product'
  })
  await page.getByRole('searchbox', { name: 'Tìm nhật ký', exact: true }).fill(id)
  await page.getByRole('combobox', { name: 'Loại bản ghi', exact: true }).selectOption('Product')
  const response = await filtered
  expect(response.status()).toBe(200)
  const audit = await response.json()
  await expect(page.getByRole('table', { name: 'Nhật ký hệ thống', exact: true }).getByRole('row')).toHaveCount(audit.items.length + 1)
  await page.getByRole('button', { name: 'Xem dòng thời gian', exact: true }).click()
  const event = page.getByRole('list', { name: 'Dòng thời gian thay đổi' }).getByRole('listitem').first()
  await expect(event).toContainText('Sửa sản phẩm')
  await event.getByText('Xem chi tiết thay đổi', { exact: true }).click()
  await expect(event).toContainText('Tồn kho tối thiểu')
  await expect(event).toContainText('Trước: ' + prior)
  await expect(event).toContainText('Sau: ' + (prior + 1))
  await expect(event.getByRole('link', { name: 'Mở bản ghi gốc' })).toHaveAttribute('href', '/san-pham/' + id)
  if (browserName === 'chromium') await page.screenshot({ path: '../docs/screenshots/v3-a-audit-1280.png', fullPage: true, scale: 'css' })
})

test('uncoordinated concurrent cookie requests reproduce the rotation race without accepting a token twice', async ({ page, context }) => {
  await login(page)
  const other = await context.newPage()
  await other.goto('/mua-hang/moi')
  await expect(other.getByLabel('Ghi chú', { exact: true })).toBeVisible()
  let count = 0
  let release!: () => void
  const gate = new Promise<void>(resolve => { release = resolve })
  await context.route('**/api/v1/auth/refresh', async route => {
    const headers = await route.request().allHeaders()
    if (++count === 2) release()
    await gate
    await route.continue({ headers })
  })
  try {
    const responses = await Promise.all([page, other].map(tab => tab.evaluate(async () =>
      (await fetch('/api/v1/auth/refresh', { method: 'POST', headers: { 'X-MiniErp-Session': '1' } })).status)))
    expect(responses.sort()).toEqual([200, 401])
  } finally { await context.unroute('**/api/v1/auth/refresh') }
})
