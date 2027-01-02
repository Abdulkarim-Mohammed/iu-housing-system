import { useEffect, useMemo, useRef, useState, type CSSProperties } from 'react'
import { L, call, day, useLoad } from './api'
import { Dialog, State, Tag, useAct, useConfirm, type Field } from './ui'
import { H, PAD, W, corridor, floors, services, slots, yard, type Box } from './unitPlan'
import './unit.css'

type Stay = { id: number; status: string; student: string; studentNo: string; startedAt?: string; conditionIn?: string; card?: { number: string; status: string }; paid: boolean }
type Bed = { id: number; label: string; major?: string; nationality?: string; stay?: Stay }
type Room = { id: number; floor: number; slot?: number; number: string; outOfService: boolean; openTickets: number; beds: Bed[] }
type Area = { key: string; floor: number; name: string; tickets: { id: number; category: string; description: string; priority: string; status: string; createdAt: string; technician?: string }[] }
type History = { stays: { bed: string; student: string; studentNo: string; startedAt?: string; endedAt?: string; conditionOut?: string }[]; tickets: { id: number; category: string; status: string; createdAt: string }[] }

const states: Record<string, string> = { full: 'مشغولة', half: 'نصف مشغولة', free: 'شاغرة', out: 'خارج الخدمة' }
const stateOf = (r: Room) => r.outOfService ? 'out' : ['free', 'half', 'full'][r.beds.filter(b => b.stay).length]
/** حالات تحتاج متابعة من المشرف */
const todo: [string, string, (r: Room) => boolean][] = [
  ['Reserved', 'بانتظار التسليم', r => r.beds.some(b => b.stay?.status === 'Reserved')],
  ['MovingOut', 'بانتظار الإخلاء', r => r.beds.some(b => b.stay?.status === 'MovingOut')],
  ['unpaid', 'رسوم غير مسددة', r => unpaid(r)],
  ['fix', 'بلاغ صيانة مفتوح', r => r.openTickets > 0]]
const unpaid = (r: Room) => r.beds.some(b => b.stay && !b.stay.paid)
/** يصلح للتبديل: ساكن فعلي وبطاقته معه */
const canSwap = (s: Stay) => s.status === 'Active' && s.card?.status === 'Active'
type Moving = { room: Room; bed: Bed; stay: Stay }
const matches = (r: Room, k: string) => todo.find(t => t[0] === k)?.[2](r) ?? stateOf(r) === k
const at = (b: Box): CSSProperties => ({ left: `${(b.x + PAD) / (W + 2 * PAD) * 100}%`, top: `${(b.y + PAD) / (H + 2 * PAD) * 100}%`, width: `${b.w / (W + 2 * PAD) * 100}%`, height: `${b.h / (H + 2 * PAD) * 100}%` })
const plans = floors.map((_, f) => ({ slots: slots(f), services: services(f) }))

/** يبقي وميض التحميل ظاهرا نصف ثانية تقريبا حتى لو وصلت البيانات فورا. تغير key يبدأ المدة من جديد. */
function useHold(key: unknown) {
  const [done, setDone] = useState<{ key: unknown }>()
  useEffect(() => { const t = setTimeout(() => setDone({ key }), 450); return () => clearTimeout(t) }, [key])
  return !done || done.key !== key
}

const Loading = () => <div className="unit" role="status" aria-label="جار تحميل مخطط الوحدة">
  <div className="head"><i className="sk" style={{ width: 120, height: 38 }} /><i className="look sk" style={{ height: 44 }} /><i className="pdf-sk sk" /></div>
  <div className="body"><div className="plan off"><div className="scroll"><div className="map"><div className="slab" style={at(corridor)} />
    {plans[0].services.map((s, i) => !s.open && <div key={i} className="svc sk" style={at(s)} />)}
    <div className="rooms-on">{plans[0].slots.map((s, i) => <div key={i} className="room" style={at(s)}><span className="sk" /></div>)}</div></div></div>
    <div className="yard start sk" style={at(yard)} /></div>
  <div className="floors">{floors.map(f => <i key={f} className="sk" />)}</div></div></div>

