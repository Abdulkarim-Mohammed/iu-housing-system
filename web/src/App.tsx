import { useState } from 'react'
import { NavLink, Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { call, useLoad, type Me, type Role } from './api'
import { State, ToastHost } from './ui'
import { StudentHome, StudentComplaints } from './Student'
import { Tickets } from './Tickets'
import { Dashboard, Grants, Renewals, Complaints, Settings } from './Staff'
import { Finance } from './Finance'
import { Unit } from './Unit'

const nav: Record<Role, [string, string][]> = {
  Student: [['/', 'سكني'], ['/tickets', 'الصيانة'], ['/complaints', 'الشكاوى']],
  Supervisor: [['/', 'الوحدة'], ['/stats', 'المؤشرات'], ['/renewals', 'التجديد'], ['/tickets', 'الصيانة'], ['/complaints', 'الشكاوى']],
  Admin: [['/', 'الوحدات'], ['/stats', 'المؤشرات'], ['/grants', 'منح السكن'], ['/renewals', 'التجديد'], ['/tickets', 'الصيانة'], ['/complaints', 'الشكاوى'], ['/finance', 'المالية'], ['/settings', 'الإعدادات']],
  Technician: [['/', 'بلاغاتي']],
  Finance: [['/', 'المالية']],
}

export default function App() {
  const { data: me, error, reload } = useLoad<Me>('/me')
  return <ToastHost>
    <div className="demo">نسخة تجريبية ببيانات وهمية. ليست خدمة رسمية من الجامعة.</div>
    {me ? <Shell me={me} reload={reload} /> : error ? <><header className="top"><div className="wrap"><Brand /></div></header><Login onDone={reload} /></> : <State reload={reload} />}
  </ToastHost>
}

const Brand = () => <div className="brand"><img src="/iu-logo-white.svg" alt="الجامعة الإسلامية بالمدينة المنورة" width="227" height="58" /><strong>إدارة السكن</strong></div>

function Shell({ me, reload }: { me: Me; reload: () => void }) {
  const go = useNavigate()
  const { key } = useLocation()
  const logout = async () => { await call('/auth/logout', {}).catch(() => {}); go('/'); reload() }
  const r = me.role
  return <>
    <header className={'top' + (nav[r].length <= 5 ? ' slim' : '')}><div className="wrap">
      <Brand />
      <nav aria-label="القائمة الرئيسية">{(r === 'Student' && !me.hasHousing ? nav[r].slice(0, 1) : nav[r]).map(([to, t]) => <NavLink key={to} to={to} end>{t}</NavLink>)}</nav>
      <div className="who"><span>{me.fullName}</span><button className="link" onClick={logout}>خروج</button></div>
    </div></header>
    <main className="wrap"><Routes>
      {r === 'Student' && <><Route path="/" element={<StudentHome />} /><Route path="/tickets" element={<Tickets role={r} />} /><Route path="/complaints" element={<StudentComplaints />} /></>}
      {(r === 'Supervisor' || r === 'Admin') && <>
        <Route path="/" element={<Unit key={key} />} /><Route path="/stats" element={<Dashboard />} /><Route path="/renewals" element={<Renewals />} />
        <Route path="/tickets" element={<Tickets role={r} />} /><Route path="/complaints" element={<Complaints />} /></>}
      {r === 'Admin' && <><Route path="/grants" element={<Grants />} /><Route path="/finance" element={<Finance admin />} /><Route path="/settings" element={<Settings />} /></>}
      {r === 'Technician' && <Route path="/" element={<Tickets role={r} />} />}
      {r === 'Finance' && <Route path="/" element={<Finance />} />}
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes></main>
  </>
}

function Login({ onDone }: { onDone: () => void }) {
  const { data, error, reload } = useLoad<{ username: string; fullName: string; role: Role; demoHint: string }[]>('/auth/demo-users')
  const go = useNavigate()
  const [fail, setFail] = useState('')
  const [busy, setBusy] = useState(false)
  const [opened, setOpened] = useState(false)
  if (!opened) return <main className="wrap login"><h1>الخدمات الإلكترونية</h1>
    <p className="muted">محاكاة لمربع الخدمة كما سيظهر في بوابة الجامعة.</p>
    <button className="card tile" onClick={() => setOpened(true)}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 4v17M20 4v17M4 9h16M4 18h16M7 9V7h4v2M7 18v-2h4v2" /></svg><b>إدارة السكن</b></button></main>
  if (!data) return <main className="wrap"><State error={error} reload={reload} /></main>
  const enter = async (username: string) => {
    setBusy(true)
    try { await call('/auth/demo-login', { username }); go('/'); onDone() } catch (e) { setFail((e as Error).message); setBusy(false) }
  }
  const group = (t: string, list: typeof data) => <section><h2>{t}</h2><div className="grid">{list.map(u =>
    <button key={u.username} className="card pick" disabled={busy} onClick={() => enter(u.username)}><b>{u.fullName}</b><span className="muted">{u.demoHint}</span></button>)}</div></section>
  return <main className="wrap login"><h1>الدخول بالحساب الجامعي</h1>
    <p className="muted">اختر حسابا تجريبيا. في النسخة النهائية تظهر هنا صفحة الدخول الموحد للجامعة.</p>
    {fail && <p className="err" role="alert">{fail}</p>}
    {group('الطلاب', data.filter(u => u.role === 'Student'))}{group('الإدارة والتشغيل', data.filter(u => u.role !== 'Student'))}</main>
}
