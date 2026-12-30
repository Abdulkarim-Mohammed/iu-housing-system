import { createContext, useContext, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { L } from './api'
import { PhotoInput, type Upload } from './photos'

const Toast = createContext<(m: string, bad?: boolean) => void>(() => {})
export function ToastHost({ children }: { children: ReactNode }) {
  const [t, set] = useState<{ m: string; bad?: boolean; k: number }>()
  useEffect(() => { if (!t) return; const h = setTimeout(() => set(undefined), 5000); return () => clearTimeout(h) }, [t])
  return <Toast.Provider value={(m, bad) => set({ m, bad, k: Date.now() })}>{children}
    <div aria-live="polite">{t && <div key={t.k} className={'toast' + (t.bad ? ' bad' : '')}>{t.m}</div>}</div></Toast.Provider>
}

/** ينفذ إجراء ويعرض نتيجته، ويمنع الضغط المزدوج. */
export function useAct(reload: () => void) {
  const toast = useContext(Toast)
  const [busy, setBusy] = useState(false)
  const act = async (f: () => Promise<unknown>, ok: string) => {
    if (busy) return false
    setBusy(true)
    try { await f(); toast(ok); reload(); return true }
    catch (e) { toast((e as Error).message, true); return false }
    finally { setBusy(false) }
  }
  return { act, busy }
}

const tones: Record<string, string> = {
  Active: 'ok', Approved: 'ok', Paid: 'ok', Done: 'ok', Regular: 'ok', Answered: 'ok',
  Emergency: 'bad', Rejected: 'bad', Unpaid: 'bad', Lost: 'bad',
  High: 'warn', NeedsReview: 'warn', AwaitingPayment: 'warn', UnderReview: 'warn', MovingOut: 'warn', WaitingPart: 'warn', Reserved: 'info', InProgress: 'info', Assigned: 'info',
}
export const Tag = ({ v, text }: { v: string; text?: string }) => <span className={'tag ' + (tones[v] ?? '')}>{text ?? L[v] ?? v}</span>

export function State({ error, reload }: { error?: string; reload: () => void }) {
  return error ? <div className="card"><p>{error}</p><button onClick={reload}>إعادة المحاولة</button></div> : <p className="muted pad" role="status">جار التحميل...</p>
}
export const Empty = ({ children }: { children: ReactNode }) => <p className="muted pad">{children}</p>

export type Field = { name: string; label: string; type?: 'text' | 'textarea' | 'number' | 'date' | 'select' | 'checkbox' | 'photos'; options?: { value: string; label: string }[]; value?: string; required?: boolean; hint?: string; max?: number; pdf?: boolean }

export function Dialog({ title, text, fields = [], submit, cancelText = 'إلغاء', danger, onSubmit, onClose }: {
  cancelText?: string; title: string; text?: ReactNode; fields?: Field[]; submit: string; danger?: boolean
  onSubmit: (v: Record<string, string>, files: string[]) => Promise<boolean>; onClose: () => void
}) {
  const ref = useRef<HTMLDialogElement>(null)
  const [busy, setBusy] = useState(false)
  const [files, setFiles] = useState<Upload[]>([])
  const [missing, setMissing] = useState(false)
  const cancel = useRef<HTMLButtonElement>(null)
  // رسالة تأكيد بلا حقول: التركيز على الإلغاء، حتى لا تُنفذ العملية بضغطة Enter زائدة
  useEffect(() => { ref.current?.showModal(); if (fields.length === 0) cancel.current?.focus() }, []) // oxlint-disable-line react-hooks/exhaustive-deps
  const send = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault()
    if (busy) return
    if (files.length === 0 && fields.some(f => f.type === 'photos' && f.required)) { setMissing(true); return }
    setBusy(true)
    const v = Object.fromEntries([...new FormData(e.currentTarget)].map(([k, x]) => [k, String(x)]))
    if (await onSubmit(v, files.map(f => f.data))) onClose(); else setBusy(false)
  }
  return <dialog ref={ref} onClose={onClose} aria-label={title}>
    <form onSubmit={send}>
      <h2>{title}</h2>
      {text && <div className="muted">{text}</div>}
      {fields.map(f => f.type === 'photos'
        ? <PhotoInput key={f.name} label={f.label} hint={f.hint} max={f.max ?? 1} pdf={f.pdf} value={files} onChange={x => { setFiles(x); setMissing(false) }} />
        : f.type === 'checkbox'
        ? <label key={f.name} className="check"><input type="checkbox" name={f.name} value="1" required={f.required} />{f.label}</label>
        : <label key={f.name}>{f.label}
          {f.type === 'textarea' ? <textarea name={f.name} rows={4} defaultValue={f.value} required={f.required !== false} />
            : f.type === 'select' ? <select name={f.name} defaultValue={f.value ?? ''} required><option value="" disabled>اختر</option>{f.options!.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}</select>
              : <input name={f.name} type={f.type ?? 'text'} defaultValue={f.value} required={f.required !== false} step="any" autoComplete="off" />}
          {f.hint && <small className="muted">{f.hint}</small>}</label>)}
      {missing && <p className="err" role="alert">أرفق الملف المطلوب أولا.</p>}
      <div className="actions"><button className={danger ? 'danger' : 'primary'} disabled={busy}>{submit}</button><button type="button" ref={cancel} onClick={onClose}>{cancelText}</button></div>
    </form>
  </dialog>
}

type Confirm = { title: string; text: ReactNode; submit: string; danger?: boolean; run: () => Promise<unknown>; ok: string }
/** رسالة تأكيد قبل العمليات المؤثرة. زر التنفيذ هو الملون: أخضر للعادي وأحمر لما يصعب التراجع عنه أو يوقف خدمة. */
export function useConfirm(act: (f: () => Promise<unknown>, ok: string) => Promise<boolean>) {
  const [c, confirm] = useState<Confirm>()
  return { confirm, dialog: c && <Dialog title={c.title} text={c.text} submit={c.submit} danger={c.danger} cancelText="رجوع" onClose={() => confirm(undefined)} onSubmit={() => act(c.run, c.ok)} /> }
}