export function Unit() {
  const units = useLoad<{ id: number; name: string }[]>('/staff/units')
  const [unit, setUnit] = useState<number>()
  const u = units.data?.find(x => x.id === unit) ?? units.data?.[0]
  const rooms = useLoad<Room[]>(u ? `/staff/units/${u.id}/rooms` : null)
  const areas = useLoad<Area[]>(u ? `/staff/units/${u.id}/areas` : null)
  const hold = useHold(unit)
  const error = units.error ?? rooms.error ?? areas.error
  if (error) return <State error={error} reload={() => { units.reload(); rooms.reload(); areas.reload() }} />
  return <div className="units">
    {units.data && units.data.length > 1 && <div className="tabs" role="group" aria-label="الوحدة">{units.data.map(x => <button key={x.id} aria-pressed={x.id === u?.id} onClick={() => setUnit(x.id)}>{x.name}</button>)}</div>}
    {hold || !u || !rooms.data || !areas.data ? <Loading /> : <Plan key={u.id} name={u.name} rooms={rooms.data} areas={areas.data} reload={rooms.reload} />}</div>
}

function Plan({ name, rooms, areas, reload }: { name: string; rooms: Room[]; areas: Area[]; reload: () => void }) {
  const [floor, setFloor] = useState<number>()
  const [filter, setFilter] = useState<string>()
  const [sel, setSel] = useState<number | string>()
  const [q, setQ] = useState('')
  const [moving, setMoving] = useState<Moving>()
  const plan = useRef<HTMLDivElement>(null)
  const panel = useRef<HTMLDivElement>(null)
  const scroller = useRef<HTMLDivElement>(null)
  const f = floor ?? 0
  const here = useMemo(() => rooms.filter(r => r.floor === f).sort((a, b) => a.number.localeCompare(b.number, 'en', { numeric: true })), [rooms, f])
  const room = here.find(r => r.id === sel)
  const area = areas.find(a => a.key === sel)
  // وحدة بتصميم مختلف عن المخطط المعتمد تُعرض كقائمة غرف
  const fits = here.length === plans[f].slots.length && here.every(r => r.slot && plans[f].slots[r.slot - 1])
  const button = (id?: number | string) => plan.current?.querySelector<HTMLElement>(`[data-room="${id}"]`)

  const close = () => { const b = button(sel); setSel(undefined); b?.focus({ preventScroll: true }) }
  const go = (n: number, id?: number) => { setFloor(n); setFilter(undefined); setSel(id); setQ('') }
  useEffect(() => {
    if (!sel) return
    panel.current?.scrollTo(0, 0); panel.current?.focus({ preventScroll: true })
    // على الجوال تغطي البيانات أسفل الشاشة، فنرفع الغرفة المختارة لتبقى ظاهرة
    const b = button(sel)?.getBoundingClientRect()
    if (b && matchMedia('(max-width:860px)').matches && (b.top < 0 || b.bottom > innerHeight * .26)) scrollBy({ top: b.top - innerHeight * .08 })
    // ونسحب الخريطة إليها إذا كانت في النصف المخفي، مثلا بعد البحث
    if (b && (b.left < 0 || b.right > innerWidth)) scroller.current?.scrollBy({ left: b.left + b.width / 2 - innerWidth / 2 })
  }, [sel])
  useEffect(() => {
    const key = (e: KeyboardEvent) => { if (e.key !== 'Escape' || document.querySelector('dialog[open]')) return; if (q) setQ(''); else if (sel) close(); else if (moving) setMoving(undefined) }
    addEventListener('keydown', key)
    return () => removeEventListener('keydown', key)
  })

  // على الجوال: بعد بدء النقل تظهر التعليمات وزر الإلغاء أعلى الشاشة
  useEffect(() => { if (moving && matchMedia('(max-width:860px)').matches) panel.current?.scrollIntoView() }, [moving])

  const find = q.trim()
  const hits = !find ? [] : rooms.flatMap(r => {
    if (r.number.startsWith(find)) return [{ r, t: r.beds.flatMap(b => b.stay ? [b.stay.student] : []).join('، ') || states[stateOf(r)] }]
    return r.beds.flatMap(b => b.stay && (b.stay.student.includes(find) || b.stay.studentNo.startsWith(find)) ? [{ r, t: `${b.stay.student}، ${b.stay.studentNo}` }] : [])
  }).slice(0, 6)
  const target = (r: Room) => !r.outOfService && r.id !== moving?.room.id && r.beds.some(b => !b.stay || canSwap(b.stay))
  const startMove = (m: Moving) => { setMoving(m); setSel(undefined); setFilter(undefined) }
  const toggle = (k: string) => setFilter(filter === k ? undefined : k)

  return <div className="unit">
    <div className="head"><h1>{name}</h1>
      <div className="look" role="search"><input type="search" value={q} onChange={e => setQ(e.target.value)} placeholder="أدخل رقم الغرفة / اسم الطالب / الرقم الجامعي" aria-label="ابحث برقم الغرفة أو اسم الطالب أو رقمه الجامعي" autoComplete="off" />
        {find && <div className="hits">{hits.map(({ r, t }, i) => <button key={i} onClick={() => go(r.floor, r.id)}>غرفة {r.number}، {floors[r.floor]}<small>{t}</small></button>)}{hits.length === 0 && <p>لا توجد نتيجة</p>}</div>}</div>
      <a className="pdf" href="/api/staff/unit-plan" download aria-label="تحميل مخطط الوحدة PDF"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 4v11m-5-5 5 5 5-5M5 20h14" /></svg><span>تحميل مخطط الوحدة</span> PDF</a></div>

    <div className="body"><div ref={plan} className={'plan' + (floor === undefined ? ' off' : '') + (fits ? '' : ' list')}>
      <div ref={scroller} className="scroll"><div className="map">
      <div className="slab" style={at(corridor)} />
      <div className="hole" style={at(yard)} aria-hidden="true"><span>اسحب لليسار لباقي الوحدة</span><span>اسحب لليمين للعودة</span><p>{floors[f]}<small>{moving ? 'اختر غرفة من المخطط.' : 'اضغط على أي مرفق لعرض بياناته.'}</small></p></div>
      <section className="areas" aria-label="المرافق">{plans[f].services.map((s, i) => {
        const a = areas.find(x => x.key === s.key)
        if (!a) return <div key={i} className={'svc' + (s.open ? ' open' : '')} style={at(s)}>{s.label}</div>
        const n = a.tickets.length
        return <button key={a.key} data-room={a.key} disabled={!!moving} style={at(s)} className={'svc' + (a.key === sel ? ' sel' : '') + (filter === 'fix' && !n ? ' dim' : '')} tabIndex={floor === undefined ? -1 : undefined} aria-hidden={floor === undefined || undefined}
          aria-label={`${a.name}، ${n ? 'بلاغ صيانة مفتوح' : 'لا توجد طلبات صيانة'}`} onClick={() => a.key === sel ? close() : setSel(a.key)}><span>{s.label}</span><span className="full-name">{a.name}</span>{n > 0 && <em className="dots"><s /></em>}</button>
      })}</section>
      <section className="rooms-on" aria-label="الغرف">{here.map(r => { const st = stateOf(r); return <button key={r.id} data-room={r.id} style={fits ? at(plans[f].slots[r.slot! - 1]) : undefined}
        className={`room ${st}${r.id === sel ? ' sel' : ''}${(moving ? !target(r) : filter && !matches(r, filter)) ? ' dim' : ''}`} tabIndex={floor === undefined ? -1 : undefined} aria-hidden={floor === undefined || undefined}
        aria-label={`غرفة ${r.number}، ${states[st]}${r.openTickets ? '، بلاغ صيانة مفتوح' : ''}${unpaid(r) ? '، رسوم غير مسددة' : ''}`} onClick={() => r.id === sel ? close() : setSel(r.id)}>
        <span><b>{r.number}</b>{st !== 'out' && <i>{r.beds.map(b => <u key={b.id} className={b.stay ? 'on' : ''} />)}</i>}</span>{(r.openTickets > 0 || unpaid(r)) && <em className="dots">{r.openTickets > 0 && <s />}{unpaid(r) && <s className="red" />}</em>}</button> })}</section>
      </div></div>
      <div ref={panel} tabIndex={-1} className={'yard ' + (room || area ? 'detail' : floor === undefined ? 'sum start' : 'sum')} style={at(yard)}>
        {floor === undefined ? <><h2>اختر الدور</h2><p>ثم اضغط على أي مرفق لعرض بياناته.</p></>
          : area ? <AreaDetail key={area.key} area={area} close={close} /> : room && moving ? <Pick key={room.id} moving={moving} room={room} back={close} done={() => { setMoving(undefined); reload(); go(room.floor, room.id) }} />
            : room ? <Detail key={room.id} room={room} reload={reload} close={close} move={startMove} />
            : moving ? <><h2>نقل {moving.stay.student}</h2><p>من غرفة {moving.room.number}، السرير {moving.bed.label}. اختر من المخطط غرفة فيها سرير شاغر، أو غرفة الطالب الذي سيبدل معه. تستطيع تغيير الدور أو البحث بالاسم.</p><div><button onClick={() => { setMoving(undefined); go(moving.room.floor, moving.room.id) }}>إلغاء النقل</button></div></>
            : <><h2>{floors[f]}</h2><p>{here.length} غرفة. اضغط حالة لإبراز غرفها.</p>
              <div className="sts">{Object.entries(states).map(([k, t]) => <button key={k} aria-pressed={filter === k} onClick={() => toggle(k)}><em className={k} /><b>{here.filter(r => stateOf(r) === k).length}</b>{t}</button>)}</div>
              <div className="todo">{todo.map(([k, t, is]) => { const n = here.filter(is).length + (k === 'fix' ? areas.filter(a => a.floor === f && a.tickets.length > 0).length : 0); return n > 0 && <button key={k} className={k} aria-pressed={filter === k} onClick={() => toggle(k)}>{t}: {n}</button> })}</div></>}
      </div>
    </div>
    <div className="floors" role="group" aria-label="اختيار الدور">{floors.map((t, i) => <button key={i} aria-pressed={floor === i} onClick={() => { go(i); if (matchMedia('(max-width:860px)').matches) plan.current?.scrollIntoView() }}><b>{t}</b>
      <span>الأسرّة الشاغرة: {rooms.filter(r => r.floor === i).flatMap(r => r.outOfService ? [] : r.beds).filter(b => !b.stay).length}</span></button>)}</div></div>
  </div>
}

