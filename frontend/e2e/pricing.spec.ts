import { randomBytes } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { selectProduct } from './product'
import { login } from './session'

async function inspectEditor(page: Page, browserName: string, name: string) {
  if (browserName !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: '../.work/v3/review/' + name + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

test('group pricing resolves by quantity, preserves quote snapshots and handles concurrent edits', async ({ page, context, browserName }) => {
  test.setTimeout(180_000)
  const suffix = randomBytes(4).toString('hex').toUpperCase()
  const sku = 'ZZ-BG-' + suffix
  const productName = 'Giấy in kiểm thử bảng giá'
  const customer = 'ZZ Khách hàng ' + suffix
  const groupCode = 'NH-' + suffix
  const groupName = 'Đối tác phân phối kiểm thử'
  const listCode = 'BG-' + suffix
  const listName = 'Giá theo sản lượng đối tác'

  await page.setViewportSize({ width: 1280, height: 900 })
  await login(page)
  await page.goto('/san-pham/moi')
  await page.getByLabel('SKU', { exact: true }).fill(sku)
  await page.getByLabel('Tên sản phẩm', { exact: true }).fill(productName)
  await page.getByLabel('Nhóm hàng', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Đơn vị tính', { exact: true }).selectOption({ index: 1 })
  await page.getByLabel('Giá bán (VND)', { exact: true }).fill('120000')
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()
  await expect(page.getByRole('heading', { name: productName, exact: true })).toBeVisible()
  const productUrl = page.url()

  await page.goto('/khach-hang/moi')
  await page.getByLabel('Mã', { exact: true }).fill('KH-' + suffix)
  await page.getByLabel('Tên', { exact: true }).fill(customer)
  await page.getByRole('button', { name: 'Lưu khách hàng', exact: true }).click()
  await expect(page.getByRole('heading', { name: customer, exact: true })).toBeVisible()

  await page.goto('/bang-gia')
  await page.getByRole('button', { name: 'Tạo nhóm khách hàng', exact: true }).click()
  await page.getByLabel('Mã', { exact: true }).fill(groupCode)
  await page.getByLabel('Tên', { exact: true }).fill(groupName)
  await page.getByLabel(/^Khách hàng trong nhóm/).selectOption({ label: customer })
  await page.getByRole('button', { name: 'Thêm khách hàng', exact: true }).click()
  await expect(page.getByRole('list', { name: 'Thành viên nhóm' })).toContainText(customer)
  await inspectEditor(page, browserName, 'group-form')
  await page.getByRole('button', { name: 'Lưu nhóm khách hàng', exact: true }).click()
  await expect(page.getByText('Đã lưu nhóm ' + groupName + '.', { exact: true })).toBeVisible()

  await page.getByRole('link', { name: 'Tạo bảng giá', exact: true }).click()
  await page.getByLabel('Mã', { exact: true }).fill(listCode)
  await page.getByLabel('Tên', { exact: true }).fill(listName)
  await page.getByLabel('Phạm vi áp dụng', { exact: true }).selectOption('group')
  await page.getByRole('searchbox', { name: 'Tìm nhóm theo mã hoặc tên', exact: true }).fill(groupCode)
  await page.getByLabel('Nhóm khách hàng', { exact: true }).selectOption({ label: groupCode + ' · ' + groupName })
  await selectProduct(page, sku)
  const amounts = page.getByLabel('Đơn giá (VND)', { exact: true })
  await amounts.fill('95000')
  await page.getByRole('button', { name: 'Thêm mức giá', exact: true }).click()
  await selectProduct(page, sku, 2)
  await page.getByLabel('Số lượng tối thiểu', { exact: true }).nth(1).fill('10')
  await amounts.nth(1).fill('80000')
  await inspectEditor(page, browserName, 'price-list-form')
  await page.getByRole('button', { name: 'Lưu bảng giá', exact: true }).click()
  await expect(page.getByRole('heading', { name: listName, exact: true })).toBeVisible()
  await expect(page.getByText('Nhóm · ' + groupName, { exact: true })).toBeVisible()
  const listUrl = page.url()
  const tiers = page.getByRole('table', { name: 'Các mức giá', exact: true })
  await expect(tiers.getByText(sku, { exact: true })).toHaveCount(2)
  await expect(tiers.getByText('80.000', { exact: true })).toBeVisible()

  async function changeTierInAnotherTab(amount: string) {
    const other = await context.newPage()
    try {
      await other.goto(listUrl)
      await other.getByRole('button', { name: 'Sửa bảng giá', exact: true }).click()
      await other.getByLabel('Đơn giá (VND)', { exact: true }).nth(1).fill(amount)
      await other.getByRole('button', { name: 'Lưu bảng giá', exact: true }).click()
      await expect(other.getByRole('table', { name: 'Các mức giá' })
        .getByText(Number(amount).toLocaleString('vi-VN'), { exact: true })).toBeVisible()
    } finally {
      await other.close()
    }
  }

  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    if (browserName === 'chromium') {
      const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()
      expect(axe.violations).toEqual([])
      await page.evaluate(() => window.scrollTo(0, 0))
      await page.screenshot({ path: '../docs/screenshots/v3-b-pricing-' + width + '.png', fullPage: true, scale: 'css' })
    }
    if (width === 390) {
      const mobileTiers = page.getByRole('list', { name: 'Mức giá trên điện thoại', exact: true })
      await expect(mobileTiers).toContainText('80.000 VND')
      await expect(mobileTiers).toContainText('95.000 VND')
    }
  }
  await page.setViewportSize({ width: 1280, height: 900 })
  await page.getByRole('link', { name: 'Nhật ký thay đổi', exact: true }).click()
  await expect(page.getByLabel('Loại bản ghi', { exact: true })).toHaveValue('PriceList')
  await expect(page.getByRole('table', { name: 'Nhật ký hệ thống' }).getByText('Tạo bảng giá', { exact: true })).toBeVisible()

  await page.goto('/bao-gia/moi')
  await page.getByLabel('Khách hàng', { exact: true }).selectOption({ label: customer })
  await page.getByLabel('Kho thực hiện', { exact: true }).selectOption({ index: 1 })
  await selectProduct(page, sku)
  await expect(amounts).toHaveValue('95000')
  await page.getByLabel('Số lượng', { exact: true }).fill('10')
  await expect(amounts).toHaveValue('80000')
  await expect(page.getByText('Giá tự động · ' + listCode, { exact: true })).toBeVisible()
  await inspectEditor(page, browserName, 'quotation-form')
  const saveQuote = page.getByRole('button', { name: 'Lưu báo giá nháp', exact: true })
  const createQuote = '**/api/v1/quotations'
  const committed: { status?: number; quotation?: { id: number; number: string } } = {}
  await page.route(createQuote, async route => {
    if (route.request().method() !== 'POST') return route.continue()
    const response = await route.fetch()
    committed.status = response.status()
    if (response.ok()) committed.quotation = (await response.json()).quotation
    await route.abort()
  })
  await saveQuote.click()
  await expect(page.getByRole('alert')).toContainText('Mất kết nối')
  await page.unroute(createQuote)
  expect(committed.status).toBe(201)
  expect(committed.quotation).toBeDefined()
  await expect(page.getByLabel('Số lượng', { exact: true })).toHaveValue('10')
  await expect(amounts).toHaveValue('80000')
  await changeTierInAnotherTab('79000')
  await page.getByRole('button', { name: 'Dùng giá hiện hành', exact: true }).click()
  await expect(amounts).toHaveValue('79000')
  await saveQuote.click()
  await expect(page).toHaveURL(new URL('/bao-gia/' + committed.quotation!.id, listUrl).href)
  await expect(page.getByRole('heading', { name: committed.quotation!.number, exact: true })).toBeVisible()
  const quoteUrl = page.url()
  const quoteLines = page.getByRole('table', { name: 'Dòng hàng báo giá', exact: true })
  await expect(quoteLines.getByRole('cell').nth(3)).toContainText('80.000')
  const source = quoteLines.getByRole('link', { name: listCode, exact: true })
  await expect(source).toHaveAttribute('href', new URL(listUrl).pathname)
  await source.click()

  const edit = page.getByRole('button', { name: 'Sửa bảng giá', exact: true })
  const saveList = page.getByRole('button', { name: 'Lưu bảng giá', exact: true })
  await edit.click()
  await page.getByLabel('Tên', { exact: true }).fill('Tên sửa chưa lưu')
  await Promise.all([
    page.waitForEvent('dialog').then(dialog => dialog.dismiss()),
    page.getByRole('navigation', { name: 'Điều hướng chính' }).getByRole('link', { name: 'Bảng giá', exact: true }).click(),
  ])
  await expect(page.getByLabel('Tên', { exact: true })).toHaveValue('Tên sửa chưa lưu')
  await changeTierInAnotherTab('76000')

  await saveList.click()
  await expect(page.getByRole('alert')).toContainText('Bản ghi đã thay đổi')
  await expect(page.getByLabel('Tên', { exact: true })).toHaveValue('Tên sửa chưa lưu')
  page.once('dialog', dialog => void dialog.accept())
  await page.getByRole('button', { name: 'Bỏ thay đổi và tải bản mới', exact: true }).click()
  await expect(amounts.nth(1)).toHaveValue('76000')
  await expect(page.getByLabel('Tên', { exact: true })).toHaveValue(listName)
  await page.getByRole('button', { name: 'Hủy', exact: true }).click()

  await page.goto(quoteUrl)
  await expect(quoteLines.getByRole('cell').nth(3)).toContainText('80.000')
  await page.getByRole('button', { name: 'Sửa báo giá', exact: true }).click()
  await page.getByLabel('Ghi chú', { exact: true }).fill('Chỉ bổ sung ghi chú')
  await expect(amounts).toHaveValue('80000')
  await saveQuote.click()
  await expect(page.getByText('Chỉ bổ sung ghi chú', { exact: true })).toBeVisible()
  await expect(source).toHaveAttribute('href', new URL(listUrl).pathname)
  await expect(quoteLines.getByRole('cell').nth(3)).toContainText('80.000')

  await page.goto(productUrl)
  await page.getByRole('link', { name: 'Chỉnh sửa', exact: true }).click()
  await page.getByRole('checkbox', { name: 'Đang sử dụng', exact: true }).uncheck()
  await page.getByRole('button', { name: 'Lưu sản phẩm', exact: true }).click()
  await expect(page.getByText('Ngừng sử dụng', { exact: true })).toBeVisible()
  await page.goto(listUrl)
  await edit.click()
  await expect(page.getByText(/^Sản phẩm đã ngừng sử dụng/)).toHaveCount(2)
  await page.getByRole('checkbox', { name: 'Bật áp dụng', exact: true }).uncheck()
  await saveList.click()
  await expect(page.getByText('Đã tắt', { exact: true })).toBeVisible()
  await expect(tiers.getByText('76.000', { exact: true })).toBeVisible()
})
