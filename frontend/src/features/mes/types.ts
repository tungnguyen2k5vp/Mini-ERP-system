export type OrderStatus = 1 | 2 | 3 | 4
export type Stage = 1 | 2 | 3 | 4
export type Outcome = 1 | 2

export type MesProductChoice = {
  id: string; sku: string; name: string; unitName: string; unitId: string; isActive: boolean
}

export type MesOrderInput = { requestId: string; productId: string; serials: string[]; note?: string }
export type MesEventInput = { eventId: string; serial: string; stationCode: string; outcome: Outcome; note?: string }

export type MesOrder = {
  id: number; number: string; productId: string; sku: string; productName: string; unitName: string
  plannedQuantity: number; completedQuantity: number; failedQuantity: number; hasEvents: boolean; status: OrderStatus
  note: string | null; cancellationReason: string | null; version: string
  createdAtUtc: string; releasedAtUtc: string | null; completedAtUtc: string | null; cancelledAtUtc: string | null
}

export type MesSerial = {
  id: string; orderId: number; serial: string; stage: Stage; stageAttempts: number; sequence: number
  lastOutcome: Outcome | null; lastRecordedAtUtc: string | null
}

export type MesEvent = {
  eventId: string; orderId: number; orderNumber: string; serialId: string; serial: string; stage: Stage; stageName: string
  stationCode: string; outcome: Outcome; attempt: number; sequence: number; actor: string; note: string | null
  occurredAtUtc: string; recordedAtUtc: string; ingress: string
}

export type MesStation = { code: string; name: string; stage: Stage }
export type MesOptions = { serverTimeUtc: string; stations: MesStation[] }
export type MesEventResult = { event: MesEvent; duplicate: boolean }
export type MesBatchResult = { created: number; duplicates: number; results: MesEventResult[] }

export type MesQualityReport = {
  from: string; to: string; asOfUtc: string; releasedSerials: number; completedSerials: number; wipSerials: number
  wip: { stage: Stage; stageName: string; waitingCount: number; failedCount: number }[]
  stages: {
    stage: Stage; stageName: string; firstAttemptCount: number; firstPassCount: number; firstPassYield: number | null
    attemptCount: number; passCount: number; failCount: number; retestCount: number; passRate: number | null
  }[]
  attempts: {
    stage: Stage; stageName: string; attempt: number; passCount: number; failCount: number; total: number; passRate: number | null
  }[]
}
