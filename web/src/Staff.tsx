import { useState } from 'react'
import { L, call, day, sar, useLoad } from './api'
import { Dialog, Empty, State, Tag, useAct, useConfirm, type Field } from './ui'

type Share = { name: string; percent: number }
type UnitStats = { id: number; name: string; usable: number; roomsOut: number; occupied: number; reserved: number; vacant: number; movingOut: number; roomsEmpty: number; roomsHalf: number; roomsFull: number; renewalDue: number; renewed: number; graduating: number; ticketsPer100: number; openEmergency: number; openHigh: number; openNormal: number; repeated: number; topCategory?: string; majors: Share[]; nationalities: Share[] }
const pct = (a: number, b: number) => b ? Math.round(100 * a / b) : 0

const Bars = ({ items, max, unit = '' }: { items: { name: string; value: number; hot?: boolean }[]; max?: number; unit?: string }) => {
  const top = max ?? Math.max(1, ...items.map(i => i.value))
  return <div className="bars">{items.map(i => <div key={i.name}><span>{i.name}</span><span className="track"><i className={i.hot ? 'hot' : ''} style={{ width: `${100 * i.value / top}%` }} /></span><b>{i.value}{unit}</b></div>)}</div>
}

export function Dashboard() {
  const { data, error, reload } = useLoad<{ term?: { name: string; deadline: string }; units: UnitStats[] }>('/staff/overview')
  const [sel, setSel] = useState<number>()
  if (!data) return <State error={error} reload={reload} />
  const sum = (f: (u: UnitStats) => number) => data.units.reduce((s, u) => s + f(u), 0)
  const u = data.units.find(x => x.id === sel) ?? data.units[0]
  const avg = sum(x => x.ticketsPer100) / Math.max(1, data.units.length)
  return <><h1>المؤشرات</h1>{data.term && <p className="muted">{data.term.name}، آخر موعد للتجديد {day(data.term.deadline)}</p>}
    <div className="stats"><div><span>جددوا</span><b>{pct(sum(x => x.renewed), sum(x => x.renewalDue))}%</b><small>بقي {sum(x => x.renewalDue - x.renewed)} طالبا</small></div>
      <div><span>الإشغال</span><b>{pct(sum(x => x.occupied), sum(x => x.usable))}%</b><small>{sum(x => x.occupied)} من {sum(x => x.usable)} سريرا</small></div>
      <div><span>أسرّة شاغرة</span><b>{sum(x => x.vacant)}</b><small>{sum(x => x.reserved)} محجوز، {sum(x => x.movingOut)} بانتظار الإخلاء</small></div>
      <div><span>بلاغات طارئة مفتوحة</span><b>{sum(x => x.openEmergency)}</b><small>{sum(x => x.openHigh)} عالية، {sum(x => x.openNormal)} عادية</small></div></div>
    {data.units.length > 1 && <section className="card"><h2>بلاغات الصيانة لكل 100 ساكن، آخر 30 يوما</h2><Bars items={data.units.map(x => ({ name: x.name, value: x.ticketsPer100, hot: x.ticketsPer100 > avg * 1.4 }))} /><p className="muted">اللون الأحمر يعني معدلا أعلى من متوسط الوحدات بأكثر من 40%، ويستحق الفحص.</p></section>}
    {data.units.length > 1 && <div className="tabs" role="group" aria-label="الوحدة">{data.units.map(x => <button key={x.id} aria-pressed={x.id === u.id} onClick={() => setSel(x.id)}>{x.name}</button>)}</div>}
    <div className="grid two">
      <section className="card"><h2>{u.name}: الغرف والتجديد</h2><dl><dt>غرف مكتملة</dt><dd>{u.roomsFull}</dd><dt>غرف نصف مشغولة</dt><dd>{u.roomsHalf}</dd><dt>غرف فارغة</dt><dd>{u.roomsEmpty}</dd><dt>غرف خارج الخدمة</dt><dd>{u.roomsOut}</dd><dt>جددوا</dt><dd>{u.renewed} من {u.renewalDue}</dd><dt>متوقع تخرجهم هذا الترم</dt><dd>{u.graduating}</dd></dl></section>
      <section className="card"><h2>{u.name}: الصيانة</h2><dl><dt>المعدل لكل 100 ساكن</dt><dd>{u.ticketsPer100}</dd><dt>مفتوحة: طارئة، عالية، عادية</dt><dd>{u.openEmergency}، {u.openHigh}، {u.openNormal}</dd><dt>أعطال متكررة في نفس المكان</dt><dd>{u.repeated}</dd><dt>أكثر عطل هذا الشهر</dt><dd>{u.topCategory ? L[u.topCategory] : 'لا يوجد'}</dd></dl></section>
      <section className="card"><h2>{u.name}: التخصصات</h2><Bars items={u.majors.map(m => ({ name: m.name, value: m.percent }))} unit="%" /></section>
      <section className="card"><h2>{u.name}: الجنسيات</h2><Bars items={u.nationalities.map(m => ({ name: m.name, value: m.percent }))} unit="%" /></section>
    </div><p className="muted">الفئات الأقل من 5 طلاب مدمجة في «أخرى» حفاظا على الخصوصية.</p></>
}

