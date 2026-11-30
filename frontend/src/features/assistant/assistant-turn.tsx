import { ClipboardCopy, ExternalLink, Square, ThumbsDown, ThumbsUp } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import { Button } from '../../components/ui/button'
import { calendarDate, date } from '../../lib/format'
import { formatQuantity } from '../../lib/labels'
import { active, internalSource, type Evidence, type Source, type Turn, type Vote } from './contracts'

const states: Record<Turn['status'], string> = {
  pending: 'Đang chuẩn bị dữ liệu', running: 'Đang chờ phản hồi', completed: 'Đã hoàn tất', stopped: 'Đã dừng', failed: 'Không thể trả lời', unknown: 'Chưa xác định kết quả',
}
const outcomes: Record<string, string> = {
  insufficient_evidence: 'Chưa đủ bằng chứng để trả lời câu hỏi này. Hãy kiểm tra chủ đề, bộ lọc và các nguồn hiện có.',
  provider_disabled: 'Chưa cấu hình dịch vụ AI.', invalid_provider_response: 'Dịch vụ AI trả kết quả không hợp lệ.',
  provider_timeout: 'Dịch vụ AI chưa phản hồi trong thời gian cho phép.', provider_failed: 'Dịch vụ AI gặp lỗi.',
  permissions_revoked: 'Lượt này đã được ẩn theo quyền hiện tại.', dispatch_unknown: 'Hệ thống chưa xác nhận được kết quả của yêu cầu đã gửi.',
  provider_usage_anomaly: 'Dịch vụ AI báo số liệu sử dụng bất thường. Bạn có thể kiểm tra lại kết quả của lượt này.',
  evidence_too_large: 'Dữ liệu nguồn vượt giới hạn. Hãy chọn một chủ đề cụ thể hoặc thu hẹp bộ lọc.',
  quota_unavailable: 'Đã đạt giới hạn sử dụng AI. Bạn vẫn có thể tra cứu tài liệu và xem lịch sử.',
  stopped: 'Yêu cầu đã dừng. Bạn có thể kiểm tra lại trạng thái của lượt này.',
}
const units: Record<string, string> = { vnd: ' VND', percent: '%', days: ' ngày', ratio: '×' }

export function Sources({ sources }: { sources: Source[] }) {
  if (sources.length === 0) return null
  return <ul className="space-y-2">{sources.map(source => {
    const path = internalSource(source.href)
    return <li key={source.id} className="min-w-0">
      {path ? <Link to={path} className="record-link inline-flex items-baseline gap-2 wrap-anywhere">{source.title}<ExternalLink size={13} aria-hidden className="shrink-0" /></Link>
        : <strong className="text-sm wrap-anywhere">{source.title}</strong>}
      {source.version && <p className="muted text-xs">Phiên bản {source.version}</p>}
      {source.excerpt && <p className="muted mt-1 text-sm wrap-anywhere">{source.excerpt}</p>}
    </li>
  })}</ul>
}

function EvidenceDetails({ evidence }: { evidence: Evidence }) {
  const { from, to, asOfUtc } = evidence
  return <div className="min-w-0 space-y-3">
    <h4 className="font-semibold">{evidence.title}</h4>
    {(from || to || asOfUtc) && <dl className="action-row text-sm">
      {from && <div><dt className="muted inline">Từ </dt><dd className="inline"><time dateTime={from}>{calendarDate(from)}</time></dd></div>}
      {to && <div><dt className="muted inline">Đến </dt><dd className="inline"><time dateTime={to}>{calendarDate(to)}</time></dd></div>}
      {asOfUtc && <div><dt className="muted inline">Dữ liệu đến </dt><dd className="inline"><time dateTime={asOfUtc}>{date(asOfUtc)}</time></dd></div>}
    </dl>}
    {evidence.assumptions.length > 0 && <ul className="muted list-disc space-y-1 pl-5 text-sm">
      {evidence.assumptions.map((note, index) => <li key={index}>{note}</li>)}
    </ul>}
    {evidence.columns.length > 0 && evidence.rows.length > 0 && <div className="table-panel">
      <p className="table-mobile-hint">Cuộn ngang để xem thêm cột.</p>
      <div className="table-scroll" role="region" aria-label="Bảng số liệu nguồn" tabIndex={0}>
        <table aria-label="Bảng số liệu nguồn">
          <thead><tr><th scope="col">Mục</th>{evidence.columns.map(column => <th key={column.key} scope="col">{column.label}</th>)}</tr></thead>
          <tbody>{evidence.rows.map((row, index) => <tr key={index}>
            <td><div className="min-w-40 max-w-72 wrap-anywhere">{row.label}</div></td>
            {evidence.columns.map(column => {
              const value = row.values[column.key]
              return <td key={column.key}>{value == null ? 'Chưa đủ dữ liệu' : <span className="number">{formatQuantity(value)}{units[column.unit]}</span>}</td>
            })}
          </tr>)}</tbody>
        </table>
      </div>
    </div>}
  </div>
}

