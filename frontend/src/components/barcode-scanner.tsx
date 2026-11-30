import { ScanBarcode, Video } from 'lucide-react'
import { useCallback, useEffect, useId, useRef, useState } from 'react'
import { api, ApiError, json } from '../lib/api'
import { ErrorNotice } from './feedback'
import { Button } from './ui/button'

export type BarcodeScan = {
  code: string; productId: string; sku: string; productName: string; unitId: string; unitName: string; unitFactor: number; baseUnitId: string
}

type NativeBarcodeDetector = new () => { detect(source: HTMLVideoElement): Promise<{ rawValue: string }[]> }
const detector = () => (globalThis as typeof globalThis & { BarcodeDetector?: NativeBarcodeDetector }).BarcodeDetector

function Camera({ onCode }: { onCode: (code: string) => void }) {
  const video = useRef<HTMLVideoElement>(null)
  const [error, setError] = useState('')
  useEffect(() => {
    const element = video.current
    const Detector = detector()
    let stopped = false
    let stream: MediaStream | undefined
    let timer: number | undefined
    async function start() {
      if (!Detector || !element || !navigator.mediaDevices?.getUserMedia) return
      try {
        const reader = new Detector()
        stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: 'environment' } } })
        if (stopped) { stream.getTracks().forEach(track => track.stop()); return }
        element.srcObject = stream
        await element.play()
        const tick = async () => {
          if (stopped) return
          try {
            const code = element.readyState >= 2 ? (await reader.detect(element))[0]?.rawValue : undefined
            if (stopped) return
            if (code) { onCode(code); return }
            timer = window.setTimeout(() => { void tick() }, 160)
          } catch {
            stream?.getTracks().forEach(track => track.stop())
            if (!stopped) setError('Không thể đọc mã bằng camera. Dùng máy quét hoặc nhập mã.')
          }
        }
        void tick()
      } catch (cause) {
        stream?.getTracks().forEach(track => track.stop())
        if (!stopped) setError(cause instanceof DOMException && cause.name === 'NotAllowedError'
          ? 'Chưa được cấp quyền camera. Dùng máy quét hoặc nhập mã.'
          : 'Không mở được camera. Dùng máy quét hoặc nhập mã.')
      }
    }
    void start()
    return () => {
      stopped = true
      window.clearTimeout(timer)
      stream?.getTracks().forEach(track => track.stop())
      if (element) element.srcObject = null
    }
  }, [onCode])
  return error ? <p role="alert" className="field-error">{error}</p> :
    <video aria-label="Hình ảnh camera quét mã vạch" className="max-h-64 w-full rounded object-contain" ref={video} muted playsInline />
}

export function BarcodeScanner({ context, onScan }: {
  context: 'catalog' | 'inventory' | 'purchase' | 'sales'; onScan: (scan: BarcodeScan) => string
}) {
  const id = useId()
  const input = useRef<HTMLInputElement>(null)
  const request = useRef<AbortController | null>(null)
  const [code, setCode] = useState('')
  const [pending, setPending] = useState(false)
  const [camera, setCamera] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [status, setStatus] = useState('')
  const apply = useRef(onScan)
  useEffect(() => { apply.current = onScan }, [onScan])
  useEffect(() => () => request.current?.abort(), [])
  const canUseCamera = Boolean(detector() && navigator.mediaDevices?.getUserMedia)

  const lookup = useCallback(async (value: string) => {
    if (request.current || !value) return
    const controller = new AbortController()
    request.current = controller
    setPending(true)
    setError(null)
    setStatus('')
    try {
      const result = await api<BarcodeScan>('/barcodes/scan', { ...json('POST', { code: value, context }), signal: controller.signal })
      setStatus(apply.current(result))
      input.current?.select()
    } catch (cause) {
      if (controller.signal.aborted) return
      setError(cause instanceof Error && !(cause instanceof ApiError) ? new ApiError(400, { detail: cause.message }) : cause)
      input.current?.select()
    } finally {
      request.current = null
      if (!controller.signal.aborted) setPending(false)
    }
  }, [context])
  const cameraCode = useCallback((value: string) => {
    setCamera(false); setCode(value); input.current?.focus(); void lookup(value)
  }, [lookup])

  return <div className="form-stack">
    <div className="field">
      <label htmlFor={id}>Quét mã vạch</label>
      <div className="flex flex-wrap items-center gap-2">
        <input className="min-w-0 flex-1" id={id} ref={input} value={code} aria-describedby={id + '-hint'} maxLength={80}
          autoComplete="off" spellCheck={false} onChange={event => setCode(event.target.value)}
          onKeyDown={event => {
            if (event.key === 'Enter') { event.preventDefault(); void lookup(event.currentTarget.value) }
          }} />
        <Button type="button" variant="outline" disabled={!code || pending} onClick={() => {
          input.current?.focus()
          void lookup(code)
        }}><ScanBarcode size={16} aria-hidden />{pending ? 'Đang tìm…' : 'Tra mã'}</Button>
        {canUseCamera && <Button type="button" variant="outline" disabled={pending} onClick={() => setCamera(open => !open)}>
          <Video size={16} aria-hidden />{camera ? 'Tắt camera' : 'Quét bằng camera'}
        </Button>}
      </div>
      <small id={id + '-hint'} className="muted">
        Dùng máy quét bàn phím hoặc nhập mã rồi nhấn Enter.
        {!canUseCamera && ' Camera không khả dụng trên trình duyệt này.'}
      </small>
    </div>
    {camera && <Camera onCode={cameraCode} />}
    <ErrorNotice error={error} />
    <p className="muted empty:hidden" role="status">{status}</p>
  </div>
}
