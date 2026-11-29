import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, BookOpen, ChevronLeft, ChevronRight, Info, Plus } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { EmptyState, ErrorNotice, Loading } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, ApiError, json, type Page, type Profile } from '../../lib/api'
import { date } from '../../lib/format'
import { AssistantComposer } from './assistant-composer'
import { AssistantTurn, Sources } from './assistant-turn'
import { active, conversationPath, endpoint, modes, route, scopeOf, type Ask, type Conversation, type ConversationDetail,
  type Mode, type Source, type Status, type Turn, type Vote } from './contracts'

const options = Object.keys(modes) as Mode[]
const pageSize = 10

function Retry({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  return error ? <div className="space-y-2"><ErrorNotice error={error} />
    <Button type="button" variant="outline" onClick={onRetry}>Thử tải lại</Button>
  </div> : null
}

function Pages({ page, total, onPage }: { page: number; total: number; onPage: (page: number) => void }) {
  const count = Math.max(1, Math.ceil(total / pageSize))
  if (count === 1) return null
  return <div className="action-row justify-between" role="group" aria-label="Phân trang">
    <Button type="button" variant="outline" className="icon-button" aria-label="Trang trước" disabled={page <= 1}
      onClick={() => onPage(page - 1)}><ChevronLeft size={16} aria-hidden /></Button>
    <span className="muted text-sm">Trang {page} / {count}</span>
    <Button type="button" variant="outline" className="icon-button" aria-label="Trang sau" disabled={page >= count}
      onClick={() => onPage(page + 1)}><ChevronRight size={16} aria-hidden /></Button>
  </div>
}

function KnowledgeLibrary({ sources, fetching, error, onRetry }: { sources: Source[]; fetching: boolean; error: unknown; onRetry: () => void }) {
  return <section className="panel form-stack" aria-labelledby="assistant-library">
    <div className="flex items-center gap-2"><BookOpen size={17} aria-hidden /><h2 id="assistant-library">Tài liệu hướng dẫn</h2></div>
    <Retry error={error} onRetry={onRetry} />
    {fetching && <Loading label="Đang tải tài liệu" />}
    {sources.length > 0 && <Sources sources={sources.map(source => ({ ...source, excerpt: null, version: null }))} />}
    {!fetching && !error && !sources.length && <p className="muted text-sm">Không có tài liệu trong quyền truy cập hiện tại.</p>}
  </section>
}

function ConversationList({ scope, chosen, available }: { scope: string; chosen?: string; available: Mode[] }) {
  const [mode, setMode] = useState<Mode>('knowledge')
  const [page, setPage] = useState(1)
  const navigate = useNavigate()
  const cache = useQueryClient()
  const list = useQuery({
    queryKey: ['assistant', scope, 'conversations', page],
    queryFn: ({ signal }) => api<Page<Conversation>>(endpoint + `/conversations?page=${page}&pageSize=${pageSize}`, { signal }),
  })
  const create = useMutation({
    mutationFn: (selected: Mode) => api<Conversation>(endpoint + '/conversations', json('POST', { mode: selected })),
    onSuccess: row => {
      setPage(1)
      void cache.invalidateQueries({ queryKey: ['assistant', scope, 'conversations'] })
      void navigate(route + '/' + row.id)
    },
  })
  const selected = available.includes(mode) ? mode : available[0]
  return <section className="panel form-stack" aria-labelledby="assistant-conversations">
    <h2 id="assistant-conversations">Cuộc trò chuyện</h2>
    <form className="form-stack" onSubmit={event => { event.preventDefault(); if (selected) create.mutate(selected) }}>
      <label className="field"><span className="field-label">Chế độ</span>
        <select value={selected ?? ''} disabled={!available.length || create.isPending} onChange={event => setMode(event.target.value as Mode)}>
          {!available.length && <option value="">Chưa tải được chế độ</option>}
          {available.map(item => <option value={item} key={item}>{modes[item]}</option>)}
        </select>
      </label>
      <Button type="submit" disabled={!selected || create.isPending}><Plus size={16} aria-hidden /> {create.isPending ? 'Đang tạo…' : 'Cuộc trò chuyện mới'}</Button>
    </form>
    <ErrorNotice error={create.error} />
    <Retry error={list.error} onRetry={() => void list.refetch()} />
    {list.isPending && <Loading label="Đang tải cuộc trò chuyện" />}
    {list.data && (list.data.total === 0 ? <p className="muted text-sm">Bạn chưa có cuộc trò chuyện.</p> : <details>
      <summary className="text-sm font-semibold">Lịch sử cuộc trò chuyện</summary>
      <nav aria-label="Lịch sử cuộc trò chuyện"><ul className="divide-y divide-[var(--line)]">
        {list.data.items.map(row => <li key={row.id}><Link className={'block py-2.5 wrap-anywhere ' + (row.id === chosen ? 'record-link' : '')}
          aria-current={row.id === chosen ? 'page' : undefined} to={route + '/' + row.id}>
          <span className="block font-semibold text-sm">{row.title}</span>
          <time className="muted block text-xs" dateTime={row.createdAtUtc}>{date(row.createdAtUtc)}</time>
        </Link></li>)}
      </ul></nav>
      <Pages page={list.data.pageNumber} total={list.data.total} onPage={setPage} />
    </details>)}
  </section>
}

function ConversationView({ id, scope, profile, sources, configured }: { id: string; scope: string; profile: Profile; sources: Source[]; configured: boolean }) {
  const path = conversationPath(id)
  const cache = useQueryClient()
  const [page, setPage] = useState(1)
  const [settled, setSettled] = useState<string | null>(null)
  const [pending, setPending] = useState<string | null>(null)
  const [uncertain, setUncertain] = useState(false)
  const [updated, setUpdated] = useState('')
  const guard = useRef<string | null>(null)
  const abort = useRef<AbortController>(null)
  const detailKey = ['assistant', scope, 'conversation', id]
  const detail = useQuery({
    queryKey: [...detailKey, page],
    queryFn: ({ signal }) => api<ConversationDetail>(path + `?page=${page}&pageSize=${pageSize}`, { signal }),
    refetchOnMount: 'always', refetchOnWindowFocus: 'always',
    refetchInterval: query => (!pending || pending === settled) && query.state.data?.turns.items.some(active) ? 1500 : false,
  })
  const receipt = useQuery({
    queryKey: ['assistant', scope, 'request', id, pending], enabled: Boolean(pending),
    queryFn: async ({ signal }) => {
      try { return await api<Turn>(path + '/requests/' + pending, { signal }) }
      catch (error) { if (error instanceof ApiError && error.status === 404) return null; throw error }
    },
    refetchInterval: query => pending && (query.state.data ? active(query.state.data) : !uncertain) ? 1500 : false,
  })
  function refresh() { void cache.invalidateQueries({ queryKey: detailKey }) }
  const send = useMutation({
    mutationFn: ({ ask, signal }: { ask: Ask; signal: AbortSignal }) => api<Turn>(path + '/turns', { ...json('POST', ask), signal }),
    onSuccess: turn => {
      cache.setQueryData(['assistant', scope, 'request', id, turn.requestId], turn)
      refresh()
    },
    onError: (error, { ask }) => {
      if (ask.requestId !== guard.current) return
      if (error instanceof Error && error.name === 'AbortError') return
      if (error instanceof ApiError && [400, 401, 403, 404, 409, 422, 429].includes(error.status)) {
        guard.current = null
        setPending(null)
        refresh()
      } else setUncertain(true)
    },
  })
  const update = useMutation({
    mutationFn: ({ turn, vote }: { turn: Turn; vote?: Vote }) => api<Turn>(path + '/turns/' + turn.id + (vote === undefined ? '/stop' : '/feedback'),
      vote === undefined ? { method: 'POST' } : json('PUT', { vote })),
    onSuccess: (updatedTurn, { turn, vote }) => {
      if (vote === undefined && turn.requestId === guard.current) abort.current?.abort()
      setUpdated(vote === undefined ? 'Đã gửi yêu cầu dừng.' : 'Đã lưu phản hồi.')
      cache.setQueriesData<ConversationDetail>({ queryKey: detailKey }, current => current && ({ ...current, turns: {
        ...current.turns, items: current.turns.items.map(item => item.id === updatedTurn.id && !item.hidden ? updatedTurn : item),
      } }))
      if (turn.requestId === guard.current) cache.setQueryData(['assistant', scope, 'request', id, turn.requestId], updatedTurn)
      refresh()
    },
  })
  useEffect(() => {
    if (!pending || !receipt.data || active(receipt.data)) return
    void cache.invalidateQueries({ queryKey: ['assistant', scope, 'conversation', id] })
  }, [pending, receipt.data, cache, scope, id])
  const terminal = receipt.data && !active(receipt.data) ? receipt.data.requestId : null
  if (terminal && terminal !== settled) setSettled(terminal)
  const data = detail.isError ? undefined : detail.data
  if (!data) return <div className="form-stack"><Retry error={detail.error} onRetry={() => void detail.refetch()} />
    {detail.isPending && <Loading label="Đang tải cuộc trò chuyện" />}</div>
  const recent = receipt.data
  const recorded = data.turns.items.find(turn => turn.id === recent?.id)
  const turns = recent && page === 1 && (!recorded || (!recorded.hidden && active(recorded) && !active(recent))) ?
    [recent, ...data.turns.items.filter(turn => turn.id !== recent.id)] : data.turns.items
  const busy = Boolean(pending && (!recent || active(recent))) || turns.some(active)
  const mayAsk = configured && !busy
  return <div className="form-stack min-w-0">
    <div className="panel form-stack"><div>
      <h2>{data.conversation.title}</h2>
      <p className="muted text-sm">{modes[data.conversation.mode]}</p>
    </div>
      {busy && <p role="status" className="muted text-sm">{uncertain ? 'Chưa nhận được xác nhận. Bạn có thể kiểm tra yêu cầu đã gửi.' : 'Đang xử lý yêu cầu.'}</p>}
      {busy && uncertain && pending && <div className="action-row">
        <Button type="button" variant="outline" disabled={receipt.isFetching} onClick={() => void receipt.refetch()}>Kiểm tra yêu cầu đã gửi</Button>
        {receipt.data === null && !receipt.isFetching && <Button type="button" variant="ghost" onClick={() => {
          guard.current = null
          setPending(null)
          setUncertain(false)
          send.reset()
          refresh()
        }}>Tiếp tục soạn câu hỏi</Button>}
      </div>}
      <ErrorNotice error={send.error instanceof Error && send.error.name === 'AbortError' ? null : send.error} />
      <ErrorNotice error={update.error} />
      {updated && <p className="muted text-sm" role="status">{updated}</p>}
    </div>
    <AssistantComposer key={settled ?? 'draft'} mode={data.conversation.mode} profile={profile} sources={sources} disabled={!mayAsk}
      onAsk={input => {
        if (!mayAsk || (guard.current && guard.current !== pending)) return
        const requestId = crypto.randomUUID()
        guard.current = requestId
        abort.current = new AbortController()
        setPending(requestId)
        setUncertain(false)
        setUpdated('')
        setPage(1)
        send.mutate({ ask: { ...input, requestId }, signal: abort.current.signal })
      }} />
    <section className="form-stack min-w-0" aria-labelledby="assistant-turns">
      <h2 id="assistant-turns">Lịch sử câu hỏi</h2>
      <Retry error={detail.error} onRetry={() => void detail.refetch()} />
      {turns.length === 0 && <EmptyState>Chưa có câu hỏi trong cuộc trò chuyện này.</EmptyState>}
      {turns.map(turn => <AssistantTurn key={turn.id} turn={turn} updating={update.isPending} onStop={() => update.mutate({ turn })}
        onFeedback={vote => update.mutate({ turn, vote })} onRefresh={() => { void api<Turn>(path + '/turns/' + turn.id).then(refresh, refresh) }} />)}
      <Pages page={data.turns.pageNumber} total={data.turns.total} onPage={setPage} />
    </section>
  </div>
}

export function AssistantPage({ profile }: { profile: Profile }) {
  const { conversationId } = useParams()
  const scope = scopeOf(profile)
  const status = useQuery({ queryKey: ['assistant', scope, 'status'], queryFn: ({ signal }) => api<Status>(endpoint + '/status', { signal }) })
  const knowledge = useQuery({ queryKey: ['assistant', scope, 'knowledge'], queryFn: ({ signal }) => api<Source[]>(endpoint + '/knowledge', { signal }),
    refetchOnMount: 'always', refetchOnWindowFocus: 'always' })
  const configured = !status.isError && status.data?.enabled === true && status.data.configured === true
  const sources = knowledge.isError ? [] : knowledge.data ?? []
  return <>
    <header className="page-heading"><div><h1>Trợ lý MiniErp</h1>
      <p className="page-description">Tra cứu hướng dẫn và dữ liệu MiniErp theo quyền của bạn. Trợ lý chỉ đọc dữ liệu nghiệp vụ.</p></div></header>
    <div className="form-stack">
      <Retry error={status.error} onRetry={() => void status.refetch()} />
      {status.isPending && <Loading label="Đang kiểm tra dịch vụ AI" />}
      {status.data && !status.isError && !configured && <div className="notice" role="status"><Info size={18} aria-hidden /><div>
        <p className="font-semibold">{status.data.configured ? 'Dịch vụ AI đang tắt' : 'Chưa cấu hình dịch vụ AI'}</p>
        <p className="text-sm">Bạn vẫn có thể mở tài liệu hướng dẫn và xem lịch sử được phép.</p>
      </div></div>}
      <div className="grid min-w-0 gap-4 lg:grid-cols-[minmax(225px,1fr)_minmax(0,2.5fr)]">
        <aside className="self-start min-w-0" aria-label="Điều hướng trợ lý">
          <ConversationList key={scope} scope={scope} chosen={conversationId}
            available={status.data?.modes.filter(mode => options.includes(mode)) ?? []} />
        </aside>
        <div className="form-stack self-start min-w-0">
          {conversationId && <ConversationView key={scope + conversationId} id={conversationId} scope={scope} profile={profile} configured={configured} sources={sources} />}
          <KnowledgeLibrary sources={sources} fetching={knowledge.isPending} error={knowledge.error} onRetry={() => void knowledge.refetch()} />
        </div>
      </div>
    </div>
  </>
}

export function AssistantDocumentPage({ profile }: { profile: Profile }) {
  const { docId, sectionId } = useParams()
  const scope = scopeOf(profile)
  const query = useQuery({
    queryKey: ['assistant', scope, 'knowledge', docId, sectionId],
    queryFn: ({ signal }) => api<Source>(endpoint + '/knowledge/' + encodeURIComponent(docId ?? '') + '/' + encodeURIComponent(sectionId ?? ''), { signal }),
    refetchOnMount: 'always', refetchOnWindowFocus: 'always',
  })
  const document = query.isError ? undefined : query.data
  return <>
    <Link to={route} className="back-link"><ArrowLeft size={16} aria-hidden /> Quay lại trợ lý</Link>
    <header className="page-heading"><div><h1>{document?.title ?? 'Tài liệu hướng dẫn'}</h1>
      {document?.version && <p className="page-description">Phiên bản {document.version}</p>}</div></header>
    <Retry error={query.error} onRetry={() => void query.refetch()} />
    {query.isPending && <Loading label="Đang tải tài liệu" />}
    {document?.excerpt && <article className="panel max-w-4xl"><p className="max-w-[75ch] whitespace-pre-wrap wrap-anywhere">{document.excerpt}</p></article>}
  </>
}
