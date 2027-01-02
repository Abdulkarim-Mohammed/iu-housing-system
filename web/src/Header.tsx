import { useEffect, useRef, useState, type ReactNode } from 'react'
import { NavLink, useLocation, useNavigate } from 'react-router-dom'
import { L, useLoad, type Me, type Role } from './api'

const roleName: Record<Role, string> = { Student: 'طالب', Supervisor: 'مشرف سكن', Admin: 'مدير السكن', Technician: 'فني صيانة', Finance: 'موظف صندوق الطالب' }
type Panel = 'lang' | 'bell' | 'user'

const Icon = ({ d, box = '0 0 25 25' }: { d: string; box?: string }) => <svg viewBox={box} aria-hidden="true"><path d={d} /></svg>
const icons = {
  lang: <Icon d="M6.4 18.3C2.4 18.2 1.4 16 1.4 9.8 1.4 3 2.8 1.500 9.2 1.500c6 0 8.200.7 8.600 5.600M17.900 7c4.300 0 5.600 1.700 5.600 8.300 0 6.700-1.500 8.200-8 8.200-6.200 0-8.700-.8-9.100-5.200L17.900 7M4.300 6h8.200M8.300 4.300V6M10.300 6.100C9.500 8.900 7.700 11.300 5.100 12.900M6.400 7.900c.8 1.600 2 2.900 3.600 3.900M12.900 20.700l3-7.400 3.100 7.400M14 18.300h3.900" />,
  bell: <Icon box="0 0 24 25" d="M12 1.800c-4.600 0-7.400 3.200-7.600 7.400-.1 3-.6 4.600-2 6.400-1 1.400-.9 2.800.8 3.500 4.800 1.900 12.800 1.900 17.600 0 1.700-.7 1.800-2.100.8-3.500-1.400-1.800-1.900-3.400-2-6.400-.2-4.200-3-7.400-7.600-7.400zM8 20.700c.6 1.900 2 3 4 3s3.400-1.100 4-3" />,
  user: <Icon box="0 0 25 27" d="M18.100 7a5.900 5.900 0 1 1-11.800 0 5.900 5.900 0 0 1 11.800 0zM1.200 21.300c1.900-3 6.300-5.800 11-5.800s9.100 2.800 11 5.800c-1.200 2.700-3.700 4.200-5.900 4.200H7.100c-2.200 0-4.700-1.500-5.900-4.200z" />,
}

/** الشريط العلوي: شعار وقائمة وأدوات، وتحته عنوان النظام. قبل الدخول «السكن الطلابي»، وللطالب «السكن الجامعي»، ولغيره «إدارة السكن». */
export function Header({ me, links = [], onLogout }: { me?: Me; links?: [string, string][]; onLogout?: () => void }) {
  const title = !me ? 'السكن الطلابي' : me.role === 'Student' ? 'السكن الجامعي' : 'إدارة السكن'
  useEffect(() => { document.title = title }, [title])
  return <header className="top">
    <div className={'wrap' + (links.length <= 5 ? ' few' : '')}>
      <img src="/iu-logo-green.svg" alt="الجامعة الإسلامية بالمدينة المنورة" width="236" height="60" />
      {me && <><nav aria-label="القائمة الرئيسية">{links.map(([to, t]) => <NavLink key={to} to={to} end>{t}</NavLink>)}</nav><Tools me={me} onLogout={onLogout!} /></>}
    </div>
    <div className="band"><b>{title}</b>{me && <span>بوابة السكن الطلابي</span>}</div>
  </header>
}

function Tools({ me, onLogout }: { me: Me; onLogout: () => void }) {
  const [open, setOpen] = useState<Panel>()
  const box = useRef<HTMLDivElement>(null)
  const go = useNavigate()
  const { key } = useLocation()
  const { data: notices, error, reload } = useLoad<{ text: string; to: string }[]>('/notifications')

  // يتحدث العدد عند التنقل وبعد أي عملية ناجحة
  useEffect(() => { reload() }, [key, reload])
  useEffect(() => { addEventListener('housing:changed', reload); return () => removeEventListener('housing:changed', reload) }, [reload])
  useEffect(() => {
    if (!open) return
    const out = (e: PointerEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(undefined) }
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') { setOpen(undefined); box.current?.querySelector<HTMLElement>('[aria-expanded=true]')?.focus() } }
    addEventListener('pointerdown', out); addEventListener('keydown', esc)
    return () => { removeEventListener('pointerdown', out); removeEventListener('keydown', esc) }
  }, [open])

  const count = notices?.length ?? 0
  const button = (p: Panel, label: string, extra?: ReactNode) =>
    <button aria-label={label} title={label} aria-expanded={open === p} onClick={() => { if (p === 'bell') reload(); setOpen(open === p ? undefined : p) }}>{icons[p]}{extra}</button>
  const facts: [string, string | undefined][] = me.role === 'Student'
    ? [['الرقم الجامعي', me.studentNo], ['الحالة', me.academic && L[me.academic]], ['السكن', me.housing ?? 'لا يوجد سكن مسجل'], ['البريد', me.email]]
    : [['الدور', roleName[me.role]], ['الرقم الوظيفي', me.employeeNo], ['الوحدة', me.role === 'Admin' ? 'كل الوحدات' : me.unit], ['البريد', me.email]]

  return <div className="tools" ref={box}>
    {button('lang', 'اللغة')}
    {button('bell', count ? `الإشعارات: ${count}` : 'الإشعارات', count > 0 && <em aria-hidden="true">{count}</em>)}
    {button('user', 'الحساب')}
    <button className="out" aria-label="خروج" title="خروج" onClick={onLogout}><span>خروج</span>
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M10 5H6.500A2.500 2.500 0 0 0 4 7.500v9A2.500 2.500 0 0 0 6.500 19H10" strokeWidth="3" /><path className="solid" d="M9 9.300h5.500V5L22.500 12l-8 7v-4.300H9z" /></svg></button>
    {open && <div className="pop" role="region" aria-label={{ lang: 'اللغة', bell: 'الإشعارات', user: 'الحساب' }[open]}>
      {open === 'lang' && <><h2>اللغة</h2><p className="pair"><b>العربية</b><span>الحالية</span></p><p className="pair muted"><span lang="en">English</span><span>قريبا</span></p></>}
      {open === 'bell' && <><h2>الإشعارات</h2>{count ? notices!.map(n => <button key={n.text} onClick={() => { setOpen(undefined); go(n.to) }}>{n.text}</button>)
        : <p className="muted">{error ?? (notices ? 'لا توجد إشعارات.' : 'جار التحميل')}</p>}</>}
      {open === 'user' && <><h2>{me.fullName}</h2><dl>{facts.map(([t, v]) => v && <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl><small className="muted">بيانات وهمية للتجربة</small></>}
    </div>}
  </div>
}