type Found = { studentNo: string; fullName: string; major: string; status: string; housing?: { status: string; unit: string; room: string; bed: string }; hasDeposit: boolean }
export function Grants() {
  const beds = useLoad<{ id: number; label: string; unit: string; room: string; half: boolean }[]>('/admin/vacant-beds')
  const [no, setNo] = useState('')
  const found = useLoad<Found>(no ? `/admin/students/${encodeURIComponent(no)}` : null)
  const { act, busy } = useAct(() => { beds.reload(); found.reload() })
  const { confirm, dialog } = useConfirm(act)
  if (!beds.data) return <State error={beds.error} reload={beds.reload} />
  const s = found.data
  return <><h1>منح السكن</h1><p className="muted">السكن يُمنح من الإدارة فقط. الأسرّة الشاغرة الآن: {beds.data.length}</p>
    <form className="card find" onSubmit={e => { e.preventDefault(); const v = String(new FormData(e.currentTarget).get('no')).trim(); if (v === no) found.reload(); else setNo(v) }}>
      <label>الرقم الجامعي<input name="no" inputMode="numeric" required autoComplete="off" /></label><button className="primary">بحث</button></form>
    {no && !s && (found.error ? <p className="err" role="alert">{found.error}</p> : <Empty>جار البحث...</Empty>)}
    {s && <section className="card"><div className="row"><h2>{s.fullName}</h2><Tag v={s.status} /></div><p className="muted">{s.studentNo}، {s.major}</p>
      {s.housing ? <p>لديه سكن مسجل: {s.housing.unit}، غرفة {s.housing.room}، سرير {s.housing.bed} <Tag v={s.housing.status} /></p>
        : s.status !== 'Regular' ? <p className="err">السكن يُمنح للطلاب المنتظمين فقط.</p>
          : beds.data.length === 0 ? <p className="err">لا توجد أسرّة شاغرة.</p>
            : <form className="find" onSubmit={e => { e.preventDefault(); const bedId = Number(new FormData(e.currentTarget).get('bed')); const b = beds.data!.find(x => x.id === bedId)!; confirm({ title: 'منح السكن', submit: 'منح السكن', text: `${s.fullName} في ${b.unit}، غرفة ${b.room}، سرير ${b.label}. تصدر له فاتورة، ويصبح السرير محجوزا.`, run: () => call('/admin/grants', { studentNo: s.studentNo, bedId }), ok: 'مُنح السكن وصدرت الفاتورة' }) }}>
              <label>السرير (الغرف نصف المشغولة أولا)<select name="bed" required defaultValue=""><option value="" disabled>اختر</option>{beds.data.map(b => <option key={b.id} value={b.id}>{`${b.unit}، غرفة ${b.room}، سرير ${b.label}${b.half ? ' (نصف مشغولة)' : ''}`}</option>)}</select></label>
              <button className="primary" disabled={busy}>منح السكن</button></form>}
      {!s.housing && s.status === 'Regular' && <p className="muted">{s.hasDeposit ? 'له تأمين محفوظ، فتشمل الفاتورة رسوم الترم فقط.' : 'تشمل الفاتورة رسوم الترم والتأمين.'}</p>}</section>}{dialog}</>
}

