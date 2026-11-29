import { randomBytes, randomUUID } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { login } from './session'

const endpoint = '/api/v1/assistant'
const sales = 'Bán hàng và giao từng phần'
const finance = 'Công nợ, thu chi và sửa sai'

async function inspect(page: Page, browser: string, name: string) {
  if (browser !== 'chromium') return
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze()).violations).toEqual([])
    await page.evaluate(() => window.scrollTo(0, 0))
    await page.screenshot({ path: '../docs/screenshots/v3-f-assistant-' + name + '-' + width + '.png', fullPage: true, scale: 'css' })
  }
  await page.setViewportSize({ width: 1280, height: 900 })
}

test('disabled assistant still creates private history and opens the real knowledge source', async ({ page, browserName }) => {
  test.setTimeout(90_000)
  await login(page)
  const status = page.waitForResponse(response => new URL(response.url()).pathname === endpoint + '/status')
  await page.goto('/tro-ly')
  await expect(page.getByRole('heading', { name: 'Trợ lý MiniErp' })).toBeVisible()
  expect(await (await status).json()).toMatchObject({ enabled: false, configured: false, modes: ['knowledge', 'business', 'inventory'] })
  await expect(page.getByText('Chưa cấu hình dịch vụ AI', { exact: true })).toBeVisible()
  const library = page.getByRole('region', { name: 'Tài liệu hướng dẫn', exact: true })
  await expect(library.getByRole('link', { name: sales, exact: true })).toBeVisible()
  await inspect(page, browserName, 'disabled')
  const askRequests: string[] = []
  page.on('request', request => {
    if (request.method() === 'POST' && new URL(request.url()).pathname.endsWith('/turns')) askRequests.push(request.url())
  })
  const created = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === endpoint + '/conversations')
  await page.getByRole('button', { name: 'Cuộc trò chuyện mới', exact: true }).click()
  const result = await created
  expect(result.status()).toBe(201)
  const { id, title } = await result.json()
  await expect(page).toHaveURL(new RegExp('/tro-ly/' + id + '$'))
  await expect(page.getByRole('heading', { name: title, exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Gửi câu hỏi', exact: true })).toBeDisabled()
  await expect(page.getByLabel('Câu hỏi', { exact: true })).toBeDisabled()
  await expect(page.getByText('Chưa có câu hỏi trong cuộc trò chuyện này.')).toBeVisible()
  await inspect(page, browserName, 'history')
  const knowledge = page.waitForResponse(response => new URL(response.url()).pathname === endpoint + '/knowledge/workflow/sales')
  await library.getByRole('link', { name: sales, exact: true }).click()
  expect((await knowledge).status()).toBe(200)
  await expect(page.getByRole('heading', { name: sales, exact: true })).toBeVisible()
  await expect(page.getByText(/Lập đơn bán nháp/)).toBeVisible()
  await expect(page.getByText(/Phiên bản/)).toBeVisible()
  await inspect(page, browserName, 'knowledge')
  await page.getByRole('link', { name: 'Quay lại trợ lý', exact: true }).click()
  await page.getByText('Lịch sử cuộc trò chuyện', { exact: true }).click()
  const history = page.getByRole('navigation', { name: 'Lịch sử cuộc trò chuyện' })
  await history.locator('a[href="/tro-ly/' + id + '"]').click()
  await expect(page.getByRole('heading', { name: title, exact: true })).toBeVisible()
  expect(askRequests).toEqual([])
})

test('assistant checks conversation ownership and knowledge permissions on direct links', async ({ page }) => {
  const signedIn = page.waitForResponse(response => response.url().endsWith('/auth/login') && response.ok())
  await login(page)
  const { accessToken } = await (await signedIn).json()
  const authorization = 'Bearer ' + accessToken
  const email = 'f-owner-' + randomBytes(5).toString('hex') + '@minierp.example'
  const password = randomBytes(24).toString('base64') + 'Aa7!'
  const [owner, user] = await Promise.all([
    page.request.post(endpoint + '/conversations', { headers: { authorization }, data: { mode: 'knowledge' } }),
    page.request.post('/api/v1/users', { headers: { authorization }, data: { email, password, role: 'Sales Staff', displayName: 'Kiểm tra trợ lý' } }),
  ])
  expect(owner.status()).toBe(201)
  expect(user.status()).toBe(201)
  const { id } = await owner.json()
  await page.getByRole('button', { name: 'Đăng xuất' }).click()
  await page.getByLabel('Email', { exact: true }).fill(email)
  await page.getByLabel('Mật khẩu', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Tổng quan hoạt động' })).toBeVisible()
  const foreign = page.waitForResponse(response => new URL(response.url()).pathname === endpoint + '/conversations/' + id)
  await page.goto('/tro-ly/' + id)
  expect((await foreign).status()).toBe(404)
  const library = page.getByRole('region', { name: 'Tài liệu hướng dẫn', exact: true })
  await expect(library.getByRole('link', { name: sales, exact: true })).toBeVisible()
  await expect(library.getByRole('link', { name: finance, exact: true })).toHaveCount(0)
  await expect(page.getByRole('form', { name: 'Đặt câu hỏi', exact: true })).toHaveCount(0)
  const forbidden = page.waitForResponse(response => new URL(response.url()).pathname === endpoint + '/knowledge/workflow/finance')
  await page.goto('/tro-ly/tai-lieu/workflow/finance')
  expect((await forbidden).status()).toBe(404)
  await expect(page.getByRole('alert')).toContainText('Không tìm thấy tài liệu')
  await expect(page.getByRole('heading', { name: finance, exact: true })).toHaveCount(0)
})

test('mocked assistant transport reconnects to a persisted answer without asking twice', async ({ page }) => {
  await login(page)
  await page.route('**/assistant/status', route => route.fulfill({ json: { enabled: true, configured: true, modes: ['knowledge', 'business', 'inventory'] } }))
  await page.goto('/tro-ly')
  const created = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === endpoint + '/conversations')
  await page.getByRole('button', { name: 'Cuộc trò chuyện mới', exact: true }).click()
  const conversation = await (await created).json()
  const base = '**/assistant/conversations/' + conversation.id
  const turnId = randomUUID()
  const requests: string[] = []
  let visible = false
  let vote: number | null = null
  function persisted() {
    return { id: turnId, requestId: requests[0], status: 'completed', outcome: null, hidden: false, vote,
      question: 'Theo dõi giao từng phần thế nào?', answer: 'Mở lịch sử thực hiện trên đơn bán.',
      createdAtUtc: conversation.createdAtUtc, completedAtUtc: conversation.createdAtUtc, citationIds: ['workflow.sales'],
      evidence: { title: 'Số liệu kiểm thử giao diện', from: '2026-11-01', to: '2026-11-28', asOfUtc: conversation.createdAtUtc,
        assumptions: ['Bản ghi kiểm thử giao diện.'], columns: [{ key: 'quantity', label: 'Số lượng', unit: 'quantity' }],
        rows: [{ label: 'Đã giao', values: { quantity: 12 } }], sources: [{ id: 'workflow.sales', title: sales, kind: 'knowledge',
          href: '/tro-ly/tai-lieu/workflow/sales', excerpt: null, version: null }] } }
  }
  await page.route(base + '/turns', async route => {
    requests.push(route.request().postDataJSON().requestId)
    await route.abort('failed')
  })
  await page.route(base + '/requests/*', route => route.fulfill(visible ? { json: persisted() } : { status: 404, json: {} }))
  await page.route(base + '?*', async route => {
    if (!visible) { await route.continue(); return }
    await route.fulfill({ json: { conversation, turns: { items: [persisted()], pageNumber: 1, pageSize: 10, total: 1 } } })
  })
  await page.route(base + '/turns/' + turnId + '/feedback', route => {
    vote = route.request().postDataJSON().vote
    return route.fulfill({ json: persisted() })
  })
  await page.getByLabel('Câu hỏi', { exact: true }).fill('Theo dõi giao từng phần thế nào?')
  await page.getByRole('button', { name: 'Gửi câu hỏi', exact: true }).click()
  await expect(page.getByText(/Chưa nhận được xác nhận/)).toBeVisible()
  visible = true
  const reconnect = page.waitForRequest(request => new URL(request.url()).pathname.endsWith('/requests/' + requests[0]))
  await page.getByRole('button', { name: 'Kiểm tra yêu cầu đã gửi' }).click()
  expect((await reconnect).method()).toBe('GET')
  await expect(page.getByText('Mở lịch sử thực hiện trên đơn bán.')).toBeVisible()
  await expect(page.getByRole('table', { name: 'Bảng số liệu nguồn' }).getByText('12', { exact: true })).toBeVisible()
  const answer = page.getByRole('region', { name: 'Lịch sử câu hỏi' })
  await expect(answer.getByRole('link', { name: sales, exact: true })).toHaveAttribute('href', '/tro-ly/tai-lieu/workflow/sales')
  await answer.getByRole('button', { name: 'Hữu ích', exact: true }).click()
  await expect(answer.getByRole('button', { name: 'Hữu ích', exact: true })).toHaveAttribute('aria-pressed', 'true')
  expect(requests).toHaveLength(1)
})
