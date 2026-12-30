// يولد مرجع الوحدة PDF من المخطط المعتمد unit-design.html. التشغيل من مجلد المشروع: node design/make-unit-pdf.mjs
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { execFileSync } from 'node:child_process'; import { pathToFileURL } from 'node:url'
const src = fs.readFileSync('unit-design.html', 'utf8'), fonts = src.match(/@font-face[\s\S]*?(?=:root)/)[0]
const css = src.match(/svg text\{[\s\S]*?(?=\.room:hover)/)[0], js = src.slice(src.indexOf('const FLOORS'), src.indexOf('function draw()'))
// رقم الغرفة في الملف يجب أن يكون في نفس مكانه على صفحة الوحدة
const { slots } = await import(pathToFileURL(path.resolve('web/src/unitPlan.ts')).href)
new Function(js + ';return ROOMS')().forEach((rooms, f) => { const s = slots(f); if (s.length !== rooms.length) throw Error('عدد الغرف مختلف في الدور ' + f)
  for (const r of rooms) { const b = s[+r.no.slice(1) - 1]; if (Math.abs(b.x - r.x) > .5 || Math.abs(b.y - r.y) > .5) throw Error('موقع الغرفة ' + r.no + ' يختلف عن web/src/unitPlan.ts') } })
const html = `<!DOCTYPE html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><title>مخطط الوحدة</title><style>${fonts}
:root{--ink:#17191b;--wall:#d3d6d8}@page{size:A4 landscape;margin:0}*{box-sizing:border-box}body{margin:0;font:10pt/1.5 Plex;color:#17191b;-webkit-print-color-adjust:exact}
.pg{width:297mm;height:209.5mm;padding:8mm 9mm;display:grid;grid-template-columns:55mm 1fr;grid-template-rows:auto 1fr;gap:3mm 5mm;break-after:page;overflow:hidden}.pg:last-child{break-after:auto}
header{grid-column:1/-1;display:flex;align-items:baseline;gap:5mm;border-bottom:.5mm solid #17191b;padding-bottom:2mm}h1{font-size:17pt;margin:0;line-height:1.3}header p{margin:0;color:#4b5156}header p:last-child{margin-inline-start:auto}
svg{width:100%;height:100%;direction:ltr}h2{font-size:11pt;margin:0 0 1mm}table{width:100%;border-collapse:collapse}td{padding:.7mm 0;border-bottom:.2mm solid #b9bec2}td:last-child{text-align:left;font-weight:600}
${css}</style></head><body><script>${js}
FLOORS.forEach((n,f)=>{ const R=ROOMS[f]
  const items=[['غرف',R.length],['أسرّة',R.length*2],['حمامات',4],['مغاسل ملابس',4],['مطابخ',2],['مجالس',2],['درج',3],...(f?[]:[['مكاتب المشرف',2],['مخارج إلى الساحة',3],['كباين الكهرباء',1]])]
  document.body.insertAdjacentHTML('beforeend','<section class="pg"><header><h1>مخطط الوحدة، '+n+'</h1><p>مرجع مواقع الغرف والمرافق</p><p>نسخة مبدئية، الترقيم مؤقت</p></header><div><h2>محتويات الدور</h2><table>'+items.map(([a,b])=>'<tr><td>'+a+'</td><td>'+b+'</td></tr>').join('')+'</table></div><svg viewBox="40 28 1120 896"><g transform="translate('+OX+' '+OY+')">'+shell(f)+R.map(r=>roomSvg({...r,st:'free',beds:[null,null]})).join('')+'</g></svg></section>') })
</script></body></html>`
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'unit-pdf-')), page = path.join(dir, 'p.html'), out = path.resolve('api/Housing.Api/Assets/unit-plan.pdf')
fs.writeFileSync(page, html)
const edge = ['C:/Program Files (x86)', 'C:/Program Files'].map(p => p + '/Microsoft/Edge/Application/msedge.exe').find(fs.existsSync)
execFileSync(edge, ['--headless', '--disable-gpu', '--user-data-dir=' + path.join(dir, 'e'), '--no-pdf-header-footer', '--virtual-time-budget=4000', '--print-to-pdf=' + out, pathToFileURL(page).href], { stdio: 'ignore', timeout: 60000 })
console.log(out, fs.statSync(out).size)
