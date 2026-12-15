import { ArrowRight, Calculator, ClipboardCheck, Eye, Factory, ShieldCheck, ShoppingCart, Truck, Warehouse, type LucideIcon } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import type { Profile } from '../../lib/api'
import { roleLabel } from '../../lib/labels'
import './role-guide.css'

type Shortcut = { label: string; to: string; grants: string[] }
type Guide = {
  icon: LucideIcon
  summary: string
  steps: { title: string; detail: string; shortcuts: Shortcut[] }[]
  handoffs: { team: string; detail: string }[]
  tip: { title: string; detail: string }
}

const guides: ReadonlyMap<string, Guide> = new Map([
  ['Administrator', {
    icon: ShieldCheck,
    summary: 'Cấp đúng quyền cho từng nhân viên, tra nhật ký khi có sai sót và xử lý những việc cần quyền quản trị.',
    steps: [
      { title: 'Tạo tài khoản cho nhân viên',
        detail: 'Chọn Tạo tài khoản, điền họ tên và email, rồi gán vai trò theo công việc của nhân viên.',
        shortcuts: [{ label: 'Mở người dùng', to: '/nguoi-dung', grants: ['System.Users'] }] },
      { title: 'Cấp quyền theo công việc',
        detail: 'Chọn vai trò cần điều chỉnh và bật các quyền nhóm đó cần. Kiểm tra kỹ trước khi lưu vì thay đổi áp dụng cho cả nhóm.',
        shortcuts: [{ label: 'Mở vai trò và quyền', to: '/vai-tro', grants: ['System.Roles'] }] },
      { title: 'Tra nhật ký khi có sai sót',
        detail: 'Lọc theo ngày và tìm đối tượng hoặc thao tác cần kiểm tra. Xem ai đã thực hiện, lúc nào và lý do đã ghi.',
        shortcuts: [{ label: 'Mở nhật ký hệ thống', to: '/nhat-ky', grants: ['System.Audit'] }] },
    ],
    handoffs: [
      { team: 'Quản lý', detail: 'Xác nhận nhiệm vụ của nhân viên khi cấp quyền hoặc chuyển nhóm.' },
      { team: 'Kế toán', detail: 'Cung cấp mã phiếu và lý do để bạn xử lý khi cần đảo phiếu thu chi.' },
    ],
    tip: { title: 'Khi xử lý ngoại lệ', detail: 'Ghi rõ lý do trên đơn bán khi duyệt vượt hạn mức. Với phiếu thu chi đã ghi sai, kiểm tra phiếu gốc rồi dùng Đảo phiếu trong mục Thu · chi.' },
  }],
  ['Manager', {
    icon: ClipboardCheck,
    summary: 'Xét duyệt đơn mua và đơn bán, rồi theo dõi các đơn cần giao hoặc nhận đúng hẹn.',
    steps: [
      { title: 'Xem việc cần xử lý',
        detail: 'Mở Tổng quan và xem mục Cần xử lý để ưu tiên đơn chờ duyệt, đơn trễ và công nợ quá hạn.',
        shortcuts: [{ label: 'Mở tổng quan', to: '/tong-quan', grants: ['Reports.View'] }] },
      { title: 'Xét duyệt đơn chờ',
        detail: 'Kiểm tra đối tác, kho, số lượng và ngày dự kiến. Với đơn bán, xem thêm hạn mức công nợ trước khi duyệt. Nếu đơn thiếu thông tin, chọn Yêu cầu sửa và ghi rõ phần cần bổ sung.',
        shortcuts: [
          { label: 'Đơn mua chờ duyệt', to: '/mua-hang?status=2', grants: ['Purchasing.View', 'Purchasing.Approve'] },
          { label: 'Đơn bán chờ duyệt', to: '/ban-hang?status=2', grants: ['Sales.View', 'Sales.Approve'] },
        ] },
      { title: 'Theo dõi đơn quá hạn',
        detail: 'Kiểm tra lượng còn phải giao hoặc nhận trên đơn. Thống nhất lịch xử lý với kho và báo lại cho người lập đơn.',
        shortcuts: [
          { label: 'Đơn mua quá hạn', to: '/mua-hang?onlyOverdue=true', grants: ['Purchasing.View'] },
          { label: 'Đơn bán quá hạn', to: '/ban-hang?onlyOverdue=true', grants: ['Sales.View'] },
        ] },
    ],
    handoffs: [
      { team: 'Người lập đơn', detail: 'Nhận yêu cầu chỉnh sửa và gửi duyệt lại sau khi đã bổ sung đủ thông tin.' },
      { team: 'Nhân viên kho', detail: 'Tiếp nhận đơn đã duyệt để giao hoặc nhận hàng.' },
    ],
    tip: { title: 'Khi cần người duyệt khác', detail: 'Đơn do bạn lập, sửa hoặc gửi cần người duyệt độc lập nếu bạn chưa có quyền tự duyệt. Chuyển đơn bán vượt hạn mức cho người được cấp quyền duyệt ngoại lệ.' },
  }],
  ['Sales Staff', {
    icon: Truck,
    summary: 'Chốt thông tin với khách, lập đơn bán và theo dõi cho đến khi kho giao đủ.',
    steps: [
      { title: 'Kiểm tra lượng có thể giao',
        detail: 'Tìm sản phẩm tại kho dự kiến giao. Xem cột Khả dụng để biết còn bao nhiêu hàng có thể hẹn khách.',
        shortcuts: [{ label: 'Kiểm tra tồn kho', to: '/ton-kho', grants: ['Inventory.View'] }] },
      { title: 'Lập đơn bán và gửi duyệt',
        detail: 'Chọn khách hàng, kho giao và sản phẩm. Nhập số lượng, đơn giá và ngày giao dự kiến. Chọn Lưu đơn nháp, kiểm tra lại rồi bấm Gửi duyệt.',
        shortcuts: [{ label: 'Lập đơn bán', to: '/ban-hang/moi', grants: ['Sales.View', 'Sales.Create'] }] },
      { title: 'Theo dõi đến khi giao đủ',
        detail: 'Mở đơn và xem Lịch sử thực hiện. Nếu kho mới giao một phần, kiểm tra lượng còn lại trước khi hẹn khách lần tiếp theo.',
        shortcuts: [{ label: 'Xem đơn bán hàng', to: '/ban-hang', grants: ['Sales.View'] }] },
    ],
    handoffs: [
      { team: 'Quản lý', detail: 'Kiểm tra đơn chờ duyệt và ghi rõ lý do nếu cần bạn sửa.' },
      { team: 'Nhân viên kho', detail: 'Nhận đơn đã duyệt và ghi sổ số lượng thực giao.' },
    ],
    tip: { title: 'Khi đơn được yêu cầu sửa', detail: 'Đọc lý do trong Lịch sử phê duyệt. Mở Sửa đơn nháp, lưu nội dung đã sửa rồi gửi duyệt lại.' },
  }],
  ['Purchasing Staff', {
    icon: ShoppingCart,
    summary: 'Lên đơn mua để bổ sung hàng và theo dõi số lượng nhà cung cấp đã giao.',
    steps: [
      { title: 'Xác định mặt hàng cần bổ sung',
        detail: 'Chọn kho và xem lượng khả dụng. Đối chiếu các đơn mua đang chờ nhận để biết còn thiếu bao nhiêu.',
        shortcuts: [{ label: 'Kiểm tra tồn kho', to: '/ton-kho', grants: ['Inventory.View'] }] },
      { title: 'Lập đơn mua và gửi duyệt',
        detail: 'Chọn nhà cung cấp và kho nhận. Nhập sản phẩm, số lượng, giá mua và ngày nhận dự kiến. Lưu đơn nháp rồi chọn Gửi duyệt.',
        shortcuts: [{ label: 'Lập đơn mua', to: '/mua-hang/moi', grants: ['Purchasing.View', 'Purchasing.Create'] }] },
      { title: 'Đối chiếu hàng đã nhận',
        detail: 'Xem Lịch sử thực hiện trên đơn. Nếu nhà cung cấp giao làm nhiều đợt, dùng lượng đã nhận để xác định phần cần nhắc giao tiếp.',
        shortcuts: [{ label: 'Xem đơn mua hàng', to: '/mua-hang', grants: ['Purchasing.View'] }] },
    ],
    handoffs: [
      { team: 'Quản lý', detail: 'Kiểm tra giá, số lượng và lịch nhận trước khi duyệt đơn.' },
      { team: 'Nhân viên kho', detail: 'Dùng đơn đã duyệt để đối chiếu và ghi sổ lúc hàng đến.' },
    ],
    tip: { title: 'Khi nhà cung cấp giao thiếu', detail: 'Báo kho ghi đúng lượng thực nhận. Đơn sẽ ở trạng thái Thực hiện một phần để bạn theo dõi số còn thiếu.' },
  }],
  ['Warehouse Staff', {
    icon: Warehouse,
    summary: 'Ghi đúng số lượng thực nhận, thực giao và kiểm tra lại số tồn sau khi ghi sổ.',
    steps: [
      { title: 'Nhận hoặc giao hàng theo đơn',
        detail: 'Mở đơn Đã duyệt hoặc Thực hiện một phần. Đối chiếu mã hàng, kho và lượng còn lại. Nhập lượng thực tế và ghi sổ ngay trên đơn.',
        shortcuts: [
          { label: 'Đơn mua đã duyệt', to: '/mua-hang?status=3', grants: ['Purchasing.View', 'Inventory.Post'] },
          { label: 'Đơn bán đã duyệt', to: '/ban-hang?status=3', grants: ['Sales.View', 'Inventory.Post'] },
        ] },
      { title: 'Lập phiếu cho giao dịch kho riêng',
        detail: 'Khi cần chuyển kho hoặc kiểm kê, chọn đúng loại phiếu và kho, nhập số lượng rồi kiểm tra bản nháp trước khi ghi sổ.',
        shortcuts: [{ label: 'Lập chứng từ kho', to: '/ton-kho/chung-tu/moi', grants: ['Inventory.View', 'Inventory.Post'] }] },
      { title: 'Kiểm lại biến động kho',
        detail: 'Lọc theo kho và mã hàng. Đối chiếu mã chứng từ, lượng tăng giảm và cột Tồn sau ghi sổ.',
        shortcuts: [{ label: 'Xem biến động kho', to: '/ton-kho/lich-su', grants: ['Inventory.View'] }] },
    ],
    handoffs: [
      { team: 'Nhân viên mua hoặc bán hàng', detail: 'Nhận số lượng thực tế để chốt lịch giao hoặc nhận phần còn lại.' },
      { team: 'Kế toán', detail: 'Dùng hóa đơn nội bộ từ lần giao hoặc nhận để đối chiếu công nợ.' },
    ],
    tip: { title: 'Khi ghi sai số lượng', detail: 'Phiếu nháp có thể sửa trước khi ghi sổ. Với phiếu đã ghi sổ, kiểm tra điều kiện đảo và mở đơn gốc nếu phiếu phát sinh từ đơn.' },
  }],
  ['Accountant', {
    icon: Calculator,
    summary: 'Đối chiếu hóa đơn, ghi nhận tiền thực thu hoặc thực chi và theo dõi số còn nợ.',
    steps: [
      { title: 'Xác định hóa đơn cần xử lý',
        detail: 'Chọn Phải thu để xem tiền khách còn nợ hoặc Phải trả để xem tiền còn nợ nhà cung cấp. Kiểm tra đối tác, mã đơn và số dư hóa đơn.',
        shortcuts: [{ label: 'Mở hóa đơn nội bộ', to: '/tai-chinh', grants: ['Finance.View'] }] },
      { title: 'Ghi thu chi và phân bổ tiền',
        detail: 'Chọn đối tác rồi bấm Lập phiếu thanh toán. Chọn phương thức, nhập số tiền cho từng hóa đơn và so tổng với chứng từ ngân hàng hoặc tiền mặt trước khi ghi sổ.',
        shortcuts: [{ label: 'Mở thu · chi', to: '/tai-chinh?tab=payments', grants: ['Finance.View', 'Finance.Post'] }] },
      { title: 'Kiểm tra công nợ tại ngày chốt',
        detail: 'Chọn đối tác và ngày chốt trong Lịch sử đối tác. Xem số dư cuối kỳ, khoản quá hạn và các chứng từ làm thay đổi số dư.',
        shortcuts: [{ label: 'Mở lịch sử đối tác', to: '/tai-chinh?tab=statement', grants: ['Finance.View'] }] },
    ],
    handoffs: [
      { team: 'Nhân viên kho', detail: 'Xác nhận lại mã phiếu hoặc lượng giao nhận khi hóa đơn có chênh lệch.' },
      { team: 'Quản lý', detail: 'Nhận danh sách đối tác quá hạn và số tiền còn phải xử lý.' },
    ],
    tip: { title: 'Khi phiếu thu chi đã ghi sai', detail: 'Dùng Đảo phiếu nếu được cấp quyền. Nếu cần hỗ trợ, gửi mã phiếu và lý do cho quản trị viên. Sau khi đảo, lập phiếu đúng cho giao dịch thực tế.' },
  }],
  ['Viewer', {
    icon: Eye,
    summary: 'Tra cứu tình hình hoạt động và gửi số liệu cần kiểm tra cho bộ phận phụ trách.',
    steps: [
      { title: 'Nắm tình hình chung',
        detail: 'Chọn khoảng ngày cần xem trên Tổng quan. Xem các chỉ số và việc cần xử lý trong phạm vi quyền của bạn.',
        shortcuts: [{ label: 'Mở tổng quan', to: '/tong-quan', grants: ['Reports.View'] }] },
      { title: 'Tra số tồn ở đúng kho',
        detail: 'Chọn kho và tìm sản phẩm theo mã. Tồn thực tế là lượng trong kho, Đang giữ là phần dành cho đơn và Khả dụng là số còn dùng được.',
        shortcuts: [{ label: 'Mở tồn kho', to: '/ton-kho', grants: ['Inventory.View'] }] },
      { title: 'Kiểm tra chênh lệch tồn',
        detail: 'Mở Đối soát hiện tại trong Báo cáo tồn kho. Chọn kho và mã hàng, rồi ghi lại số liệu cùng thời điểm kiểm tra để gửi kho.',
        shortcuts: [{ label: 'Mở báo cáo tồn kho', to: '/bao-cao', grants: ['Reports.View', 'Inventory.View'] }] },
    ],
    handoffs: [
      { team: 'Nhân viên kho', detail: 'Nhận mã hàng, tên kho và lượng chênh lệch để kiểm tra sổ kho.' },
      { team: 'Quản lý', detail: 'Nhận số liệu và khoảng thời gian cần theo dõi.' },
    ],
    tip: { title: 'Khi một bản ghi cần cập nhật', detail: 'Gửi mã bản ghi và nội dung cần sửa cho bộ phận phụ trách. Nếu nhiệm vụ của bạn thay đổi, liên hệ quản trị viên để xem lại quyền.' },
  }],
  ['Production Planner', {
    icon: ClipboardCheck,
    summary: 'Chuẩn bị lệnh theo danh sách serial và theo dõi tiến độ đến khi đóng gói đủ.',
    steps: [
      { title: 'Lập và đối chiếu lệnh nháp',
        detail: 'Chọn SKU, nhập mỗi serial trên một dòng rồi kiểm tra số lượng và mã đã chuẩn hóa trước khi lưu. Danh sách serial được cố định khi lưu nháp.',
        shortcuts: [{ label: 'Tạo lệnh sản xuất', to: '/san-xuat/moi', grants: ['Mes.View', 'Mes.Manage'] }] },
      { title: 'Phát hành lệnh cho trạm',
        detail: 'Mở lệnh nháp và chọn Phát hành lệnh. Có thể hủy kèm lý do khi lệnh chưa có kết quả công đoạn.',
        shortcuts: [{ label: 'Xem lệnh nháp', to: '/san-xuat?status=1', grants: ['Mes.View', 'Mes.Manage'] }] },
      { title: 'Theo dõi tiến độ và chất lượng',
        detail: 'Đối chiếu số đã đóng gói và serial chờ làm lại trên lệnh. Dùng báo cáo chất lượng khi cần kiểm tra WIP tại một ngày chốt.',
        shortcuts: [{ label: 'Mở chất lượng sản xuất', to: '/san-xuat/chat-luong', grants: ['Mes.View', 'Mes.Quality'] }] },
    ],
    handoffs: [
      { team: 'Nhân viên sản xuất', detail: 'Nhận lệnh đã phát hành, đối chiếu sản phẩm và serial tại trạm.' },
      { team: 'Nhân viên kiểm tra chất lượng', detail: 'Báo công đoạn và serial đang kiểm tra lại khi tiến độ bị ảnh hưởng.' },
    ],
    tip: { title: 'Khi danh sách serial sai', detail: 'Kiểm tra điều kiện hủy lệnh rồi dùng serial mới cho lệnh thay thế. Serial của lệnh đã hủy vẫn định danh lịch sử của lệnh đó.' },
  }],
  ['Production Operator', {
    icon: Factory,
    summary: 'Ghi kết quả lắp ráp và đóng gói cho đúng serial trên lệnh đã phát hành.',
    steps: [
      { title: 'Chọn lệnh và serial',
        detail: 'Mở lệnh đã phát hành, tìm và chọn mã serial trên sản phẩm. Xem trạm hiện tại trước khi nhập kết quả.',
        shortcuts: [{ label: 'Xem lệnh đã phát hành', to: '/san-xuat?status=2', grants: ['Mes.View'] }] },
      { title: 'Ghi kết quả tại trạm',
        detail: 'Chọn PASS khi đạt hoặc FAIL khi cần làm lại. Sau khi lắp ráp đạt, bàn giao serial cho trạm kiểm tra. Chỉ đóng gói khi kiểm tra đã đạt.',
        shortcuts: [{ label: 'Mở lệnh đang chạy', to: '/san-xuat?status=2', grants: ['Mes.View', 'Mes.Record'] }] },
    ],
    handoffs: [
      { team: 'Điều độ sản xuất', detail: 'Gửi mã lệnh và serial nếu danh sách trên lệnh khác nhãn trên sản phẩm.' },
      { team: 'Nhân viên kiểm tra chất lượng', detail: 'Nhận serial đã lắp ráp, ghi PASS trước khi chuyển sang đóng gói.' },
    ],
    tip: { title: 'Khi chưa nhận được xác nhận', detail: 'Dùng Đối chiếu UUID hoặc Gửi lại cùng UUID ngay trên lệnh để tránh tạo thêm lần thử.' },
  }],
  ['Quality Inspector', {
    icon: ShieldCheck,
    summary: 'Ghi kết quả kiểm tra, theo dõi lượt kiểm tra lại và đối chiếu chỉ số với lịch sử serial.',
    steps: [
      { title: 'Ghi kết quả kiểm tra',
        detail: 'Mở lệnh đã phát hành và chọn serial ở công đoạn Kiểm tra. Ghi PASS hoặc FAIL theo kết quả thực tế. Serial FAIL ở lại công đoạn để kiểm tra lại.',
        shortcuts: [{ label: 'Mở lệnh đã phát hành', to: '/san-xuat?status=2', grants: ['Mes.View', 'Mes.Inspect'] }] },
      { title: 'Tra nguồn của chỉ số',
        detail: 'Lọc kỳ, lệnh hoặc sản phẩm. Bấm tỷ lệ của công đoạn để xem các sự kiện dùng trong chỉ số, rồi mở serial để xem đầy đủ lần thử.',
        shortcuts: [{ label: 'Mở báo cáo chất lượng', to: '/san-xuat/chat-luong', grants: ['Mes.View', 'Mes.Quality'] }] },
    ],
    handoffs: [
      { team: 'Nhân viên sản xuất', detail: 'Bàn giao serial có kết quả PASS cho trạm đóng gói.' },
      { team: 'Điều độ sản xuất', detail: 'Chia sẻ mã lệnh, mã serial và lần thử khi cần xử lý các lượt FAIL.' },
    ],
    tip: { title: 'Đọc đúng tỷ lệ', detail: 'FPY tính lượt đầu tiên của từng serial tại công đoạn. Tỷ lệ đạt theo lượt tính cả những lần kiểm tra lại.' },
  }],
])

