import { useState } from 'react'
import { ApiError, L, call, categories, day, useLoad, type Role } from './api'
import { Dialog, Empty, State, Tag, useAct, useConfirm, type Field } from './ui'
import { Thumbs, type Attachment } from './photos'

type Ticket = { id: number; unit: string; room: string; sharedArea?: string; category: string; description: string; priority: string; status: string; note?: string; createdAt: string; technician?: string; files: Attachment[] }
type Ask = { t: Ticket; action: string; title: string; field: Field; photos?: boolean }

export function Tickets({ role }: { role: Role }) {
  const staff = role === 'Supervisor' || role === 'Admin'
  const { data, error, reload } = useLoad<Ticket[]>('/tickets')
  const techs = useLoad<{ id: number; fullName: string }[]>(staff ? '/technicians' : null)
  const places = useLoad<{ key: string; name: string }[]>(role === 'Student' ? '/tickets/places' : null)
  const { act, busy } = useAct(reload)
  const { confirm, dialog } = useConfirm(act)
  const [filter, setFilter] = useState('open')
  const [creating, setCreating] = useState(false)
  const [similar, setSimilar] = useState<object>()
  const [ask, setAsk] = useState<Ask>()
  if (!data) return <State error={error} reload={reload} />
  const list = data.filter(t => filter === 'all' || (filter === 'open' ? t.status !== 'Closed' : t.priority === 'Emergency' && t.status !== 'Closed'))
  const go = (t: Ticket, action: string, extra: object = {}) => act(() => call(`/tickets/${t.id}/action`, { action, ...extra }), 'تم تحديث البلاغ')
  const isOpen = (t: Ticket) => t.status !== 'Done' && t.status !== 'Closed'

  return <><div className="row"><h1>{role === 'Technician' ? 'بلاغاتي' : 'الصيانة'}</h1>{role === 'Student' && <button className="primary" onClick={() => setCreating(true)}>بلاغ جديد</button>}</div>
    <div className="tabs" role="group" aria-label="تصفية">{[['open', 'المفتوحة'], ['emergency', 'الطارئة'], ['all', 'الكل']].map(([k, t]) => <button key={k} aria-pressed={filter === k} onClick={() => setFilter(k)}>{t}</button>)}</div>
    {list.length === 0 && <Empty>لا توجد بلاغات هنا.</Empty>}
    <div className="grid wide">{list.map(t => <article className="card" key={t.id}>
      <div className="row"><h2>{L[t.category]}</h2><span><Tag v={t.priority} /> <Tag v={t.status} /></span></div>
      <p>{t.description}</p><Thumbs items={t.files.filter(f => f.kind === 'Report')} alt="صورة العطل" />
      {t.note && <p className="reply">{t.note}</p>}<Thumbs items={t.files.filter(f => f.kind === 'Completion')} alt="صورة الإنجاز" />
      <p className="muted">بلاغ {t.id}، {t.unit}، {t.sharedArea ?? `غرفة ${t.room}`}، {day(t.createdAt)}{t.technician && `، ${t.technician}`}</p>
      <div className="actions">
        {staff && isOpen(t) && <><button className={t.status === 'New' ? 'primary' : ''} onClick={() => setAsk({ t, action: 'assign', title: 'إسناد البلاغ', field: { name: 'technicianId', label: 'الفني', type: 'select', options: (techs.data ?? []).map(x => ({ value: String(x.id), label: x.fullName })) } })}>{t.technician ? 'تغيير الفني' : 'إسناد'}</button>
          <button onClick={() => setAsk({ t, action: 'priority', title: 'تغيير الأولوية', field: { name: 'priority', label: 'الأولوية', type: 'select', value: t.priority, options: ['Emergency', 'High', 'Normal'].map(p => ({ value: p, label: L[p] })) } })}>الأولوية</button></>}
        {role === 'Technician' && (t.status === 'Assigned' || t.status === 'WaitingPart') && <button className="primary" disabled={busy} onClick={() => go(t, 'start')}>بدء العمل</button>}
        {role === 'Technician' && t.status === 'InProgress' && <><button className="primary" onClick={() => setAsk({ t, action: 'done', title: 'إنجاز البلاغ', photos: true, field: { name: 'note', label: 'ما تم إنجازه', type: 'textarea' } })}>تم الإنجاز</button>
          <button onClick={() => setAsk({ t, action: 'wait', title: 'بانتظار قطعة', field: { name: 'note', label: 'سبب الانتظار', type: 'textarea' } })}>بانتظار قطعة</button></>}
        {role !== 'Technician' && t.status === 'Done' && <><button className="primary" disabled={busy} onClick={() => confirm({ title: 'تأكيد الإصلاح', submit: 'تم الإصلاح', text: 'يُغلق البلاغ نهائيا. إذا عادت المشكلة يلزم بلاغ جديد.', run: () => call(`/tickets/${t.id}/action`, { action: 'close' }), ok: 'أُغلق البلاغ' })}>تأكيد الإصلاح</button><button disabled={busy} onClick={() => go(t, 'reopen')}>المشكلة مستمرة</button></>}
      </div></article>)}</div>

    {dialog}
    {creating && <Dialog title="بلاغ صيانة جديد" submit="إرسال البلاغ" onClose={() => setCreating(false)} text="رقم غرفتك معروف للنظام."
      fields={[{ name: 'category', label: 'نوع العطل', type: 'select', options: categories.map(c => ({ value: c, label: L[c] })) }, { name: 'description', label: 'وصف المشكلة', type: 'textarea' }, { name: 'sharedArea', label: 'مكان العطل', type: 'select', value: 'room', options: [{ value: 'room', label: 'غرفتي' }, ...(places.data ?? []).map(p => ({ value: p.key, label: p.name }))], hint: 'الأمامي جهة المدخل، واليمين يمين الداخل منه.' }, { name: 'photos', label: 'صور العطل (اختياري)', type: 'photos', max: 3, hint: 'حتى 3 صور. يُحذف منها موقع التصوير تلقائيا.' }]}
      onSubmit={async (form, photos) => {
        const v = { ...form, sharedArea: form.sharedArea === 'room' ? null : form.sharedArea }
        let dup = false
        const ok = await act(() => call('/tickets', { ...v, photos, force: false }).catch(e => { if (e instanceof ApiError && e.code === 'similar') { dup = true; setSimilar({ ...v, photos }) } throw e }), 'أُرسل البلاغ')
        return ok || dup
      }} />}
    {similar && <Dialog title="يوجد بلاغ مشابه" submit="إرسال بلاغ إضافي" onClose={() => setSimilar(undefined)} text="يوجد بلاغ مفتوح لنفس العطل في نفس المكان. أرسل بلاغا جديدا فقط إذا كانت مشكلة مختلفة." onSubmit={() => act(() => call('/tickets', { ...similar, force: true }), 'أُرسل البلاغ')} />}
    {ask && <Dialog title={ask.title} submit="حفظ" fields={[ask.field, ...(ask.photos ? [{ name: 'photos', label: 'صور بعد الإصلاح (اختياري)', type: 'photos', max: 3 } as Field] : [])]} onClose={() => setAsk(undefined)} onSubmit={(v, photos) => go(ask.t, ask.action, { ...v, photos, ...(v.technicianId ? { technicianId: Number(v.technicianId) } : {}) })} />}
  </>
}
