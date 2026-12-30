// هندسة مخطط الوحدة المعتمد (unit-design.html). الغرف مرتبة حسب موقعها (slot) وليس رقمها.
export const W = 1080, H = 820, PAD = 16
const R = 78, C = 122, D = 200, B = 124, N = 106, V = 40, G = 120, E = 180
// U عرض الغرفة الموحد، وباقي العناصر تأخذ ما يتبقى من كل صف
const U = (W - 2 * N) / 12, S = (W - 8 * U) / 2, MJ = H - B - E - 5 * U, K = H - 2 * D - 5 * U, OF = 60, EN = 2 * U - OF
type Side = 'north' | 'south' | 'east' | 'west'
export type Box = { x: number; y: number; w: number; h: number }
export const floors = ['الدور الأرضي', 'الدور الأول', 'الدور الثاني']
export const corridor: Box = { x: V, y: V, w: W - 2 * V, h: H - 2 * V }
export const yard: Box = { x: D + 8, y: D + 8, w: W - 2 * D - 16, h: H - 2 * D - 16 }

type Row = [Side, inner: boolean, start: number, end: number, count: number]
/** صفوف الغرف في كل دور */
const rows = (f: number): Row[] => {
  const top: Row[] = f ? [['north', false, N, W - N, 12], ['north', true, S, W - S, 8], ['south', false, N, W - N, 12]]
    : [['north', false, N, N + 4 * U, 4], ['north', false, W - N - 4 * U, W - N, 4], ['north', true, S, S + 3 * U, 3], ['north', true, S + 3 * U + U, W - S, 4],
      ['south', false, N, W / 2 - EN - OF, 4], ['south', false, W / 2 + EN + OF, W - N, 4]]
  return [...top, ['south', true, S, W / 2 - U, 3], ['south', true, W / 2 + U, W - S, 3],
    ['east', false, E + MJ, H - B, 5], ['east', true, D + K, H - D, 5], ['west', false, E + MJ, H - B, 5], ['west', true, D + K, H - D, 5]]
}

/** مواقع غرف الدور: تبدأ من عند المدخل وتلف مع الممر. العنصر الأول هو slot 1.
 * الغرف المتقابلة متساوية تقريبا في الترتيب، فلا تعدل الحساب إلا وتشغل design/make-unit-pdf.mjs الذي يقارنه بالمخطط المعتمد. */
export function slots(f: number): Box[] {
  const out: (Box & { t: number })[] = []
  for (const [side, inner, start, end, n] of rows(f)) for (let i = 0; i < n; i++) {
    const step = (end - start) / n, a = start + i * step, d = inner ? C : 0, far = side === 'south' || side === 'east'
    const b = side === 'north' || side === 'south' ? { x: a, y: far ? H - d - R : d, w: step, h: R } : { x: far ? W - d - R : d, y: a, w: R, h: step }
    const cx = b.x + b.w / 2, cy = b.y + b.h / 2
    const t = side === 'south' ? (cx < W / 2 ? W / 2 - cx : W / 2 + 2 * H + 2 * W - cx) : side === 'west' ? W / 2 + H - cy : side === 'north' ? W / 2 + H + cx : W / 2 + H + W + cy
    out.push({ ...b, t })
  }
  return out.sort((a, b) => a.t - b.t)
}

/** المرافق المحيطة بالغرف. ما له key يختاره المشرف ليرى بلاغاته، والمفاتيح نفسها في api/Housing.Api/Areas.cs */
export type Service = Box & { label: string; open?: boolean; key?: string }
export function services(f: number): Service[] {
  const L: Service[] = []
  const add = (label: string, x: number, y: number, w: number, h: number, key?: string, open = false) => L.push({ label, x, y, w, h, open, key: key && `${f}-${key}` })
  const both = (t: string, key: string, x: number, y: number, w: number, h: number) => { add(t, x, y, w, h, key + 'l'); add(t, W - x - w, y, w, h, key + 'r') }
  const four = (t: string, key: string, x: number, y: number, w: number, h: number) => { both(t, key + '-b', x, y, w, h); both(t, key + '-f', x, H - y - h, w, h) }
  four('حمامات', 'bath', -PAD, -PAD, R + PAD, R + PAD); four('مغسلة', 'laundry', C, C, S - C, R)
  both('درج', 'stairs-', -14, G, R + 14, E - G); both('مجلس', 'majlis-', 0, E, R, MJ); both('مطبخ', 'kitchen-', C, D, R, K)
  if (f) add('درج', W / 2 - U, H - D, 2 * U, R, 'stairs-m')
  else {
    add('درج', W / 2 - U + 34, H - D, 2 * U - 68, R, 'stairs-m'); add('مخرج', W / 2 - U, H - D, 34, R, undefined, true); add('مخرج', W / 2 + U - 34, H - D, 34, R, undefined, true); add('مخرج', S + 3 * U, C, U, R, undefined, true)
    add('كباين الكهرباء', N + 4 * U, 0, 4 * U, R); add('المدخل', W / 2 - EN, H - R, 2 * EN, R); add('مكتب المشرف', W / 2 - EN - OF, H - R, OF, R); add('مكتب المشرف', W / 2 + EN, H - R, OF, R)
  }
  return L
}
