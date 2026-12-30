import { useRef, useState } from 'react'

export type Upload = { name: string; data: string; preview?: string }
export type Attachment = { id: string; kind: string; contentType: string }
const MAX = 5 * 1024 * 1024

const asDataUrl = (b: Blob) => new Promise<string>((ok, no) => {
  const r = new FileReader()
  r.onload = () => ok(r.result as string); r.onerror = () => no(r.error); r.readAsDataURL(b)
})

/** يصغر الصورة ويعيد ترميزها، فيُحذف منها موقع التصوير وبيانات الجهاز قبل إرسالها. */
async function prepare(file: File): Promise<Upload> {
  if (file.type === 'application/pdf') {
    if (file.size > MAX) throw new Error('حجم الملف أكبر من 5 ميجابايت.')
    return { name: file.name, data: (await asDataUrl(file)).split(',')[1] }
  }
  let bmp: ImageBitmap
  try { bmp = await createImageBitmap(file, { imageOrientation: 'from-image' }) }
  catch { throw new Error(`تعذر قراءة «${file.name}». استخدم صورة JPG أو PNG.`) }
  const scale = Math.min(1, 1600 / Math.max(bmp.width, bmp.height))
  const c = document.createElement('canvas')
  c.width = Math.max(1, Math.round(bmp.width * scale)); c.height = Math.max(1, Math.round(bmp.height * scale))
  const g = c.getContext('2d')!
  g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height); g.drawImage(bmp, 0, 0, c.width, c.height); bmp.close()
  const blob = await new Promise<Blob | null>(ok => c.toBlob(ok, 'image/jpeg', 0.82))
  if (!blob) throw new Error('تعذر تجهيز الصورة.')
  const preview = await asDataUrl(blob)
  return { name: file.name, preview, data: preview.split(',')[1] }
}

export function PhotoInput({ label, hint, max, pdf, value, onChange }: { label: string; hint?: string; max: number; pdf?: boolean; value: Upload[]; onChange: (v: Upload[]) => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const add = async (files: File[]) => {
    setError(files.length > max - value.length ? `الحد الأقصى ${max}. أُضيفت الأولى فقط.` : ''); setBusy(true)
    const done = [...value]
    for (const f of files.slice(0, max - value.length)) try { done.push(await prepare(f)) } catch (e) { setError((e as Error).message) }
    onChange(done); setBusy(false)
    if (input.current) input.current.value = ''
  }
  return <div className="photos"><span>{label}</span>
    <div className="thumbs">{value.map((u, i) => <figure key={i}>{u.preview ? <img src={u.preview} alt={u.name} /> : <span className="pdf">PDF</span>}
      <button type="button" aria-label={`حذف ${u.name}`} onClick={() => onChange(value.filter((_, k) => k !== i))}>حذف</button></figure>)}
      {value.length < max && <label className="add">{busy ? 'جار التجهيز...' : value.length ? 'إضافة أخرى' : 'اختيار ملف أو التقاط صورة'}
        <input ref={input} type="file" accept={pdf ? 'image/*,application/pdf' : 'image/*'} multiple={max > 1} disabled={busy} onChange={e => add([...(e.target.files ?? [])])} /></label>}</div>
    {error && <small className="err" role="alert">{error}</small>}{hint && <small className="muted">{hint}</small>}</div>
}

export const Thumbs = ({ items, alt }: { items: Attachment[]; alt: string }) => items.length === 0 ? null :
  <div className="thumbs">{items.map(a => <a key={a.id} href={`/api/files/${a.id}`} target="_blank" rel="noopener" aria-label={`فتح ${alt}`}>
    {a.contentType === 'application/pdf' ? <span className="pdf">PDF</span> : <img src={`/api/files/${a.id}`} alt={alt} loading="lazy" />}</a>)}</div>
