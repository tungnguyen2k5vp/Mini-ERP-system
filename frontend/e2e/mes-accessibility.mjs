import assert from 'node:assert/strict'
import console from 'node:console'
import { randomUUID } from 'node:crypto'
import { createRequire } from 'node:module'
import process from 'node:process'

const loadCommonJs = createRequire(import.meta.url)
const { chromium, firefox, webkit, devices } = loadCommonJs('playwright')
const AxeBuilder = loadCommonJs('@axe-core/playwright').default
const origin = 'http://localhost:5186'
const root = '/api/v1/mes'
let scans = 0
assert(process.env.MINIERP_E2E_EMAIL && process.env.MINIERP_E2E_PASSWORD, 'Load scripts/local-env.ps1 first.')

async function scan(page, name) {
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    assert(await page.evaluate(() => globalThis.document.documentElement.scrollWidth <= globalThis.innerWidth), name + ': page overflow')
    const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
    assert.deepEqual(results.violations.map(row => ({ id: row.id, targets: row.nodes.map(node => node.target) })), [], name)
    scans++
    console.log(`${page.context().browser().browserType().name()} ${name} ${width}px: WCAG passed`)
  }
}

async function run() {
  for (const [type, device] of [[chromium, 'Desktop Chrome'], [firefox, 'Desktop Firefox'], [webkit, 'Desktop Safari']]) {
    // ponytail: Match the Windows renderer workaround in playwright.config.ts until the driver is upgraded.
    const options = type === chromium ? { channel: process.env.CI ? undefined : 'chrome' } :
      type === firefox && process.platform === 'win32' ? { firefoxUserPrefs: {
        'gfx.webrender.software': true, 'layers.acceleration.disabled': true, 'gfx.webrender.all': false,
      } } : {}
    const browser = await type.launch(options)
    try {
      const context = await browser.newContext({ ...devices[device], locale: 'vi-VN', timezoneId: 'Asia/Ho_Chi_Minh' })
      const page = await context.newPage()
      await page.goto(origin + '/dang-nhap')
      await page.getByLabel('Email', { exact: true }).fill(process.env.MINIERP_E2E_EMAIL)
      await page.getByLabel('Mật khẩu', { exact: true }).fill(process.env.MINIERP_E2E_PASSWORD)
      const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
      await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
      const headers = { authorization: 'Bearer ' + (await (await signedIn).json()).accessToken }
      await page.getByRole('heading', { name: 'Tổng quan hoạt động', exact: true }).waitFor()
      async function api(path, data) {
        const response = data === undefined ? await context.request.get(origin + root + path, { headers }) :
          await context.request.post(origin + root + path, { headers, data })
        assert(response.ok(), `${path}: HTTP ${response.status()}`)
        return response.json()
      }
      const products = await api('/products?search=VP-01-01')
      const product = products.items.find(row => row.sku === 'VP-01-01')
      assert(product, 'Seed the test catalog first.')
      const serials = Array.from({ length: 10 }, (_, index) => `A11Y-${randomUUID().slice(0, 8).toUpperCase()}-${index}`)
      const { order } = await api('/orders', { requestId: randomUUID(), productId: product.id, serials })
      await api(`/orders/${order.id}/release`, { version: order.version })

      await page.goto(origin + '/san-xuat?search=' + order.number)
      await page.getByRole('link', { name: order.number, exact: true }).waitFor()
      await scan(page, 'list')
      await page.goto(origin + '/san-xuat/moi')
      await page.getByRole('combobox', { name: 'Sản phẩm', exact: true }).fill(product.sku)
      await page.getByRole('option', { name: new RegExp('^' + product.sku + '\\b') }).click()
      await page.getByRole('textbox', { name: /^Danh sách serial/ }).fill(serials[0] + '\n' + serials[0])
      await page.getByText(/Dòng 2 có serial trùng/).waitFor()
      await scan(page, 'create-invalid')
      await page.goto(origin + '/san-xuat/lenh/' + order.id)
      await page.getByRole('button', { name: serials[0], exact: true }).click()
      await page.getByText('Trạm giả lập · ASSEMBLY-01', { exact: true }).waitFor()
      await scan(page, 'order-station')

      const event = (serial, stationCode, outcome = 1) => ({ eventId: randomUUID(), serial, stationCode, outcome })
      const events = []
      for (let index = 0; index < 9; index++) {
        events.push(event(serials[index], 'ASSEMBLY-01'))
        if (index === 8) continue
        events.push(event(serials[index], 'INSPECTION-01', index < 6 ? 1 : 2))
        if (index === 7) continue
        if (index === 6) events.push(event(serials[index], 'INSPECTION-01'))
        events.push(event(serials[index], 'PACKAGING-01'))
      }
      await api(`/orders/${order.id}/events/batch`, { events })
      await page.goto(origin + '/san-xuat/chat-luong?orderId=' + order.id)
      await page.getByRole('button', { name: 'Xem lần đầu · Kiểm tra · 75%', exact: true }).waitFor()
      await scan(page, 'quality')
      await page.getByRole('button', { name: /Xem mọi lượt · Kiểm tra/ }).click()
      const sources = page.getByRole('table', { name: 'Sự kiện chất lượng', exact: true })
      await sources.getByRole('link', { name: serials[6], exact: true }).first().waitFor()
      await scan(page, 'quality-sources')
      await sources.getByRole('link', { name: serials[6], exact: true }).first().click()
      await page.getByRole('table', { name: 'Sự kiện của serial', exact: true }).waitFor()
      await scan(page, 'serial-trace')
    } finally { await browser.close() }
  }
  assert.equal(scans, 36, 'Run all six views at both sizes on three engines.')
  console.log(`Passed: ${scans}, Failed: 0, Skipped: 0 (MES WCAG/overflow checks)`)
}

run().catch(error => { console.error(error.message.split('\n')[0]); process.exitCode = 1 })
