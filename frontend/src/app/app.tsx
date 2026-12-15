import { lazy, Suspense, useEffect, useState, useSyncExternalStore, type ReactNode } from 'react'
import { createBrowserRouter, Navigate, Route, RouterProvider, Routes } from 'react-router'
import { ErrorNotice, Loading } from '../components/feedback'
import { Button } from '../components/ui/button'
import { records, type Resource } from '../features/catalog/routes'
import { currentSession, onSessionChange, refreshSession, type Profile } from '../lib/api'
import { AppShell } from './shell'

const Login = lazy(() => import('../features/auth/login').then(module => ({ default: module.Login })))
const ProfilePage = lazy(() => import('../features/auth/profile').then(module => ({ default: module.ProfilePage })))
const RoleGuidePage = lazy(() => import('../features/help/role-guide').then(module => ({ default: module.RoleGuidePage })))
const UsersPage = lazy(() => import('../features/admin/users').then(module => ({ default: module.UsersPage })))
const RolesPage = lazy(() => import('../features/admin/roles').then(module => ({ default: module.RolesPage })))
const ProductsPage = lazy(() => import('../features/catalog/products').then(module => ({ default: module.ProductsPage })))
const ProductDetail = lazy(() => import('../features/catalog/products').then(module => ({ default: module.ProductDetail })))
const ProductForm = lazy(() => import('../features/catalog/products').then(module => ({ default: module.ProductForm })))
const RecordsPage = lazy(() => import('../features/catalog/records').then(module => ({ default: module.RecordsPage })))
const RecordDetail = lazy(() => import('../features/catalog/records').then(module => ({ default: module.RecordDetail })))
const RecordForm = lazy(() => import('../features/catalog/records').then(module => ({ default: module.RecordForm })))
const InventoryPage = lazy(() => import('../features/inventory/inventory').then(module => ({ default: module.InventoryPage })))
const HistoryPage = lazy(() => import('../features/inventory/inventory').then(module => ({ default: module.HistoryPage })))
const DocumentsPage = lazy(() => import('../features/inventory/inventory').then(module => ({ default: module.DocumentsPage })))
const StockDocumentPage = lazy(() => import('../features/inventory/inventory').then(module => ({ default: module.StockDocumentPage })))
const StockForm = lazy(() => import('../features/inventory/stock-form').then(module => ({ default: module.StockForm })))
const OrdersPage = lazy(() => import('../features/orders/orders').then(module => ({ default: module.OrdersPage })))
const OrderForm = lazy(() => import('../features/orders/orders').then(module => ({ default: module.OrderForm })))
const OrderDetail = lazy(() => import('../features/orders/orders').then(module => ({ default: module.OrderDetail })))
const QuotationsPage = lazy(() => import('../features/quotations/quotations').then(module => ({ default: module.QuotationsPage })))
const QuotationPage = lazy(() => import('../features/quotations/quotations').then(module => ({ default: module.QuotationPage })))
const QuotationForm = lazy(() => import('../features/quotations/quotations').then(module => ({ default: module.QuotationForm })))
const PriceListsPage = lazy(() => import('../features/pricing/pricing').then(module => ({ default: module.PriceListsPage })))
const PriceListForm = lazy(() => import('../features/pricing/pricing').then(module => ({ default: module.PriceListForm })))
const PriceListPage = lazy(() => import('../features/pricing/pricing').then(module => ({ default: module.PriceListPage })))
const PlanningPage = lazy(() => import('../features/planning/planning').then(module => ({ default: module.PlanningPage })))
const PlanningDetailPage = lazy(() => import('../features/planning/planning').then(module => ({ default: module.PlanningDetailPage })))
const LotsPage = lazy(() => import('../features/lots/lots').then(module => ({ default: module.LotsPage })))
const LotTracePage = lazy(() => import('../features/lots/lots').then(module => ({ default: module.LotTracePage })))
const BiPage = lazy(() => import('../features/bi/bi').then(module => ({ default: module.BiPage })))
const AssistantPage = lazy(() => import('../features/assistant/assistant').then(module => ({ default: module.AssistantPage })))
const AssistantDocumentPage = lazy(() => import('../features/assistant/assistant').then(module => ({ default: module.AssistantDocumentPage })))
const FinancePage = lazy(() => import('../features/finance/finance').then(module => ({ default: module.FinancePage })))
const DashboardPage = lazy(() => import('../features/reports/reports').then(module => ({ default: module.DashboardPage })))
const ReportsPage = lazy(() => import('../features/reports/reports').then(module => ({ default: module.ReportsPage })))
const AuditPage = lazy(() => import('../features/reports/reports').then(module => ({ default: module.AuditPage })))
const SearchPage = lazy(() => import('../features/reports/reports').then(module => ({ default: module.SearchPage })))
const MesOrdersPage = lazy(() => import('../features/mes/orders').then(module => ({ default: module.MesOrdersPage })))
const MesCreateOrderPage = lazy(() => import('../features/mes/orders').then(module => ({ default: module.MesCreateOrderPage })))
const MesOrderDetailPage = lazy(() => import('../features/mes/order-detail').then(module => ({ default: module.MesOrderDetailPage })))
const MesTracePage = lazy(() => import('../features/mes/trace').then(module => ({ default: module.MesTracePage })))
const MesQualityPage = lazy(() => import('../features/mes/quality').then(module => ({ default: module.MesQualityPage })))