const Mark = ({ ok, children }: { ok?: boolean; children: string }) => <span className={'mark' + (ok ? '' : ' bad')}>{children}</span>

function AreaDetail({ area, close }: { area: Area; close: () => void }) {
  const hold = useHold(area.key)
  return <>
    <div className="dt"><div><h2>{area.name}</h2><p>{floors[area.floor]}</p></div><button className="x" onClick={close}>إغلاق</button></div>
    {hold ? <div role="status" aria-label="جار تحميل طلبات الصيانة" className="lines">{[35, 70, 50].map((w, i) => <i key={i} className="sk" style={{ width: w + '%' }} />)}</div>
      : area.tickets.length === 0 ? <p className="none-yet">لا توجد طلبات صيانة.</p>
        : <ul className="reqs">{area.tickets.map(t => <li key={t.id}><div className="marks"><strong>{L[t.category]}</strong><Tag v={t.priority} /><Tag v={t.status} /></div><p>{t.description}</p><p className="muted">بلاغ {t.id}، {day(t.createdAt)}{t.technician && `، ${t.technician}`}</p></li>)}</ul>}
  </>
}

function Pick({ moving, room, back, done }: { moving: Moving; room: Room; back: () => void; done: () => void }) {
  const { act } = useAct(done)
  const [bed, setBed] = useState<Bed>()
  const from = `غرفة ${moving.room.number} (${moving.bed.label})`, other = bed?.stay
  return <>
    <div className="dt"><div><h2>غرفة {room.number}</h2><p>نقل {moving.stay.student} من غرفة {moving.room.number}</p></div><button className="x" onClick={back}>رجوع</button></div>
    {room.id === moving.room.id ? <p className="none-yet">هذه غرفته الحالية. اختر غرفة أخرى.</p> : room.outOfService ? <p className="none-yet">الغرفة خارج الخدمة. اختر غرفة أخرى.</p>
      : <div className="beds">{room.beds.map(b => <section key={b.id} className={b.stay ? '' : 'none'}><h3>السرير {b.label}</h3><strong>{b.stay?.student ?? 'شاغر'}</strong>{b.stay && <p>{b.stay.studentNo}</p>}
        {!b.stay ? <div className="actions"><button className="primary" onClick={() => setBed(b)}>نقل إلى هذا السرير</button></div>
          : canSwap(b.stay) ? <div className="actions"><button className="primary" onClick={() => setBed(b)}>تبديل معه</button></div>
            : <p>{b.stay.status === 'Reserved' ? 'محجوز لطالب لم يستلم بعد' : b.stay.status === 'MovingOut' ? 'بانتظار الإخلاء' : 'بطاقته مفقودة. أصدر له بديلة أولا'}</p>}</section>)}</div>}
    {bed && <Dialog title={other ? 'تأكيد التبديل' : 'تأكيد النقل'} submit={other ? 'تأكيد التبديل' : 'تأكيد النقل'} cancelText="رجوع" onClose={() => setBed(undefined)}
      text={<ul className="moves"><li><b>{moving.stay.student}</b>: من {from} إلى غرفة {room.number} ({bed.label})</li>{other && <li><b>{other.student}</b>: من غرفة {room.number} ({bed.label}) إلى {from}</li>}</ul>}
      fields={[{ name: 'here', label: `حالة غرفة ${moving.room.number} الآن` }, { name: 'there', label: `حالة غرفة ${room.number} الآن` },
        { name: 'cards', type: 'checkbox', required: true, label: other ? 'أعدت برمجة بطاقتي الطالبين على الغرفتين الجديدتين' : `أعدت برمجة بطاقته على غرفة ${room.number}` }]}
      onSubmit={v => act(() => call(`/staff/assignments/${moving.stay.id}/transfer`, { bedId: bed.id, withAssignmentId: other?.id ?? null, cardsReprogrammed: !!v.cards, conditionHere: v.here, conditionThere: v.there }), other ? 'تم التبديل' : 'تم النقل')} />}
  </>
}

