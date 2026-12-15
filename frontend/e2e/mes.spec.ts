import { randomBytes, randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import { expect, test, type APIResponse, type Page } from '@playwright/test'
import { login } from './session'
import type { MesBatchResult, MesEventInput, MesProductChoice } from '../src/features/mes/types'
import type { MesOrderDetail } from '../src/features/mes/shared'
import type { Page as ApiPage } from '../src/lib/api'

const prefix = '/api/v1/mes'
const screen = '/san-xuat'
const assembly = 'ASSEMBLY-01'
const inspection = 'INSPECTION-01'
const packaging = 'PACKAGING-01'

async function json<T>(response: APIResponse): Promise<T> {
  expect(response.ok(), await response.text()).toBe(true)
  return response.json()
}

async function admin(page: Page) {
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await login(page)
  const headers = { authorization: 'Bearer ' + (await (await signedIn).json()).accessToken }
  return {
    get: (path: string) => page.request.get(prefix + path, { headers }),
    post: (path: string, data: unknown) => page.request.post(prefix + path, { headers, data }),
  }
}

async function inspect(page: Page, capture: boolean, name: string) {
  // The independent test:mes:a11y runner checks full WCAG rules for these views on all three engines.
  for (const width of [1280, 390]) {
    await test.step(`Inspect MES ${name} at ${width}px`, async () => {
      await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
      if (capture) {
        await page.evaluate(() => window.scrollTo(0, 0))
        await page.screenshot({ path: join('..', 'docs', 'screenshots', `mes-${name}-${width}.png`), fullPage: true, scale: 'css' })
      }
    })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

function csv(header: string, rows: MesEventInput[]) {
  const columns = header.replace(/^\uFEFF/, '').split(',').map(column => column.toLowerCase().replace(/[^a-z]/g, ''))
  const records = rows.map(row => {
    const values: Record<string, string> = {
      eventid: row.eventId, serial: row.serial, stationcode: row.stationCode, outcome: row.outcome === 1 ? 'PASS' : 'FAIL',
      occurredatutc: '', note: row.note ?? '',
    }
    return columns.map(column => {
      expect(Object.hasOwn(values, column), 'CSV header ' + column).toBe(true)
      return values[column]
    }).join(',')
  })
  return Buffer.from([header, ...records].join('\r\n') + '\r\n', 'utf8')
}

test('create and release a serial order, reconcile a lost reply, import CSV and drill into actual quality metrics', async ({ page, browserName }) => {
  test.setTimeout(150_000)
  page.setDefaultTimeout(15_000)
  const request = await admin(page)
  const capture = browserName === 'chromium'
  const sku = 'VP-01-01'
  const run = randomBytes(5).toString('hex').toUpperCase()
  const serials = Array.from({ length: 10 }, (_, index) => `000${String(index + 1).padStart(2, '0')}-${run}`)
  await page.goto(screen)
  await page.getByRole('link', { name: 'Tạo lệnh sản xuất', exact: true }).click()
  const product = page.getByRole('combobox', { name: 'Sản phẩm', exact: true })
  await product.fill(sku)
  await page.getByRole('option', { name: new RegExp('^' + sku + '\\b') }).click()
  const manifest = page.getByRole('textbox', { name: /^Danh sách serial/ })
  await manifest.fill(serials[0] + '\n' + serials[0]!.toLowerCase())
  await expect(page.getByText(/Dòng 2 có serial trùng/)).toBeVisible()
  await expect(page.getByText('Số dòng đã nhập 2', { exact: true })).toBeVisible()
  await expect(page.getByText(/^Số lượng kế hoạch/)).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Lưu lệnh nháp' })).toBeDisabled()
  await inspect(page, capture, 'create')
  await manifest.fill(serials.join('\n').toLowerCase())
  await expect(page.getByText(/^Số lượng kế hoạch 10/)).toBeVisible()

  const createResponse = page.waitForResponse(response => new URL(response.url()).pathname === prefix + '/orders' &&
    response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Lưu lệnh nháp' }).click()
  const created = await createResponse
  expect(created.ok(), await created.text()).toBe(true)
  const { order, serials: manifestPage } = await created.json() as MesOrderDetail
  expect(manifestPage.items.map(row => row.serial)).toEqual(serials)
  await expect(page.getByRole('heading', { name: 'Lệnh ' + order.number, exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Phát hành lệnh', exact: true }).click()
  await expect(page.getByText('Đã phát hành lệnh.', { exact: true })).toBeVisible()

  await page.getByRole('button', { name: serials[0], exact: true }).click()
  const station = page.getByRole('form', { name: 'Ghi kết quả trạm' })
  await expect(page.getByText(/Trạm giả lập · ASSEMBLY-01/)).toBeVisible()
  await expect(page.getByRole('heading', { name: serials[0], exact: true })).toBeFocused()
  await inspect(page, capture, 'order')
  await page.setViewportSize({ width: 390, height: 844 })
  await page.getByRole('button', { name: serials[0], exact: true }).click()
  await expect(page.getByRole('heading', { name: serials[0], exact: true })).toBeInViewport()
  await page.setViewportSize({ width: 1280, height: 900 })

  const eventUrl = prefix + '/orders/' + order.id + '/events'
  let first: MesEventInput | undefined
  await page.route('**' + eventUrl, async route => {
    first = route.request().postDataJSON()
    const commit = await route.fetch()
    expect(commit.ok(), await commit.text()).toBe(true)
    await route.fulfill({ status: 408, json: { title: 'Quá thời gian chờ phản hồi.' } })
  }, { times: 1 })
  await station.getByRole('radio', { name: 'PASS · Đạt', exact: true }).check()
  await station.getByRole('button', { name: 'Ghi kết quả', exact: true }).click()
  await expect(page.getByText(/Chưa xác nhận được kết quả/)).toBeVisible()
  await expect(page.getByRole('button', { name: serials[1], exact: true })).toBeDisabled()
  expect(first?.eventId).toBeTruthy()
  const retryResponse = page.waitForResponse(response => new URL(response.url()).pathname === eventUrl &&
    response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Gửi lại cùng UUID' }).click()
  const repeated = await retryResponse
  expect(repeated.request().postDataJSON()).toEqual(first)
  expect((await repeated.json()).duplicate).toBe(true)
  await expect(page.getByText(/Kết quả đã có cho/)).toBeVisible()

  await page.getByText('Nhập kết quả từ CSV', { exact: true }).click()
  const downloading = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Tải mẫu CSV', exact: true }).click()
  const template = await downloading
  expect(template.suggestedFilename()).toBe(order.number + '-mau.csv')
  const sample = await readFile(await template.path(), 'utf8')
  const header = sample.split(/\r?\n/)[0]!
  expect(header.replace(/^\uFEFF/, '')).toBe('eventId,serial,stationCode,outcome,occurredAtUtc,note')
  expect(serials.some(serial => sample.includes(serial))).toBe(true)
  const csvForm = page.getByRole('form', { name: 'Nhập tệp CSV', exact: true })
  const file = csvForm.getByLabel('Tệp kết quả trạm', { exact: true })
  const submit = csvForm.getByRole('button', { name: 'Nhập tệp CSV', exact: true })
  const event = (serial: string, stationCode: string, outcome: 1 | 2 = 1): MesEventInput =>
    ({ eventId: randomUUID(), serial, stationCode, outcome })
  await file.setInputFiles({
    name: 'loi.csv', mimeType: 'text/csv',
    buffer: csv(header, [event(serials[9]!, assembly), event(serials[9]!, packaging)]),
  })
  await submit.click()
  await expect(csvForm.getByRole('alert')).toContainText(/dòng 3/i)
  expect((await json<ApiPage<unknown>>(await request.get('/events?serial=' + serials[9]))).total).toBe(0)

  const rows = [first!]
  for (const [index, serial] of serials.entries()) {
    if (index === 9) break
    if (index > 0) rows.push(event(serial, assembly))
    if (index === 8) break
    if (index === 6 || index === 7) rows.push(event(serial, inspection, 2))
    if (index === 7) continue
    rows.push(event(serial, inspection), event(serial, packaging))
  }
  expect(rows).toHaveLength(25)
  await file.setInputFiles({ name: 'ket-qua.csv', mimeType: 'text/csv', buffer: csv(header, rows) })
  const importResponse = page.waitForResponse(response => new URL(response.url()).pathname === eventUrl + '/csv')
  await submit.click()
  const imported = await importResponse
  expect(imported.ok(), await imported.text()).toBe(true)
  expect(await imported.json() as MesBatchResult).toMatchObject({ created: 24, duplicates: 1 })
  await expect(csvForm.getByRole('status')).toContainText('Đã nhập 24 sự kiện mới · 1 dòng đã có')

  await page.getByRole('link', { name: 'Chất lượng của lệnh', exact: true }).click()
  const metrics = page.getByRole('table', { name: 'Tỷ lệ theo công đoạn', exact: true })
  const qa = metrics.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'Kiểm tra', exact: true }) })
  await expect(qa).toContainText('75%')
  await expect(qa).toContainText('6 / 8')
  await expect(qa).toContainText('77,7778%')
  await expect(qa).toContainText('7 / 9')
  await expect(page.getByRole('region', { name: 'Đang sản xuất (WIP)', exact: true })).toContainText(/Serial WIP\s*3/)
  await inspect(page, capture, 'quality')
  await page.getByRole('button', { name: /Xem mọi lượt · Kiểm tra/ }).click()
  const sources = page.getByRole('table', { name: 'Sự kiện chất lượng', exact: true })
  await expect(sources.getByRole('row')).toHaveCount(10)
  await expect(page.getByRole('heading', { name: 'Sự kiện nguồn', exact: true })).toBeFocused()
  await sources.getByRole('link', { name: serials[6], exact: true }).first().click()
  const trace = page.getByRole('table', { name: 'Sự kiện của serial', exact: true })
  await expect(trace.getByRole('row')).toHaveCount(5)
  await expect(trace.getByText('FAIL', { exact: true })).toHaveCount(1)
  await expect(trace.getByText('PASS', { exact: true })).toHaveCount(3)
  await inspect(page, capture, 'trace')

  await page.goto(screen)
  const orderFilters = page.getByRole('form', { name: 'Bộ lọc lệnh sản xuất', exact: true })
  await orderFilters.getByRole('searchbox', { name: 'Tìm lệnh', exact: true }).fill(order.number)
  await orderFilters.getByRole('combobox', { name: 'Trạng thái', exact: true }).selectOption('2')
  await orderFilters.getByRole('button', { name: 'Tìm lệnh', exact: true }).click()
  const list = page.getByRole('table', { name: 'Danh sách lệnh sản xuất', exact: true })
  await expect(list.getByRole('link', { name: order.number, exact: true })).toBeVisible()
  await expect(list.getByRole('row')).toHaveCount(2)
  await inspect(page, capture, 'list')
})

test('a confirmed retry rejection unlocks creation and station work after an uncertain reply', async ({ page }) => {
  test.setTimeout(90_000)
  const request = await admin(page)
  const products = await json<ApiPage<MesProductChoice>>(await request.get('/products?search=VP-01-01'))
  const productId = products.items.find(product => product.sku === 'VP-01-01')!.id
  const serial = 'RETRY-' + randomBytes(5).toString('hex').toUpperCase()
  await page.goto(screen + '/moi')
  await page.getByRole('combobox', { name: 'Sản phẩm', exact: true }).fill('VP-01-01')
  await page.getByRole('option', { name: /^VP-01-01\b/ }).click()
  const manifest = page.getByRole('textbox', { name: /^Danh sách serial/ })
  await manifest.fill(serial)
  let uncertainOrder: unknown
  await page.route('**' + prefix + '/orders', route => {
    uncertainOrder = route.request().postDataJSON()
    return route.fulfill({ status: 503, json: { title: 'Phản hồi không rõ.' } })
  }, { times: 1 })
  await page.getByRole('button', { name: 'Lưu lệnh nháp', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Gửi lại yêu cầu tạo lệnh', exact: true })).toBeVisible()
  await expect(manifest).toBeDisabled()
  await json(await request.post('/orders', { requestId: randomUUID(), productId, serials: [serial] }))
  const createRetry = page.waitForResponse(response => new URL(response.url()).pathname === prefix + '/orders' &&
    response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Gửi lại yêu cầu tạo lệnh', exact: true }).click()
  expect((await createRetry).request().postDataJSON()).toEqual(uncertainOrder)
  await expect(page.getByRole('alert')).toContainText('Có serial đã được cấp cho lệnh sản xuất khác.')
  await expect(manifest).toBeEnabled()
  await manifest.fill(serial + '-NEW')
  const saved = page.waitForResponse(response => new URL(response.url()).pathname === prefix + '/orders' && response.ok())
  await page.getByRole('button', { name: 'Lưu lệnh nháp', exact: true }).click()
  const { order } = await (await saved).json() as MesOrderDetail
  await page.getByRole('button', { name: 'Phát hành lệnh', exact: true }).click()
  await expect(page.getByText('Đã phát hành lệnh.', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: serial + '-NEW', exact: true }).click()
  const station = page.getByRole('form', { name: 'Ghi kết quả trạm', exact: true })
  let uncertainEvent: MesEventInput | undefined
  await page.route('**' + prefix + '/orders/' + order.id + '/events', route => {
    uncertainEvent = route.request().postDataJSON()
    return route.fulfill({ status: 503, json: { title: 'Phản hồi không rõ.' } })
  }, { times: 1 })
  await station.getByRole('radio', { name: 'PASS · Đạt', exact: true }).check()
  await station.getByRole('button', { name: 'Ghi kết quả', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Gửi lại cùng UUID', exact: true })).toBeVisible()
  await json(await request.post('/orders/' + order.id + '/events', { ...uncertainEvent!, eventId: randomUUID() }))
  await page.getByRole('button', { name: 'Gửi lại cùng UUID', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('đang ở bước Kiểm tra')
  await expect(page.getByRole('button', { name: 'Gửi lại cùng UUID', exact: true })).toHaveCount(0)
  await expect(page.getByText('Trạm giả lập · INSPECTION-01', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: serial + '-NEW', exact: true })).toBeEnabled()
  expect((await request.get('/events/' + uncertainEvent!.eventId)).status()).toBe(404)
  const recovered = await json<MesOrderDetail>(await request.get('/orders/' + order.id))
  expect(recovered.serials.items[0]!.sequence).toBe(1)
  await page.getByRole('link', { name: 'Lệnh sản xuất', exact: true }).last().click()
  await expect(page.getByRole('heading', { name: 'Lệnh sản xuất', exact: true })).toBeVisible()
})

test('production operator sees assembly but quality actions require the inspection grant', async ({ page }) => {
  test.setTimeout(75_000)
  const request = await admin(page)
  const products = await json<ApiPage<MesProductChoice>>(await request.get('/products?search=VP-01-01'))
  const serial = 'OP-' + randomBytes(5).toString('hex').toUpperCase()
  const { order } = await json<MesOrderDetail>(await request.post('/orders', {
    productId: products.items[0]!.id, requestId: randomUUID(), serials: [serial],
  }))
  await json(await request.post('/orders/' + order.id + '/release', { version: order.version }))
  await page.goto('/nguoi-dung')
  await page.getByRole('button', { name: 'Tạo tài khoản', exact: true }).click()
  const form = page.locator('main form')
  const email = serial.toLowerCase() + '@minierp.example'
  const password = randomBytes(24).toString('base64') + 'Aa7!'
  await form.getByLabel('Họ và tên').fill('Nhân viên sản xuất kiểm thử')
  await form.getByLabel('Email').fill(email)
  await form.getByLabel('Mật khẩu ban đầu').fill(password)
  await form.getByLabel('Vai trò').selectOption('Production Operator')
  const account = page.waitForResponse(response => response.url().endsWith('/api/v1/users') && response.request().method() === 'POST')
  await form.getByRole('button', { name: 'Tạo tài khoản', exact: true }).click()
  expect((await account).status()).toBe(201)
  await page.getByRole('button', { name: 'Đăng xuất', exact: true }).click()
  await page.getByLabel('Email', { exact: true }).fill(email)
  await page.getByLabel('Mật khẩu', { exact: true }).fill(password)
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  const headers = { authorization: 'Bearer ' + (await (await signedIn).json()).accessToken }
  await expect(page.getByRole('heading', { name: 'Lệnh sản xuất', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Tạo lệnh sản xuất', exact: true })).toHaveCount(0)
  await page.goto(screen + '/lenh/' + order.id)
  await page.getByRole('button', { name: serial, exact: true }).click()
  const station = page.getByRole('form', { name: 'Ghi kết quả trạm', exact: true })
  await station.getByRole('radio', { name: 'PASS · Đạt', exact: true }).check()
  await station.getByRole('button', { name: 'Ghi kết quả', exact: true }).click()
  await expect(page.getByText('Vai trò của bạn chỉ xem được công đoạn này.', { exact: true })).toBeVisible()
  await expect(station).toHaveCount(0)
  const deny = await page.request.post(prefix + '/orders/' + order.id + '/events', { headers, data: {
    serial, eventId: randomUUID(), stationCode: inspection, outcome: 1,
  } })
  expect(deny.status()).toBe(403)
  await page.goto(screen + '/chat-luong')
  await expect(page.getByRole('heading', { name: 'Bạn chưa có quyền truy cập', exact: true })).toBeVisible()
})