export function AssistantTurn({ turn, updating, onStop, onFeedback, onRefresh }: {
  turn: Turn; updating: boolean; onStop: () => void; onFeedback: (vote: Vote) => void; onRefresh: () => void
}) {
  const [message, setMessage] = useState('')
  if (turn.hidden) return <article className="panel"><p className="muted text-sm">Lượt này đã được ẩn theo quyền hiện tại.</p></article>
  const cited = new Set(turn.citationIds ?? [])
  const sources = turn.evidence?.sources.filter(source => cited.has(source.id)) ?? []
  const evidenceSources = turn.evidence?.sources.filter(source => !cited.has(source.id)) ?? []
  return <article className="panel form-stack">
    <div className="flex flex-wrap items-center justify-between gap-2">
      <time className="muted text-xs" dateTime={turn.createdAtUtc}>{date(turn.createdAtUtc)}</time>
      <span className={'badge ' + (turn.status === 'completed' ? 'badge-good' : active(turn) ? 'badge-warn' : 'badge-neutral')}>{states[turn.status]}</span>
    </div>
    {turn.question && <div className="space-y-1"><h3 className="font-semibold">Câu hỏi</h3><p className="whitespace-pre-wrap wrap-anywhere">{turn.question}</p></div>}
    {active(turn) && <div><Button type="button" variant="outline" disabled={updating} onClick={onStop}>
      <Square size={15} aria-hidden /> Dừng yêu cầu</Button></div>}
    {turn.outcome && outcomes[turn.outcome] && <p className="muted text-sm">{outcomes[turn.outcome]}</p>}
    {(turn.status === 'failed' || turn.status === 'unknown' || turn.status === 'stopped') && <div><Button type="button" variant="outline" disabled={updating}
      onClick={onRefresh}>Kiểm tra lại kết quả</Button></div>}
    {turn.answer && <div className="space-y-2"><h3 className="font-semibold">Giải thích</h3>
      <p className="max-w-[75ch] whitespace-pre-wrap wrap-anywhere">{turn.answer}</p>
      {sources.length > 0 && <><h4 className="font-semibold">Nguồn được trích dẫn</h4><Sources sources={sources} /></>}
    </div>}
    {turn.evidence && <section className="min-w-0 space-y-3 border-t border-[var(--line)] pt-3" aria-label="Dữ liệu nguồn">
      <EvidenceDetails evidence={turn.evidence} />
      {evidenceSources.length > 0 && <><h4 className="font-semibold">Nguồn dữ liệu</h4><Sources sources={evidenceSources} /></>}
    </section>}
    {turn.status === 'completed' && turn.answer && <div className="action-row">
      <Button type="button" variant="ghost" onClick={() => {
        if (!navigator.clipboard) { setMessage('Không thể sao chép.'); return }
        void navigator.clipboard.writeText(turn.answer ?? '').then(() => setMessage('Đã sao chép giải thích.'), () => setMessage('Không thể sao chép.'))
      }}><ClipboardCopy size={16} aria-hidden /> Sao chép</Button>
      <Button type="button" variant="outline" aria-pressed={turn.vote === 1} disabled={updating} onClick={() => onFeedback(turn.vote === 1 ? null : 1)}>
        <ThumbsUp size={16} aria-hidden /> Hữu ích</Button>
      <Button type="button" variant="outline" aria-pressed={turn.vote === -1} disabled={updating} onClick={() => onFeedback(turn.vote === -1 ? null : -1)}>
        <ThumbsDown size={16} aria-hidden /> Chưa hữu ích</Button>
      {message && <span className="muted text-sm" role="status">{message}</span>}
    </div>}
  </article>
}