const router = createBrowserRouter([{ path: '*', element: <SessionApp /> }])

export function App() { return <RouterProvider router={router} /> }

function SessionApp() {
  const session = useSyncExternalStore(onSessionChange, currentSession)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    if (currentSession() === undefined) void refreshSession().catch(setError)
  }, [])

  if (session === undefined) return <main className="session-screen">
    {error ? <div>
      <ErrorNotice error={error} />
      <Button onClick={() => { setError(null); void refreshSession().catch(setError) }}>Thử lại</Button>
    </div> : <Loading label="Đang kiểm tra phiên" />}
  </main>

  return <>
    {session ? <><div key={session.user.id} hidden={session.reauthenticate} inert={session.reauthenticate}><Routes>
      <Route element={<AppShell profile={session.user} />}>
        <Route index element={<Navigate to={home(session.user)} replace />} />
        <Route path="dang-nhap" element={<Navigate to={home(session.user)} replace />} />
        <Route path="tong-quan" element={canOpenDashboard(session.user) ? <DashboardPage profile={session.user} /> : <Navigate to="/tai-khoan" replace />} />
        <Route path="bao-cao" element={can(session.user, 'Reports.View', can(session.user, 'Inventory.View', <ReportsPage profile={session.user} />))} />
        <Route path="nhat-ky" element={can(session.user, 'System.Audit', <AuditPage />)} />
        <Route path="tim-kiem" element={<SearchPage />} />
        <Route path="tai-chinh" element={can(session.user, 'Finance.View', <FinancePage profile={session.user} />)} />
        <Route path="bao-gia" element={can(session.user, 'Sales.View', <QuotationsPage profile={session.user} />)} />
        <Route path="bao-gia/moi" element={can(session.user, 'Sales.Create', <QuotationForm profile={session.user} />)} />
        <Route path="bao-gia/:id" element={can(session.user, 'Sales.View', <QuotationPage profile={session.user} />)} />
        <Route path="bang-gia" element={session.user.permissions.some(p => p === 'Sales.View' || p === 'Pricing.Manage') ? <PriceListsPage profile={session.user} /> : <Navigate to="/403" replace />} />
        <Route path="bang-gia/moi" element={can(session.user, 'Pricing.Manage', <PriceListForm profile={session.user} />)} />
        <Route path="bang-gia/:id" element={session.user.permissions.some(p => p === 'Sales.View' || p === 'Pricing.Manage') ? <PriceListPage profile={session.user} /> : <Navigate to="/403" replace />} />
        {[{ path: 'mua-hang', kind: 1, grant: 'Purchasing' }, { path: 'ban-hang', kind: 2, grant: 'Sales' }].flatMap(({ path, kind, grant }) => [
          <Route key={path} path={path} element={can(session.user, grant + '.View', <OrdersPage key={kind} kind={kind} profile={session.user} />)} />,
          <Route key={path + '/moi'} path={path + '/moi'} element={can(session.user, grant + '.Create', <OrderForm key={kind} kind={kind} />)} />,
          <Route key={path + '/:id'} path={path + '/:id'} element={can(session.user, grant + '.View', <OrderDetail key={kind} kind={kind} profile={session.user} />)} />,
        ])}
        <Route path="tai-khoan" element={<ProfilePage profile={session.user} />} />
        <Route path="huong-dan" element={<RoleGuidePage profile={session.user} />} />
        <Route path="nguoi-dung" element={can(session.user, 'System.Users', <UsersPage />)} />
        <Route path="vai-tro" element={can(session.user, 'System.Roles', <RolesPage />)} />
        <Route path="san-pham" element={can(session.user, 'Catalog.View', <ProductsPage profile={session.user} />)} />
        <Route path="san-pham/moi" element={can(session.user, 'Catalog.Create', <ProductForm />)} />
        <Route path="san-pham/:id" element={can(session.user, 'Catalog.View', <ProductDetail profile={session.user} />)} />
        <Route path="san-pham/:id/sua" element={can(session.user, 'Catalog.Update', <ProductForm />)} />
        <Route path="ton-kho" element={can(session.user, 'Inventory.View', <InventoryPage />)} />
        <Route path="lo-hang" element={can(session.user, 'Inventory.View', <LotsPage profile={session.user} />)} />
        <Route path="lo-hang/:lotId" element={can(session.user, 'Inventory.View', <LotTracePage />)} />
        <Route path="san-xuat" element={can(session.user, 'Mes.View', <MesOrdersPage profile={session.user} />)} />
        <Route path="san-xuat/moi" element={can(session.user, 'Mes.View', can(session.user, 'Mes.Manage', <MesCreateOrderPage />))} />
        <Route path="san-xuat/lenh/:id" element={can(session.user, 'Mes.View', <MesOrderDetailPage profile={session.user} />)} />
        <Route path="san-xuat/serial/:id" element={can(session.user, 'Mes.View', <MesTracePage />)} />
        <Route path="san-xuat/chat-luong" element={can(session.user, 'Mes.View', can(session.user, 'Mes.Quality', <MesQualityPage />))} />
        <Route path="phan-tich" element={can(session.user, 'Reports.View', <BiPage profile={session.user} />)} />
        <Route path="tro-ly" element={<AssistantPage profile={session.user} />} />
        <Route path="tro-ly/:conversationId" element={<AssistantPage profile={session.user} />} />
        <Route path="tro-ly/tai-lieu/:docId/:sectionId" element={<AssistantDocumentPage profile={session.user} />} />
        <Route path="hoach-dinh-ton-kho" element={can(session.user, 'Inventory.View', <PlanningPage profile={session.user} />)} />
        <Route path="hoach-dinh-ton-kho/:warehouseId/:productId" element={can(session.user, 'Inventory.View', <PlanningDetailPage profile={session.user} />)} />
        <Route path="ton-kho/lich-su" element={can(session.user, 'Inventory.View', <HistoryPage />)} />
        <Route path="ton-kho/chung-tu" element={can(session.user, 'Inventory.View', <DocumentsPage profile={session.user} />)} />
        <Route path="ton-kho/chung-tu/:id" element={can(session.user, 'Inventory.View', <StockDocumentPage profile={session.user} />)} />
        <Route path="ton-kho/chung-tu/moi" element={can(session.user, 'Inventory.View',
          can(session.user, 'Inventory.Post', <StockForm />))} />
        {(Object.keys(records) as Resource[]).flatMap(resource => {
          const path = records[resource].path
          return [
            <Route key={path} path={path} element={can(session.user, 'Catalog.View',
              <RecordsPage key={resource} resource={resource} profile={session.user} />)} />,
            <Route key={path + '/moi'} path={path + '/moi'} element={can(session.user, 'Catalog.Create', <RecordForm resource={resource} profile={session.user} />)} />,
            <Route key={path + '/:id'} path={path + '/:id'} element={can(session.user, 'Catalog.View',
              <RecordDetail resource={resource} profile={session.user} />)} />,
            <Route key={path + '/:id/sua'} path={path + '/:id/sua'} element={can(session.user, 'Catalog.Update', <RecordForm resource={resource} profile={session.user} />)} />,
          ]
        })}
        <Route path="403" element={<StatusPage code="403" title="Bạn chưa có quyền truy cập" detail="Liên hệ quản trị viên nếu cần quyền cho trang này." />} />
        <Route path="*" element={<StatusPage code="404" title="Không tìm thấy trang" detail="Kiểm tra đường dẫn hoặc chọn một mục trong thanh điều hướng." />} />
      </Route>
    </Routes></div>{session.reauthenticate && <Suspense fallback={<Loading label="Đang mở xác thực lại" />}><Login reauthentication /></Suspense>}</> : <Routes>
      <Route path="dang-nhap" element={<Suspense fallback={<Loading label="Đang mở trang đăng nhập" />}><Login /></Suspense>} />
      <Route path="*" element={<Navigate to="/dang-nhap" replace />} />
    </Routes>}
  </>
}

function can(profile: Profile, permission: string, child: ReactNode) {
  return profile.permissions.includes(permission) ? child : <Navigate to="/403" replace />
}

function canOpenDashboard(profile: Profile) {
  return profile.permissions.includes('Reports.View') ||
    ['Inventory.View', 'Inventory.Post'].every(grant => profile.permissions.includes(grant))
}

function home(profile: Profile) {
  if (canOpenDashboard(profile)) return '/tong-quan'
  return profile.permissions.includes('Mes.View') ? '/san-xuat' : '/tai-khoan'
}

function StatusPage({ code, title, detail }: { code: string; title: string; detail: string }) {
  return <section className="panel status-page">
    <p className="muted">{code}</p>
    <h1>{title}</h1><p className="page-description">{detail}</p>
    <Button asChild variant="outline"><a href="/tai-khoan">Về hồ sơ cá nhân</a></Button>
  </section>
}