type Row = { studentId: number; student: string; studentNo: string; unit: string; room: string; renewal?: { id: number; status: string; reason?: string; code?: string; invoice?: string } }
export function Renewals() {
  const { data, error, reload } = useLoad<Row[]>('/staff/renewals')
  const { act, busy } = useAct(reload)
  const { confirm, dialog } = useConfirm(act)
  const [filter, setFilter] = useState('none')
  const [q, setQ] = useState('')
  const [reject, setReject] = useState<Row>()
  if (!data) return <State error={error} reload={reload} />
  const key = (r: Row) => r.renewal?.status ?? 'none'
  const tabs: [string, string][] = [['none', 'لم يجددوا'], ['NeedsReview', 'تحتاج مراجعة'], ['AwaitingPayment', 'بانتظار السداد'], ['Approved', 'جددوا'], ['Rejected', 'مرفوضة']]
  const s = q.trim().toLowerCase()
  const list = data.filter(r => s ? [r.student, r.studentNo, r.room, r.renewal?.code ?? ''].some(x => x.toLowerCase().includes(s)) : key(r) === filter)
  return <><h1>التجديد</h1><label className="search">بحث بالاسم أو الرقم أو الغرفة أو رمز الإثبات<input type="search" value={q} onChange={e => setQ(e.target.value)} /></label>
    <div className="tabs" role="group" aria-label="حالة التجديد">{tabs.map(([k, t]) => <button key={k} aria-pressed={!s && filter === k} onClick={() => { setFilter(k); setQ('') }}>{t} ({data.filter(r => key(r) === k).length})</button>)}</div>
    {list.length === 0 ? <Empty>لا توجد نتائج.</Empty> : <div className="card tbl"><table><thead><tr><th>الطالب</th><th>السكن</th><th>الحالة</th><th></th></tr></thead><tbody>{list.map(r => <tr key={r.studentId}><td>{r.student}<br /><small className="muted">{r.studentNo}</small></td><td>{r.unit}، غرفة {r.room}</td>
      <td>{r.renewal ? <><Tag v={r.renewal.status} text={r.renewal.invoice === 'UnderReview' ? L.UnderReview : undefined} />{r.renewal.code && <small className="code"> {r.renewal.code}</small>}{r.renewal.reason && <small className="muted"> {r.renewal.reason}</small>}</> : <Tag v="" text="لم يجدد" />}</td>
      <td className="actions">{r.renewal?.status === 'NeedsReview' && <><button className="primary" disabled={busy} onClick={() => confirm({ title: 'قبول التجديد', submit: 'قبول التجديد', text: `تصدر فاتورة الترم لـ${r.student}. سبب المراجعة: ${r.renewal!.reason}.`, run: () => call(`/staff/renewals/${r.renewal!.id}/decision`, { approve: true }), ok: 'قُبل الطلب وصدرت الفاتورة' })}>قبول</button><button onClick={() => setReject(r)}>رفض</button></>}</td></tr>)}</tbody></table></div>}
    {dialog}
    {reject && <Dialog title={`رفض تجديد: ${reject.student}`} submit="رفض" danger onClose={() => setReject(undefined)} fields={[{ name: 'reason', label: 'السبب (يظهر للطالب)', type: 'textarea' }]} onSubmit={v => act(() => call(`/staff/renewals/${reject.renewal!.id}/decision`, { approve: false, reason: v.reason }), 'رُفض الطلب')} />}</>
}

export function Complaints() {
  const { data, error, reload } = useLoad<{ id: number; unit: string; student: string; type: string; body: string; adminOnly: boolean; status: string; reply?: string; createdAt: string }[]>('/staff/complaints')
  const { act } = useAct(reload)
  const [reply, setReply] = useState<number>()
  if (!data) return <State error={error} reload={reload} />
  return <><h1>الشكاوى</h1>{data.length === 0 && <Empty>لا توجد شكاوى.</Empty>}
    {data.map(c => <article className="card" key={c.id}><div className="row"><h2>{c.type}</h2><span>{c.adminOnly && <Tag v="High" text="للإدارة فقط" />} <Tag v={c.status} text={c.status === 'Answered' ? 'تم الرد' : 'مفتوحة'} /></span></div><p>{c.body}</p><p className="muted">{c.student}، {c.unit}، {day(c.createdAt)}</p>{c.reply && <p className="reply"><b>الرد:</b> {c.reply}</p>}<div className="actions"><button onClick={() => setReply(c.id)}>{c.reply ? 'تعديل الرد' : 'رد'}</button></div></article>)}
    {reply && <Dialog title="الرد على الشكوى" submit="إرسال الرد" onClose={() => setReply(undefined)} fields={[{ name: 'reply', label: 'الرد (يظهر للطالب)', type: 'textarea' }]} onSubmit={v => act(() => call(`/staff/complaints/${reply}/reply`, v), 'أُرسل الرد')} />}</>
}