export function RoleGuidePage({ profile }: { profile: Profile }) {
  const roles = profile.roles.filter(role => guides.has(role))
  const [selection, setSelection] = useState('')
  const role = (roles.includes(selection) ? selection : roles[0]) ?? ''
  const guide = guides.get(role)
  const steps = guide?.steps.map(step => ({
    ...step,
    shortcuts: step.shortcuts.filter(link => link.grants.every(grant => profile.permissions.includes(grant))),
  })).filter(step => step.shortcuts.length > 0)

  return <div className="role-guide">
    <header className="page-heading">
      <h1>Hướng dẫn vai trò</h1>
      {roles.length > 1 && <label className="field">
        <span className="field-label">Vai trò đang xem</span>
        <select value={role} onChange={event => setSelection(event.target.value)}>
          {roles.map(name => <option key={name} value={name}>{roleLabel(name)}</option>)}
        </select>
      </label>}
    </header>
    {guide && <section className="role-guide-intro" aria-labelledby="role-guide-name">
      <span className="role-guide-symbol"><guide.icon size={27} aria-hidden /></span>
      <div>
        <h2 id="role-guide-name">{roleLabel(role)}</h2>
        <p>{guide.summary}</p>
      </div>
    </section>}
    {guide && steps?.length ? <div className="role-guide-columns">
      <section className="panel role-guide-workflow" aria-labelledby="role-guide-steps">
        <h2 id="role-guide-steps">Các bước làm việc</h2>
        <ol className="role-guide-steps" role="list">
          {steps.map((step, index) => <li key={step.title}>
            <span className="role-guide-number" aria-hidden>{index + 1}</span>
            <div>
              <h3>{step.title}</h3>
              <p className="muted">{step.detail}</p>
              <div className="role-guide-links">
                {step.shortcuts.map(link => <Link className="role-guide-link" key={link.to} to={link.to}>
                  {link.label} <ArrowRight size={15} aria-hidden />
                </Link>)}
              </div>
            </div>
          </li>)}
        </ol>
      </section>
      <aside className="role-guide-aside" aria-label="Bàn giao và hỗ trợ">
        <section className="panel">
          <h2>Phối hợp với ai?</h2>
          <dl className="role-guide-handoffs">
            {guide.handoffs.map(item => <div key={item.team}>
              <dt>{item.team}</dt>
              <dd className="muted">{item.detail}</dd>
            </div>)}
          </dl>
        </section>
        <section className="panel role-guide-tip">
          <h2>{guide.tip.title}</h2>
          <p className="muted">{guide.tip.detail}</p>
          <Link className="role-guide-link" to="/tai-khoan">Xem quyền của tôi <ArrowRight size={15} aria-hidden /></Link>
        </section>
      </aside>
    </div> : <section className="panel">
      <h2>Kiểm tra quyền làm việc</h2>
      <p className="muted">Xem các quyền được cấp trong hồ sơ hoặc liên hệ quản trị viên để biết công việc bạn có thể thực hiện.</p>
      <Link className="role-guide-link" to="/tai-khoan">Xem quyền của tôi <ArrowRight size={15} aria-hidden /></Link>
    </section>}
  </div>
}
