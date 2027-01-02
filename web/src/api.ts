import { useCallback, useEffect, useState } from 'react'

export class ApiError extends Error {
  status: number
  code?: string
  constructor(message: string, status: number, code?: string) {
    super(message); this.status = status; this.code = code
  }
}

export async function call<T = void>(url: string, body?: unknown, method = body === undefined ? 'GET' : 'POST'): Promise<T> {
  let r: Response
  try {
    r = await fetch('/api' + url, {
      method,
      headers: { 'X-Housing': '1', ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch { throw new ApiError('تعذر الاتصال بالخادم. تحقق من الشبكة وحاول مجددا.', 0) }
  if (!r.ok) {
    const e = await r.json().catch(() => null)
    throw new ApiError(e?.message ?? (r.status === 401 ? 'انتهت الجلسة. سجل الدخول من جديد.' : r.status === 403 ? 'لا تملك صلاحية لهذا الإجراء.' : r.status === 413 ? 'الملفات المرسلة أكبر من الحد المسموح.' : 'حدث خطأ غير متوقع.'), r.status, e?.code)
  }
  if (method !== 'GET' && !url.startsWith('/auth')) dispatchEvent(new Event('housing:changed'))
  return (r.status === 204 ? undefined : await r.json()) as T
}

export function useLoad<T>(url: string | null) {
  const [state, set] = useState<{ url: string | null; data?: T; error?: string }>({ url })
  const [tick, bump] = useState(0)
  useEffect(() => {
    if (!url) return
    let live = true
    call<T>(url).then(data => live && set({ url, data }), e => live && set({ url, error: e.message }))
    return () => { live = false }
  }, [url, tick])
  const reload = useCallback(() => bump(t => t + 1), [])
  return { data: state.url === url ? state.data : undefined, error: state.url === url ? state.error : undefined, reload }
}

export type Role = 'Student' | 'Supervisor' | 'Admin' | 'Technician' | 'Finance'
export type Me = { fullName: string; role: Role; studentNo?: string; unit?: string; hasHousing: boolean; housing?: string; academic?: string; employeeNo?: string; email: string }

export const L: Record<string, string> = {
  Regular: 'منتظم', Deferred: 'مؤجل أو معتذر', Graduated: 'متخرج', Withdrawn: 'منسحب',
  Reserved: 'محجوز', Active: 'ساكن', MovingOut: 'بانتظار الإخلاء',
  NeedsReview: 'قيد المراجعة', AwaitingPayment: 'بانتظار السداد', Approved: 'تم التجديد', Rejected: 'مرفوض',
  Unpaid: 'غير مسددة', UnderReview: 'السداد قيد المطابقة', Paid: 'مسددة',
  Emergency: 'طارئة', High: 'عالية', Normal: 'عادية',
  New: 'جديد', Assigned: 'مُسند', InProgress: 'قيد التنفيذ', WaitingPart: 'بانتظار قطعة', Done: 'منجز', Closed: 'مغلق',
  Electrical: 'كهرباء', WaterLeak: 'تسرب ماء', DoorLock: 'قفل الباب', AirConditioning: 'تكييف', WaterHeater: 'سخان', Plumbing: 'سباكة', Lighting: 'إضاءة', Furniture: 'أثاث', Painting: 'دهان', Other: 'أخرى',
}
export const categories = ['Electrical', 'WaterLeak', 'DoorLock', 'AirConditioning', 'WaterHeater', 'Plumbing', 'Lighting', 'Furniture', 'Painting', 'Other']
export const sar = (n: number) => `${n.toLocaleString('en-US')}\u00a0ريال`
export const day = (s?: string | null) => s ? new Date(s).toLocaleDateString('ar-SA-u-ca-gregory-nu-latn', { day: 'numeric', month: 'long', year: 'numeric' }) : 'غير محدد'
