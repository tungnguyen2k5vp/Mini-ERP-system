import { useQuery } from '@tanstack/react-query'
import type { FormEvent, ReactNode } from 'react'
import { DataTable } from '../../components/data-table'
import { ErrorNotice } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, ApiError, type Page, type Profile } from '../../lib/api'
import { date } from '../../lib/format'
import { queryClient } from '../../lib/query'
import { Link } from 'react-router'
import type { MesEvent, MesOptions, MesOrder, MesSerial, OrderStatus, Outcome, Stage } from './types'
import './mes.css'

export const route = '/san-xuat'
export const endpoint = '/mes'
export const orderPath = (id: number) => route + '/lenh/' + id
export const serialPath = (id: string) => route + '/serial/' + id
export const statusLabels: Record<OrderStatus, string> = { 1: 'Nháp', 2: 'Đã phát hành', 3: 'Hoàn tất', 4: 'Đã hủy' }
export const stageLabels: Record<Stage, string> = { 1: 'Lắp ráp', 2: 'Kiểm tra', 3: 'Đóng gói', 4: 'Hoàn tất' }
export const orderStatuses = [1, 2, 3, 4] as const
export const stages = [1, 2, 3] as const

export const canManage = (profile: Profile) => profile.permissions.includes('Mes.Manage')
export const canReport = (profile: Profile) => profile.permissions.includes('Mes.Quality')
export const canRecordStage = (profile: Profile, stage: Stage) => stage !== 4 &&
  profile.permissions.includes(stage === 2 ? 'Mes.Inspect' : 'Mes.Record')
export const canImport = (profile: Profile) => ['Mes.Record', 'Mes.Inspect'].some(grant => profile.permissions.includes(grant))
export const uncertain = (error: unknown) => !(error instanceof ApiError) || error.status === 0 ||
  error.status === 408 || error.status >= 500
export const refreshMes = () => queryClient.invalidateQueries({ queryKey: [endpoint] })

export type MesOrderDetail = { order: MesOrder; serials: Page<MesSerial> }
export type MesSerialTrace = { order: MesOrder; serial: MesSerial; events: Page<MesEvent> }

export function useOptions(enabled = true) {
  return useQuery({ queryKey: [endpoint, 'options'], queryFn: ({ signal }) => api<MesOptions>(endpoint + '/options', { signal }), enabled })
}

export function filters(event: FormEvent<HTMLFormElement>) {
  event.preventDefault()
  const params = new URLSearchParams()
  for (const [key, value] of new FormData(event.currentTarget)) {
    if (typeof value === 'string' && value.trim()) params.set(key, value.trim())
  }
  return params
}

export function pageParams(params: URLSearchParams) {
  const next = new URLSearchParams(params)
  next.set('pageSize', '20')
  return next
}

export function withPage(params: URLSearchParams, page: number) {
  const next = new URLSearchParams(params)
  if (page > 1) next.set('page', String(page))
  else next.delete('page')
  return next
}

export function filterKey(params: URLSearchParams) {
  return String(withPage(params, 1))
}

export function Retry({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  if (!error) return null
  return <div className="form-stack mb-4">
    <ErrorNotice error={error} />
    <div><Button type="button" variant="outline" onClick={onRetry}>Thử tải lại</Button></div>
  </div>
}

export function Status({ value }: { value: OrderStatus }) {
  const styles = { 1: 'badge-revision', 2: 'badge-warn', 3: 'badge-good', 4: 'badge-error' }
  return <span className={'badge ' + styles[value]}>{statusLabels[value]}</span>
}

export function Result({ value }: { value: Outcome | null }) {
  return value === null ? <span className="muted">Chưa ghi</span> :
    <span className={'badge ' + (value === 1 ? 'badge-good' : 'badge-error')}>{value === 1 ? 'PASS' : 'FAIL'}</span>
}

export function Time({ value }: { value: string | null }) {
  return value ? <time dateTime={value}>{date(value)}</time> : <span className="muted">Chưa ghi</span>
}

export function EventsTable({ events, label, onPage, trace = false }: {
  events: Page<MesEvent>; label: string; onPage: (page: number) => void; trace?: boolean
}) {
  return <DataTable page={events} label={label} onPage={onPage} columns={[
    trace ? { accessorKey: 'sequence', header: 'Thứ tự', cell: ({ row }) => <span className="number">{row.original.sequence}</span> } :
      { accessorKey: 'serial', header: 'Serial · Lệnh', cell: ({ row }) => <div className="mes-table-identity">
        <Link className="record-link wrap-anywhere" to={serialPath(row.original.serialId)}>{row.original.serial}</Link>
        <Link className="record-link text-xs" to={orderPath(row.original.orderId)}>{row.original.orderNumber}</Link>
      </div> },
    { accessorKey: 'stageName', header: 'Công đoạn · Trạm', cell: ({ row }) => <div className="table-identity">
      <strong>{row.original.stageName}</strong><span>{row.original.stationCode}</span>
    </div> },
    { accessorKey: 'attempt', header: 'Lần thử', cell: ({ row }) => <span className="number">{row.original.attempt}</span> },
    { accessorKey: 'outcome', header: 'Kết quả', cell: ({ row }) => <Result value={row.original.outcome} /> },
    { accessorKey: 'recordedAtUtc', header: 'Ghi nhận · Trạm báo', cell: ({ row }) => <div className="table-identity">
      <Time value={row.original.recordedAtUtc} /><span><Time value={row.original.occurredAtUtc} /></span>
    </div> },
    { accessorKey: 'actor', header: 'Người ghi · Nguồn', cell: ({ row }) => <div className="mes-table-identity wrap-anywhere">
      <strong>{row.original.actor}</strong><span className="muted text-xs">{row.original.ingress}</span>
      {row.original.note && <span className="text-xs mes-note">{row.original.note}</span>}
    </div> },
    { accessorKey: 'eventId', header: 'UUID sự kiện', cell: ({ row }) => <code className="mes-uuid">{row.original.eventId}</code> },
  ]} />
}

export function Facts({ children }: { children: ReactNode }) {
  return <dl className="mes-facts">{children}</dl>
}