function Detail({ room, reload, close, move }: { room: Room; reload: () => void; close: () => void; move: (m: Moving) => void }) {
  const hist = useLoad<History>(`/staff/rooms/${room.id}/history`)
  const hold = useHold(room.id)
  const { act, busy } = useAct(() => { reload(); hist.reload() })
  const { confirm, dialog } = useConfirm(act)
  const [dlg, setDlg] = useState<{ title: string; submit: string; text?: string; fields?: Field[]; danger?: boolean; run: (v: Record<string, string>) => Promise<unknown>; ok: string }>()
  const card: Field = { name: 'cardNumber', label: 'رقم البطاقة المبرمجة' }
  const cond: Field = { name: 'condition', label: 'حالة الغرفة والأثاث', type: 'textarea' }
  const st = stateOf(room)
  const list = (items: string[] | undefined, none: string) => !items ? <p>جار التحميل...</p> : items.length === 0 ? <p>{none}</p>
    : <>{items.slice(0, 2).map((x, i) => <p key={i}>{x}</p>)}{items.length > 2 && <details><summary>عرض الباقي ({items.length - 2})</summary>{items.slice(2).map((x, i) => <p key={i}>{x}</p>)}</details>}</>
  return <>
    <div className="dt"><div><h2>غرفة {room.number}</h2><p>{floors[room.floor]}</p></div><Mark ok={st !== 'out'}>{states[st]}</Mark><button className="x" onClick={close}>إغلاق</button></div>
    {hold || (!hist.data && !hist.error) ? <div role="status" aria-label="جار تحميل بيانات الغرفة">
      <div className="beds">{room.beds.map(b => <div key={b.id} className="lines">{[30, 80, 50, 65, 60].map((w, i) => <i key={i} className="sk" style={{ width: w + '%' }} />)}<i className="sk btn" /></div>)}</div>
      <div className="more">{room.beds.map(b => <div key={b.id} className="lines"><i className="sk" style={{ width: '40%' }} /><i className="sk" style={{ width: '70%' }} /></div>)}</div></div> : <>
    {room.outOfService ? <p className="none-yet">الغرفة كاملة خارج الخدمة، ولا يمكن تسكين أحد فيها.</p> : <div className="beds">{room.beds.map(b => { const s = b.stay, url = `/staff/assignments/${s?.id}`; return <section key={b.id} className={s ? '' : 'none'}><h3>السرير {b.label}</h3>
      {s ? <><strong>{s.student}</strong><p>{s.studentNo}</p><p>{[b.major, b.nationality].filter(Boolean).join('، ')}</p>
        {s.startedAt && <p>يسكن منذ {day(s.startedAt)}</p>}
        <div className="marks">{s.status === 'Reserved' ? <Mark ok>محجوز</Mark> : s.status === 'MovingOut' ? <Mark>بانتظار الإخلاء</Mark> : null}<Mark ok={s.paid}>{s.paid ? 'الرسوم مسددة' : 'الرسوم غير مسددة'}</Mark></div>
        <div className="actions">
          {s.status === 'Reserved' && <><button className="primary" disabled={!s.paid} title={s.paid ? undefined : 'بانتظار مطابقة السداد'} onClick={() => setDlg({ title: 'تسليم الغرفة', submit: 'تأكيد التسليم', text: 'برمج البطاقة على جهاز الأقفال أولا، ثم سجل رقمها.', fields: [card, cond], run: v => call(url + '/check-in', v), ok: 'سُلمت الغرفة' })}>تسليم الغرفة</button>
            {!s.paid && <button onClick={() => setDlg({ title: 'إلغاء الحجز', submit: 'إلغاء الحجز', danger: true, text: 'يصبح السرير شاغرا وتُلغى فاتورة الطالب.', run: () => call(url + '/cancel', {}), ok: 'أُلغي الحجز' })}>إلغاء الحجز</button>}</>}
          {s.status === 'MovingOut' && <button className="primary" onClick={() => setDlg({ title: 'إكمال الإخلاء', submit: 'تأكيد الإخلاء', text: `يصبح السرير شاغرا ويُنشأ طلب استرداد التأمين. حالة الغرفة عند الاستلام: ${s.conditionIn ?? 'غير مسجلة'}`, fields: [cond, ...(s.card?.status === 'Active' ? [{ name: 'returned', label: 'استلمت البطاقة وألغيت برمجتها', type: 'checkbox', required: true } as Field] : [])], run: v => call(url + '/check-out', { condition: v.condition, cardReturned: !!v.returned }), ok: 'اكتمل الإخلاء' })}>إكمال الإخلاء</button>}
          {s.status === 'Active' && <button disabled={!canSwap(s)} title={canSwap(s) ? undefined : 'أصدر بطاقة بديلة أولا'} onClick={() => move({ room, bed: b, stay: s })}>نقل أو تبديل</button>}
          {s.status !== 'Reserved' && <button onClick={() => setDlg({ title: 'إصدار بطاقة بديلة', submit: 'إصدار', text: 'ألغ البطاقة القديمة من جهاز الأقفال. التسجيل هنا وحده لا يوقفها عن فتح الباب.', fields: [card], run: v => call(url + '/replace-card', v), ok: 'صدرت البطاقة البديلة' })}>بطاقة بديلة</button>}
          {s.status !== 'Reserved' && s.card?.status === 'Active' && <button disabled={busy} onClick={() => confirm({ title: 'تسجيل فقد البطاقة', submit: 'تأكيد الفقد', danger: true, text: `بطاقة ${s.student}. بعد التأكيد يلزم إلغاؤها من جهاز الأقفال وإصدار بطاقة بديلة.`, run: () => call(url + '/card-lost', {}), ok: 'سُجل فقدان البطاقة' })}>فقد البطاقة</button>}
        </div></>
        : <><strong>شاغر</strong></>}
    </section> })}</div>}
    {room.beds.every(b => !b.stay) && <div className="actions service"><button disabled={busy} onClick={() => confirm({ title: room.outOfService ? `إعادة غرفة ${room.number} للخدمة` : `إخراج غرفة ${room.number} من الخدمة`, submit: room.outOfService ? 'إعادة للخدمة' : 'إخراج من الخدمة', danger: !room.outOfService, text: room.outOfService ? 'هل انتهى الإصلاح؟ بعد التأكيد يمكن تسكين الطلاب فيها.' : 'لن يُسكن أحد في هذه الغرفة حتى تعيدها للخدمة.', run: () => call(`/staff/rooms/${room.id}/service`, { outOfService: !room.outOfService }), ok: room.outOfService ? 'عادت الغرفة للخدمة' : 'أصبحت الغرفة خارج الخدمة' })}>{room.outOfService ? 'إعادة الغرفة للخدمة' : 'إخراج الغرفة من الخدمة'}</button></div>}
    <div className="more"><div><h3>بلاغات الصيانة</h3>{list(hist.data?.tickets.map(t => `${L[t.category]} (${L[t.status]})، ${day(t.createdAt)}`), hist.error ?? 'لا توجد بلاغات')}</div>
      <div><h3>الساكنون السابقون</h3>{list(hist.data?.stays.map(s => `${s.student}، السرير ${s.bed}، حتى ${day(s.endedAt)}. عند الخروج: ${s.conditionOut ?? 'غير مسجلة'}`), hist.error ?? 'لا يوجد سجل سابق')}</div></div></>}
    {dialog}
    {dlg && <Dialog {...dlg} onClose={() => setDlg(undefined)} onSubmit={v => act(() => dlg.run(v), dlg.ok)} />}
  </>
}