export function Settings() {
  const term = useLoad<{ name: string; fee: number; deposit: number; deadline: string }>('/admin/term')
  const audit = useLoad<{ id: number; user: string; action: string; at: string }[]>('/admin/audit')
  const reload = () => { term.reload(); audit.reload() }
  const { act, busy } = useAct(reload)
  const { confirm, dialog } = useConfirm(act)
  const [dlg, setDlg] = useState<'edit' | 'new'>()
  if (!term.data || !audit.data) return <State error={term.error ?? audit.error} reload={reload} />
  const t = term.data
  const fields: Field[] = [{ name: 'name', label: 'اسم الترم', value: dlg === 'edit' ? t.name : '' }, { name: 'fee', label: 'رسوم الترم (ريال)', type: 'number', value: String(t.fee) }, { name: 'deposit', label: 'تأمين الطالب الجديد (ريال)', type: 'number', value: String(t.deposit) }, { name: 'deadline', label: 'آخر موعد للتجديد', type: 'date', value: dlg === 'edit' ? t.deadline : '' }]
  return <><h1>الإعدادات</h1>
    <section className="card"><h2>الترم الحالي</h2><dl><dt>الاسم</dt><dd>{t.name}</dd><dt>الرسوم</dt><dd>{sar(t.fee)}</dd><dt>التأمين</dt><dd>{sar(t.deposit)}</dd><dt>آخر موعد</dt><dd>{day(t.deadline)}</dd></dl><div className="actions"><button onClick={() => setDlg('edit')}>تعديل</button><button onClick={() => setDlg('new')}>فتح ترم جديد</button></div></section>
    <section className="card"><h2>الحالة الأكاديمية</h2><p>يقرأ النظام حالة الطلاب، ويحول الخريجين والمنسحبين ومن أجل الترم أو اعتذر عنه إلى «بانتظار الإخلاء».</p><button disabled={busy} onClick={() => confirm({ title: 'مزامنة الحالة الأكاديمية', submit: 'مزامنة', danger: true, text: 'يُسحب السكن من كل خريج أو منسحب أو مؤجل أو معتذر عن الترم، وتُلغى فاتورة تجديده غير المسددة. لا يمكن التراجع من النظام.', run: () => call('/admin/sync-academic', {}), ok: 'اكتملت المزامنة' })}>مزامنة الآن</button></section>
    <section className="card"><h2>سجل العمليات</h2>{audit.data.length === 0 ? <Empty>لا توجد عمليات بعد.</Empty> : <div className="tbl"><table><thead><tr><th>الوقت</th><th>المستخدم</th><th>العملية</th></tr></thead><tbody>{audit.data.map(a => <tr key={a.id}><td>{new Date(a.at).toLocaleString('ar-SA-u-ca-gregory-nu-latn', { dateStyle: 'short', timeStyle: 'short' })}</td><td>{a.user}</td><td>{a.action}</td></tr>)}</tbody></table></div>}</section>
    {dialog}
    {dlg && <Dialog title={dlg === 'edit' ? 'تعديل الترم' : 'فتح ترم جديد'} submit={dlg === 'edit' ? 'حفظ' : 'فتح الترم الجديد'} danger={dlg === 'new'} onClose={() => setDlg(undefined)} text={dlg === 'edit' ? 'الفواتير الصادرة لا تتغير.' : 'يُغلق الترم الحالي، ويُطلب التجديد من كل الساكنين.'} fields={fields} onSubmit={v => act(() => call('/admin/term', { name: v.name, fee: Number(v.fee), deposit: Number(v.deposit), deadline: v.deadline }, dlg === 'edit' ? 'PUT' : 'POST'), 'حُفظ الترم')} />}</>
}
