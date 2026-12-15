import { useMutation } from '@tanstack/react-query'
import { Download, FileUp } from 'lucide-react'
import { useRef, useState } from 'react'
import { ErrorNotice } from '../../components/feedback'
import { Button } from '../../components/ui/button'
import { api, download, type Profile } from '../../lib/api'
import { canRecordStage, endpoint, refreshMes, stageLabels, stages, uncertain } from './shared'
import type { MesBatchResult, MesOrder } from './types'

export function MesCsvImport({ order, profile, disabled }: { order: MesOrder; profile: Profile; disabled: boolean }) {
  const form = useRef<HTMLFormElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const path = endpoint + '/orders/' + order.id + '/events'
  const sample = useMutation({ mutationFn: () => download(path + '/sample.csv', order.number + '-mau.csv') })
  const send = useMutation({
    mutationFn: (input: File) => api<MesBatchResult>(path + '/csv', {
      method: 'POST', body: input, headers: { 'Content-Type': 'text/csv' },
    }),
    onSuccess: async () => {
      form.current?.reset()
      setFile(null)
      await refreshMes()
    },
  })
  const invalid = !file ? '' : !file.size ? 'Tệp CSV rỗng.' :
    file.size > 1024 * 1024 ? 'Tệp vượt giới hạn 1 MiB.' : !/\.csv$/i.test(file.name) ? 'Chọn tệp có phần mở rộng .csv.' : ''
  const retrying = send.isError && uncertain(send.error)
  const allowed = stages.filter(stage => canRecordStage(profile, stage))

  return <details className="panel mes-expand">
    <summary>Nhập kết quả từ CSV</summary>
    <div className="form-stack">
      <p className="muted max-w-prose">Dùng tệp UTF-8, tối đa 1 MiB và 500 dòng dữ liệu. Một dòng lỗi sẽ hủy toàn bộ lượt nhập.
        Tải mẫu để xem thứ tự cột. Khi gửi lại, giữ nguyên UUID và nội dung từng dòng.</p>
      {allowed.length < stages.length && <p className="muted text-sm">Công đoạn có quyền nhập CSV · {allowed.map(stage => stageLabels[stage]).join(', ')}</p>}
      {order.status === 3 && <p className="muted text-sm">Lệnh đã hoàn tất. Có thể gửi lại tệp của các sự kiện đã ghi để đối chiếu.</p>}
      <div><Button variant="outline" disabled={sample.isPending} onClick={() => sample.mutate()}>
        <Download size={16} aria-hidden /> {sample.isPending ? 'Đang tải mẫu…' : 'Tải mẫu CSV'}
      </Button></div>
      <ErrorNotice error={sample.error} />
      <form ref={form} className="form-stack" aria-label="Nhập tệp CSV" onSubmit={event => {
        event.preventDefault()
        if (file && !invalid && !send.isPending && !disabled) send.mutate(file)
      }}>
        <label className="field"><span className="field-label">Tệp kết quả trạm</span>
          <input className="mes-file" type="file" accept=".csv,text/csv" required
            aria-invalid={Boolean(invalid)} aria-describedby={invalid ? 'mes-csv-error' : undefined}
            disabled={disabled || send.isPending || retrying} onChange={event => {
              setFile(event.target.files?.[0] ?? null)
              send.reset()
            }} />
        </label>
        {invalid && <p className="field-error" id="mes-csv-error" role="alert">{invalid}</p>}
        <ErrorNotice error={send.error} />
        {retrying && <p className="muted text-sm" role="status">Chưa xác nhận được lượt nhập. Gửi lại cùng tệp để đối chiếu theo UUID.</p>}
        {send.data && <div className="notice notice-good" role="status">
          Đã nhập {send.data.created} sự kiện mới · {send.data.duplicates} dòng đã có
        </div>}
        <div><Button type="submit" disabled={!file || Boolean(invalid) || send.isPending || disabled}>
          <FileUp size={16} aria-hidden /> {send.isPending ? 'Đang nhập…' : retrying ? 'Gửi lại tệp CSV' : 'Nhập tệp CSV'}
        </Button></div>
      </form>
    </div>
  </details>
}
