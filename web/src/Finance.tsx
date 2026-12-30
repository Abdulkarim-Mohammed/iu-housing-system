import { useState } from 'react'
import { call, day, sar, useLoad } from './api'
import { Dialog, Empty, State, Tag, useAct, useConfirm } from './ui'
import { Thumbs, type Attachment } from './photos'

type Pay = { id: number; student: string; studentNo: string; bankReference: string; amount: number; rent: number; deposit: number; total: number; submittedAt: string; files: Attachment[] }
type Refund = { id: number; student: string; studentNo: string; amount: number; status: string; transferReference?: string; createdAt: string; condition?: string }

export function Finance({ admin = false }: { admin?: boolean }) {
  const s = useLoad<{ term?: string; expected: number; collected: number; depositsHeld: number; refundsDue: number }>('/finance/summary')
  const p = useLoad<Pay[]>('/finance/payments')
  const r = useLoad<Refund[]>('/finance/refunds')
  const reload = () => { s.reload(); p.reload(); r.reload() }
  const { act, busy } = useAct(reload)
  const { confirm, dialog } = useConfirm(act)
  const [reject, setReject] = useState<Pay>()
  const [refund, setRefund] = useState<Refund>()
  if (!s.data || !p.data || !r.data) return <State error={s.error ?? p.error ?? r.error} reload={reload} />
  return <><h1>المالية</h1>
    <div className="stats"><div><span>المحصل من رسوم الترم</span><b>{sar(s.data.collected)}</b><small>من المتوقع {sar(s.data.expected)}</small></div><div><span>التأمين المحفوظ</span><b>{sar(s.data.depositsHeld)}</b><small>مستحق للطلاب وليس إيرادا</small></div><div><span>تأمين بانتظار الصرف</span><b>{sar(s.data.refundsDue)}</b></div></div>
    <section className="card"><h2>دفعات بانتظار المطابقة</h2><p className="muted">تأكد من وجود رقم العملية والمبلغ في كشف البنك قبل المطابقة. صورة الإيصال وحدها لا تكفي لأنها قابلة للتعديل.</p>
      {p.data.length === 0 ? <Empty>لا توجد دفعات جديدة.</Empty> : <div className="tbl"><table><thead><tr><th>الطالب</th><th>رقم العملية</th><th>المدفوع</th><th>الفاتورة</th><th>الإيصال</th><th>التاريخ</th><th></th></tr></thead><tbody>
        {p.data.map(x => <tr key={x.id}><td>{x.student}<br /><small className="muted">{x.studentNo}</small></td><td className="code">{x.bankReference}</td><td className={x.amount !== x.total ? 'err' : ''}>{sar(x.amount)}</td><td>{sar(x.total)}{x.deposit > 0 && <><br /><small className="muted">منها تأمين {sar(x.deposit)}</small></>}</td><td>{x.files.length ? <Thumbs items={x.files} alt={`إيصال ${x.student}`} /> : 'لا يوجد'}</td><td>{day(x.submittedAt)}</td>
          <td className="actions"><button className="primary" disabled={busy || x.amount !== x.total} title={x.amount !== x.total ? 'المبلغ لا يساوي الفاتورة' : undefined} onClick={() => confirm({ title: 'مطابقة الدفعة', submit: 'تأكيد المطابقة', text: `${sar(x.amount)} من ${x.student}، رقم العملية ${x.bankReference}. تصبح الفاتورة مسددة، ولا يمكن التراجع.`, run: () => call(`/finance/payments/${x.id}/match`, {}), ok: 'تمت المطابقة' })}>مطابقة</button><button onClick={() => setReject(x)}>رفض</button></td></tr>)}</tbody></table></div>}</section>
    <section className="card"><h2>استرداد التأمين</h2>{r.data.length === 0 ? <Empty>لا توجد طلبات استرداد. تظهر هنا بعد إخلاء الطالب.</Empty> : <div className="tbl"><table><thead><tr><th>الطالب</th><th>المبلغ</th><th>حالة الغرفة عند الخروج</th><th>الحالة</th><th></th></tr></thead><tbody>
      {r.data.map(x => <tr key={x.id}><td>{x.student}<br /><small className="muted">{x.studentNo}</small></td><td>{sar(x.amount)}</td><td>{x.condition}</td><td><Tag v={x.status === 'Paid' ? 'Paid' : 'NeedsReview'} text={x.status === 'Paid' ? 'تم الصرف' : x.status === 'Due' ? 'مستحق' : 'بانتظار الإدارة'} />{x.transferReference && <small className="muted"> {x.transferReference}</small>}</td>
        <td className="actions">{x.status === 'Due' && <button className="primary" onClick={() => setRefund(x)}>تسجيل الصرف</button>}{x.status === 'OnHold' && admin && <button disabled={busy} onClick={() => confirm({ title: 'اعتماد استرداد التأمين', submit: 'اعتماد', text: `يصبح ${sar(x.amount)} مستحقا لـ${x.student}، ويظهر للصندوق لصرفه.`, run: () => call(`/admin/refunds/${x.id}/release`, {}), ok: 'اعتُمد الاسترداد' })}>اعتماد الاسترداد</button>}</td></tr>)}</tbody></table></div>}</section>
    {dialog}
    {reject && <Dialog title="رفض الدفعة" submit="رفض" danger onClose={() => setReject(undefined)} text="يظهر السبب للطالب ويستطيع التسجيل من جديد." fields={[{ name: 'reason', label: 'السبب', type: 'textarea' }]} onSubmit={v => act(() => call(`/finance/payments/${reject.id}/reject`, v), 'رُفضت الدفعة')} />}
    {refund && <Dialog title="تسجيل صرف التأمين" submit="تأكيد الصرف" onClose={() => setRefund(undefined)} text={`حوّل ${sar(refund.amount)} للطالب من نظام البنك، ثم سجل المرجع هنا. النظام لا ينفذ التحويل.`} fields={[{ name: 'transferReference', label: 'مرجع التحويل' }]} onSubmit={v => act(() => call(`/finance/refunds/${refund.id}/paid`, v), 'سُجل الصرف')} />}
  </>
}
