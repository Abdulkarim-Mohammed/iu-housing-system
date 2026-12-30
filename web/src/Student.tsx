import { useState } from 'react'
import { L, call, day, sar, useLoad } from './api'
import { Dialog, Empty, State, Tag, useAct } from './ui'

type Invoice = { id: number; term: string; rent: number; deposit: number; total: number; status: string; paidAt?: string; rejection?: string }
type Home = {
  academic?: { studentNo: string; major: string; status: string; graduatingThisTerm: boolean }
  housing?: { status: string; unit: string; floor: number; room: string; bed: string; startedAt?: string; card?: { number: string; status: string } }
  term?: { name: string; fee: number; deposit: number; deadline: string }
  renewal?: { status: string; reason?: string; code?: string; approvedAt?: string }
  invoices: Invoice[]
  refund?: { amount: number; status: string; transferReference?: string }; heldDeposit: number
}

export function StudentHome() {
  const { data: d, error, reload } = useLoad<Home>('/student/home')
  const { act } = useAct(reload)
  const [dlg, setDlg] = useState<'renew' | 'pay' | 'lost' | 'out'>()
  if (!d) return <State error={error} reload={reload} />
  const due = d.invoices.find(i => i.status === 'Unpaid')
  const h = d.housing
  const close = () => setDlg(undefined)
  const canRenew = h?.status === 'Active' && d.term && !d.renewal

  return <>
    <h1>سكني</h1>
    {!h && <section className="card no-housing"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 11l9-7 9 7M5.5 9.5V20h13V9.5M9.5 12l5 5M14.5 12l-5 5" /></svg><h2>لا يوجد سكن مسجل بسجلك الأكاديمي</h2><p>سيظهر السكن الجامعي هنا في حال تم تسجيله.</p><p className="muted">الرقم الجامعي: {d.academic?.studentNo ?? 'غير متوفر'}</p></section>}
    {h && <section className="card"><p className="ok-line">لديك سكن مسجل</p><div className="row"><h2>{h.unit}، غرفة {h.room}</h2><Tag v={h.status} /></div>
      <dl><dt>الدور</dt><dd>{['الأرضي', 'الأول', 'الثاني'][h.floor] ?? h.floor}</dd><dt>السرير</dt><dd>{h.bed}</dd><dt>بداية السكن</dt><dd>{day(h.startedAt)}</dd>
        <dt>بطاقة الباب</dt><dd>{h.card ? <>{h.card.number} <Tag v={h.card.status} text={h.card.status === 'Lost' ? 'مفقودة' : 'فعالة'} /></> : 'لم تُسلم بعد'}</dd></dl>
      <div className="actions">{h.card?.status === 'Active' && <button onClick={() => setDlg('lost')}>فقدت البطاقة</button>}{h.status === 'Active' && <button onClick={() => setDlg('out')}>طلب إخلاء</button>}</div></section>}

    {(h || due || d.invoices.some(i => i.status === 'UnderReview')) && <section className="card main-action">
      {due ? <><h2>فاتورة بانتظار السداد</h2>
        {due.rejection && <p className="err">رُفضت الدفعة السابقة: {due.rejection}</p>}
        <dl><dt>رسوم السكن، {due.term}</dt><dd>{sar(due.rent)}</dd>{due.deposit > 0 && <><dt>تأمين مسترد بعد التخرج</dt><dd>{sar(due.deposit)}</dd></>}<dt><b>الإجمالي</b></dt><dd><b>{sar(due.total)}</b></dd></dl>
        <button className="primary" onClick={() => setDlg('pay')}>تسجيل السداد</button></>
        : d.invoices.some(i => i.status === 'UnderReview') ? <><h2>السداد قيد المطابقة</h2><p>يراجع صندوق الطالب دفعتك مع كشف البنك. ستظهر النتيجة هنا.</p></>
          : canRenew ? <><h2>جدد سكنك: {d.term!.name}</h2><p>الرسوم {sar(d.term!.fee)}، وآخر موعد {day(d.term!.deadline)}.</p><button className="primary" onClick={() => setDlg('renew')}>بدء التجديد</button></>
            : d.renewal && h ? <><h2>{L[d.renewal.status]}</h2>
              {d.renewal.status === 'Approved' && <p>سكنك مؤكد: {d.term?.name}. رمز الإثبات: <b className="code">{d.renewal.code}</b></p>}
              {d.renewal.status === 'NeedsReview' && <p>طلبك عند المشرف. السبب: {d.renewal.reason}.</p>}
              {d.renewal.status === 'Rejected' && <p>السبب: {d.renewal.reason}. راجع إدارة السكن.</p>}</>
              : h?.status === 'Reserved' ? <><h2>غرفتك جاهزة للاستلام</h2><p>اكتمل السداد. راجع مشرف {h.unit} لاستلام بطاقة الباب.</p></>
                : h?.status === 'MovingOut' ? <><h2>بانتظار الإخلاء</h2><p>راجع المشرف لفحص الغرفة وإعادة بطاقة الباب. {d.heldDeposit > 0 && `تأمينك المحفوظ ${sar(d.heldDeposit)}.`}</p></>
                  : <><h2>لا توجد فترة تجديد مفتوحة</h2><p>سيظهر التجديد هنا عند فتح الترم.</p></>}
    </section>}

    {d.refund && <section className="card"><h2>استرداد التأمين</h2><p>{sar(d.refund.amount)}: {d.refund.status === 'Paid' ? `تم الصرف، مرجع التحويل ${d.refund.transferReference}` : d.refund.status === 'Due' ? 'معتمد وبانتظار التحويل' : 'بانتظار قرار إدارة السكن'}</p></section>}

    {d.invoices.length > 0 && <section className="card"><h2>الفواتير</h2>
      <div className="tbl"><table><thead><tr><th>الترم</th><th>الرسوم</th><th>التأمين</th><th>الحالة</th></tr></thead><tbody>
        {d.invoices.map(i => <tr key={i.id}><td>{i.term}</td><td>{sar(i.rent)}</td><td>{i.deposit ? sar(i.deposit) : 'لا يوجد'}</td><td><Tag v={i.status} /></td></tr>)}</tbody></table></div></section>}

    {dlg === 'renew' && <Dialog title={`تجديد السكن: ${d.term!.name}`} submit="تأكيد التجديد" onClose={close}
      text={<dl><dt>السكن</dt><dd>{h!.unit}، غرفة {h!.room}</dd><dt>الحالة الأكاديمية</dt><dd>{L[d.academic?.status ?? ''] ?? 'غير متوفرة'}</dd><dt>الرسوم</dt><dd>{sar(d.term!.fee)}</dd></dl>}
      fields={[{ name: 'ok', label: 'قرأت لائحة السكن وأوافق عليها', type: 'checkbox', required: true }]}
      onSubmit={() => act(() => call('/student/renewal', { acceptRules: true }), 'سُجل طلب التجديد')} />}
    {dlg === 'pay' && due && <Dialog title="تسجيل السداد" submit="إرسال للمطابقة" onClose={close} text={`حوّل ${sar(due.total)} إلى حساب صندوق الطالب، ثم أدخل بيانات العملية. هذه نسخة تجريبية فلا تحول أي مبلغ.`}
      fields={[{ name: 'bankReference', label: 'رقم العملية البنكية', hint: 'لأغراض التجربة اكتب أي رقم من 4 خانات أو أكثر' }, { name: 'amount', label: 'المبلغ', type: 'number', value: String(due.total) }, { name: 'receipt', label: 'إيصال التحويل', type: 'photos', required: true, pdf: true, hint: 'صورة أو PDF حتى 5 ميجابايت. لا يفتحه إلا أنت وصندوق الطالب وإدارة السكن.' }]}
      onSubmit={(v, files) => act(() => call(`/student/invoices/${due.id}/payment`, { bankReference: v.bankReference, amount: Number(v.amount), receipt: files[0] }), 'أُرسلت الدفعة للمطابقة')} />}
    {dlg === 'lost' && <Dialog title="الإبلاغ عن فقدان البطاقة" submit="تأكيد الفقدان" danger onClose={close} text="يصل تنبيه للمشرف لإلغاء البطاقة وإصدار بديلة. راجعه في أقرب وقت لأن البطاقة قد تفتح الباب حتى تُلغى." onSubmit={() => act(() => call('/student/card-lost', {}), 'سُجل الفقدان')} />}
    {dlg === 'out' && <Dialog title="طلب إخلاء السكن" submit="تأكيد الإخلاء" danger onClose={close} text="بعد التأكيد يفحص المشرف الغرفة ويستلم البطاقة. لا يمكنك التراجع من حسابك." onSubmit={() => act(() => call('/student/move-out', {}), 'سُجل طلب الإخلاء')} />}
  </>
}

export function StudentComplaints() {
  const { data, error, reload } = useLoad<{ id: number; type: string; body: string; adminOnly: boolean; status: string; reply?: string; createdAt: string }[]>('/student/complaints')
  const { act } = useAct(reload)
  const [open, setOpen] = useState(false)
  if (!data) return <State error={error} reload={reload} />
  return <><div className="row"><h1>الشكاوى</h1><button className="primary" onClick={() => setOpen(true)}>شكوى جديدة</button></div>
    {data.length === 0 && <Empty>لم تقدم أي شكوى.</Empty>}
    {data.map(c => <article className="card" key={c.id}><div className="row"><h2>{c.type}</h2><Tag v={c.status} text={c.status === 'Answered' ? 'تم الرد' : 'مفتوحة'} /></div><p>{c.body}</p>
      <p className="muted">{day(c.createdAt)}، {c.adminOnly ? 'تراها إدارة السكن فقط' : 'يراها مشرف الوحدة وإدارة السكن'}</p>{c.reply && <p className="reply"><b>الرد:</b> {c.reply}</p>}</article>)}
    {open && <Dialog title="شكوى جديدة" submit="إرسال" onClose={() => setOpen(false)}
      fields={[{ name: 'type', label: 'النوع', type: 'select', options: ['إزعاج', 'نظافة', 'مشكلة مع زميل الغرفة', 'معاملة', 'أخرى'].map(x => ({ value: x, label: x })) }, { name: 'body', label: 'التفاصيل', type: 'textarea' },
        { name: 'againstSupervisor', label: 'الشكوى ضد المشرف (لن تظهر له)', type: 'checkbox' }, { name: 'confidential', label: 'سرية: تراها إدارة السكن فقط', type: 'checkbox' }]}
      onSubmit={v => act(() => call('/student/complaints', { type: v.type, body: v.body, confidential: !!v.confidential, againstSupervisor: !!v.againstSupervisor }), 'أُرسلت الشكوى')} />}</>
}
