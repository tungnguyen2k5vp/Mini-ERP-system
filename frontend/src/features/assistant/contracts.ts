import type { Page, Profile } from '../../lib/api'

export const endpoint = '/assistant'
export const route = '/tro-ly'
export const modes = { knowledge: 'Hướng dẫn', business: 'Kinh doanh', inventory: 'Kho hàng' } as const
export type Mode = keyof typeof modes
export type Status = { enabled: boolean; configured: boolean; modes: Mode[] }
export type Conversation = { id: string; mode: Mode; title: string; createdAtUtc: string }
export type Source = { id: string; title: string; kind: string; href: string | null; excerpt: string | null; version: string | null }
export type Evidence = {
  title: string; from: string | null; to: string | null; asOfUtc: string | null; assumptions: string[]
  columns: { key: string; label: string; unit: string }[]
  rows: { label: string; values: Record<string, number | null> }[]
  sources: Source[]
}
export type Vote = 1 | -1 | null
export type Turn = {
  id: string; requestId: string; status: 'pending' | 'running' | 'completed' | 'stopped' | 'failed' | 'unknown'
  outcome: string | null; createdAtUtc: string; completedAtUtc: string | null; hidden: boolean
  question: string | null; answer: string | null; citationIds: string[] | null; evidence: Evidence | null; vote: Vote
}
export type ConversationDetail = { conversation: Conversation; turns: Page<Turn> }
export type Ask = { requestId: string; question: string; intent?: string; from?: string; to?: string; warehouseId?: string; productId?: string; partnerId?: string }

export const active = (turn: Turn) => turn.status === 'pending' || turn.status === 'running'
export const scopeOf = (profile: Profile) => [profile.id, ...[...profile.permissions].sort()].join('|')
export const conversationPath = (id: string) => endpoint + '/conversations/' + encodeURIComponent(id)
export const internalSource = (href: string | null) => href?.startsWith('/') && !href.startsWith('//') && !href.includes('\\') ? href : null
