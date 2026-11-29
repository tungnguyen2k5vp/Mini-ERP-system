import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { login } from './session'

async function inspect(page: Page, browser: string, name: string) {
  if (browser !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: '../.work/v3/review/d-barcode-' + name + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

test('keyboard scans register labels and enter receipts, issues, and counts in the frozen package', async ({ page, browserName }) => {
  test.setTimeout(150_000)
  page.setDefaultTimeout(15_000)
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const sku = 'ZZ-BAR-' + suffix
  const base = 'Chai ' + suffix
  const pack = 'Thùng ' + suffix
  const packCode = '00Ab' + suffix
  const baseCode = '00AB' + suffix
  await login(page)
  for (const [code, label] of [['BC-BASE-', base], ['BC-PACK-', pack]] as const) {
    await page.goto('/don-vi/moi')
    await page.getByLabel('Mã', { exact: true }).fill(code + suffix)
    await page.getByLabel('Tên', { exact: true }).fill(label)
    await page.getByRole('button', { name: 'Lưu đơn vị tính' }).click()
    await expect(page.getByRole('heading', { name: label })).toBeVisible()
  }
  await page.goto('/san-pham/moi')
  await page.getByLabel('SKU', { exact: true }).fill(sku)
  await page.getByLabel('Tên sản phẩm', { exact: true }).fill('Sản phẩm quét mã ' + suffix)
  await page.getByLabel('Nhóm hàng', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Đơn vị tính', { exact: true }).selectOption({ label: base })
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()

  const units = page.getByRole('region', { name: 'Quy cách & đơn vị' })
  await units.getByRole('button', { name: 'Thêm đơn vị quy đổi' }).click()
  await units.getByRole('combobox', { name: 'Đơn vị quy đổi', exact: true }).selectOption({ label: pack })
  await units.getByLabel('Số ' + base + ' trong một đơn vị quy đổi').fill('3')
  await units.getByRole('button', { name: 'Lưu quy cách' }).click()
  await expect(units.getByText('1 ' + pack + ' = 3 ' + base)).toBeVisible()
  const productUrl = page.url()
  const registry = page.getByRole('region', { name: 'Mã vạch', exact: true })
  for (const [code, label] of [[packCode, pack], [baseCode, base + ' · Cơ sở']] as const) {
    await registry.getByRole('button', { name: 'Đăng ký mã vạch' }).click()
    await registry.getByLabel('Giá trị mã vạch').fill(code)
    await registry.getByLabel('Đơn vị gắn với mã').selectOption({ label })
    await registry.getByRole('button', { name: 'Lưu mã vạch' }).click()
    await expect(registry.getByText(code, { exact: true })).toBeVisible()
  }
  await registry.getByRole('button', { name: 'Nhãn cho mã ' + packCode, exact: true }).click()
  const svg = registry.getByRole('img', { name: 'Nhãn Code 128 ' + packCode })
  await expect(svg).toBeVisible()
  const src = (await svg.getAttribute('src'))!
  expect(decodeURIComponent(src)).toContain('<title>Mã vạch ' + packCode + '</title>')
  await inspect(page, browserName, 'registry')

  async function scan(code: string) {
    const input = page.getByLabel('Quét mã vạch', { exact: true })
    await input.fill(code)
    await input.press('Enter')
  }
  for (const [kind, quantityLabel] of [['1', 'Số lượng'], ['2', 'Số lượng'], ['5', 'Số lượng đếm']] as const) {
    await page.goto('/ton-kho/chung-tu/moi')
    await page.getByLabel('Kho', { exact: true }).selectOption({ index: 1 })
    await page.getByLabel('Loại phiếu').selectOption(kind)
    await scan(packCode)
    await expect(page.getByRole('status').filter({ hasText: '+1 ' + pack })).toContainText(sku)
    await expect(page.getByRole('combobox', { name: 'Sản phẩm 1' })).toHaveValue(/ZZ-BAR-/)
    const quantity = page.getByLabel(quantityLabel, { exact: true })
    await expect(quantity).toHaveValue('1')
    await scan(packCode)
    await expect(quantity).toHaveValue('2')
    if (kind === '1') {
      await scan(baseCode)
      await expect(page.getByRole('alert')).toContainText('đã có trên phiếu với quy cách khác')
      await expect(quantity).toHaveValue('2')
      await scan(packCode)
      await expect(quantity).toHaveValue('3')
      await page.getByLabel('Giá vốn (VND)', { exact: true }).fill('30')
      await inspect(page, browserName, 'scan')
    }
    if (kind === '5') await page.getByLabel('Ghi chú', { exact: true }).fill('Kiểm đếm theo mã vạch')
    const responsePromise = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname.endsWith('/inventory/documents'))
    await page.getByRole('button', { name: 'Lưu phiếu nháp' }).click()
    const response = await responsePromise
    expect(response.status()).toBe(201)
    const enteredQuantity = kind === '1' ? 3 : 2
    expect(await response.json()).toMatchObject({ lines: [{ sku, quantity: enteredQuantity * 3, enteredQuantity, unitFactor: 3 }] })
    await expect(page.getByRole('button', { name: 'Ghi sổ', exact: true })).toBeVisible()
  }
  await page.goto(productUrl)
  await units.getByRole('button', { name: 'Sửa quy cách ' + pack }).click()
  await units.getByLabel('Số ' + base + ' trong một đơn vị quy đổi').fill('5')
  await units.getByRole('button', { name: 'Lưu quy cách' }).click()
  await expect(registry.getByText('Quy cách không còn phù hợp')).toBeVisible()
  await page.goto('/ton-kho/chung-tu/moi')
  await scan(packCode)
  await expect(page.getByRole('alert')).toContainText('Quy cách của mã vạch đã thay đổi')
  await expect(page.getByRole('combobox', { name: 'Sản phẩm 1' })).toHaveValue('')
})
