import { useMutation } from '@tanstack/react-query'
import { Check, ChevronRight } from 'lucide-react'
import { useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Profile } from '../../lib/api'
import {
  canRecordStage, endpoint, Facts, refreshMes, Result, Retry, serialPath, stageLabels, stages, uncertain,
  useOptions, type MesSerialTrace,
} from './shared'
import type { MesEvent, MesEventInput, MesEventResult, MesOrder } from './types'

export function StationSimulator({ order, trace, profile, pending, setPending, setRecording }: {
  order: MesOrder; trace: MesSerialTrace | undefined; profile: Profile
  pending: MesEventInput | null; setPending: (input: MesEventInput | null) => void; setRecording: (recording: boolean) => void
}) {
  const [message, setMessage] = useState('')
  const [error, setError] = useState<unknown>(null)
  const form = useRef<HTMLFormElement>(null)
  const serial = trace?.serial
  const available = serial && trace?.order.status === 2 && order.status === 2 &&
    serial.stageAttempts < 100 && canRecordStage(profile, serial.stage)
  const options = useOptions(Boolean(available))
  const station = available ? options.data?.stations.find(option => option.stage === serial.stage) : undefined
  const eventPath = endpoint + '/orders/' + order.id + '/events'

  async function confirmEvent({ event, duplicate }: MesEventResult) {
    setError(null)
    form.current?.reset()
    await refreshMes()
    setPending(null)
    setMessage(`${duplicate ? 'Kết quả đã có' : 'Đã ghi kết quả'} cho ${event.serial} · ${event.stageName} · Lần ${event.attempt} · ${event.outcome === 1 ? 'PASS' : 'FAIL'}.`)
  }
  const record = useMutation({
    mutationFn: (input: MesEventInput) => api<MesEventResult>(eventPath, json('POST', input)),
    onMutate: () => { setRecording(true) },
    onSuccess: confirmEvent,
    onError: async (failure, input) => {
      setError(failure)
      if (uncertain(failure)) setPending(input)
      else if (failure instanceof ApiError && failure.status === 409) {
        await refreshMes()
        if (['mes_stage_conflict', 'mes_order_state', 'mes_attempt_limit', 'mes_clock_conflict'].includes(failure.problem.code ?? ''))
          setPending(null)
      }
    },
    onSettled: () => { setRecording(false) },
  })
  const verify = useMutation({
    mutationFn: async (input: MesEventInput) => {
      const event = await api<MesEvent>(endpoint + '/events/' + input.eventId)
      if (event.orderId !== order.id || event.serial !== input.serial || event.stationCode !== input.stationCode ||
        event.outcome !== input.outcome || (event.note ?? '') !== (input.note ?? '')) {
        throw new ApiError(409, { title: 'UUID này thuộc về một kết quả có nội dung khác.' })
      }
      return event
    },
    onSuccess: event => confirmEvent({ event, duplicate: true }),
    onError: setError,
  })
  const busy = record.isPending || verify.isPending
  const guarded = busy || pending !== null

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!station || !serial || guarded) return
    const body = new FormData(event.currentTarget)
    const outcome = body.get('outcome')
    if (outcome !== '1' && outcome !== '2') return
    setError(null)
    setMessage('')
    record.mutate({
      eventId: crypto.randomUUID(), serial: serial.serial, stationCode: station.code,
      outcome: outcome === '1' ? 1 : 2, note: String(body.get('note') ?? '').trim() || undefined,
    })
  }

  return <>
    <ErrorNotice error={error} />
    {message && !pending && <div className="notice notice-good" role="status"><Check size={18} aria-hidden />{message}</div>}
    {pending ? <div className="form-stack">
      <div className="notice" role="status"><div className="min-w-0">
        <p>Chưa xác nhận được kết quả. Kiểm tra UUID hoặc gửi lại đúng yêu cầu này trước khi ghi kết quả mới.</p>
        <code className="mes-uuid">{pending.eventId}</code>
      </div></div>
      <Facts>
        <div><dt>Serial</dt><dd>{pending.serial}</dd></div>
        <div><dt>Trạm</dt><dd>{pending.stationCode}</dd></div>
        <div><dt>Kết quả</dt><dd><Result value={pending.outcome} /></dd></div>
      </Facts>
      {pending.note && <p className="mes-note muted text-sm">{pending.note}</p>}
      <div className="action-row">
        <Button variant="outline" disabled={busy} onClick={() => { setError(null); verify.mutate(pending) }}>
          {verify.isPending ? 'Đang đối chiếu…' : 'Đối chiếu UUID'}
        </Button>
        <Button disabled={busy} onClick={() => { setError(null); record.mutate(pending) }}>
          {record.isPending ? 'Đang gửi…' : 'Gửi lại cùng UUID'}
        </Button>
      </div>
    </div> : serial && <>
      <ol className="mes-stage-route" role="list" aria-label="Tuyến công đoạn">
        {stages.map((stage, index) => <li key={stage} className="inline-flex items-center gap-2">
          {index > 0 && <ChevronRight size={14} aria-hidden className="muted" />}
          <span className="badge" aria-current={stage === serial.stage ? 'step' : undefined}>{stageLabels[stage]}</span>
        </li>)}
      </ol>
      <div className="action-row justify-between">
        <p className="muted text-sm">{serial.stage === 4 ? 'Đã hoàn tất đóng gói' :
          serial.lastOutcome === 2 ? 'Đang chờ làm lại' : 'Công đoạn tiếp theo'}{serial.stage !== 4 && ' · ' + stageLabels[serial.stage]}</p>
        <Link className="record-link text-sm" to={serialPath(serial.id)}>Lịch sử serial</Link>
      </div>
      {!available && serial.stage !== 4 && <p className="muted text-sm">
        {order.status === 1 ? 'Phát hành lệnh để bắt đầu ghi kết quả.' :
          order.status === 4 ? 'Lệnh đã hủy.' : serial.stageAttempts >= 100 ? 'Công đoạn đã đạt giới hạn 100 lần thử.' :
            'Vai trò của bạn chỉ xem được công đoạn này.'}
      </p>}
      {available && <Retry error={options.error} onRetry={() => void options.refetch()} />}
      {available && options.isPending && <Loading label="Đang tải trạm" />}
      {available && options.data && !station && <p className="muted">Chưa có trạm cho công đoạn này.</p>}
      {station && <form ref={form} className="form-stack" onSubmit={submit} aria-label="Ghi kết quả trạm">
        <fieldset key={serial.id} className="form-stack" disabled={busy}>
          <legend className="mb-2 text-sm font-semibold">Trạm giả lập · {station.code}</legend>
          <p className="muted text-sm">Lần thử {serial.stageAttempts + 1} · Dùng thời gian máy chủ</p>
          <fieldset>
            <legend className="field-label">Kết quả</legend>
            <div className="action-row">
              <label className="checkbox-row"><input type="radio" name="outcome" value="1" required /> PASS · Đạt</label>
              <label className="checkbox-row"><input type="radio" name="outcome" value="2" required /> FAIL · Không đạt</label>
            </div>
          </fieldset>
          <label className="field"><span className="field-label">Ghi chú (không bắt buộc)</span>
            <textarea rows={2} maxLength={300} name="note" />
          </label>
        </fieldset>
        <div><Button type="submit" disabled={busy}>{record.isPending ? 'Đang ghi…' : 'Ghi kết quả'}</Button></div>
      </form>}
    </>}
  </>
}
