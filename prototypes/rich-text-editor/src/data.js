// Invented people and work. Nothing here comes from a real organisation.
export const params = new URLSearchParams(location.search)
export const lang = params.get('lang') === 'ar' ? 'ar' : 'en'
export const swipe = params.get('swipe') === '2' ? '2' : '1', tableWay = params.get('table') === '2' ? '2' : '1'
export const isTouch = params.has('touch') || matchMedia('(pointer: coarse)').matches
const words = {
  en: {
    description: 'Description', edit: 'Edit description', addDescription: 'Add a description', comments: 'Comments', addComment: 'Add a comment, @ to mention', post: 'Post', cancel: 'Cancel',
    person: 'Person', task: 'Task', team: 'Team', project: 'Project', portfolio: 'Portfolio', attachment: 'File', private: 'Private', closed: 'Closed',
    letsIn: 'Cannot open this task yet. Mentioning lets them in.', noResults: 'Nothing found', results: n => `${n} results`, mentionMenu: 'Mention', insertMenu: 'Insert',
    text: 'Text', h1: 'Large heading', h2: 'Medium heading', h3: 'Small heading', bold: 'Bold', italic: 'Italic', strike: 'Strikethrough', link: 'Link', code: 'Inline code', ul: 'Bulleted list', ol: 'Numbered list',
    quote: 'Quote', codeblock: 'Code block', table: 'Table', hr: 'Divider', file: 'Picture or file', mention: 'Mention', undo: 'Undo', redo: 'Redo', formatting: 'Formatting', more: 'More', indent: 'Indent', outdent: 'Outdent', hide: 'Hide', keyboard: 'Keyboard',
    rowAdd: 'Add row', colAdd: 'Add column', rowDel: 'Delete row', colDel: 'Delete column', tableDel: 'Delete table', tableTools: 'Table tools',
    words: 'Words', address: 'Address', apply: 'Apply', open: 'Open', change: 'Change', remove: 'Remove link', small: 'Small', medium: 'Medium', full: 'Full', removePic: 'Take out', size: 'Picture size', language: 'Language', plain: 'No colours',
    notSaved: 'Not saved: no connection. Your words are kept here and Hasana tries again.', fallback: 'The editor could not load, so this shows the text as Markdown.', taskName: 'Prepare the winter tournament page', due: 'Due date', assignee: 'Assignee', uploading: 'Uploading',
  },
  ar: {
    description: 'الوصف', edit: 'تعديل الوصف', addDescription: 'أضف وصفًا', comments: 'التعليقات', addComment: 'أضف تعليقًا، و@ للإشارة', post: 'نشر', cancel: 'إلغاء',
    person: 'شخص', task: 'مهمة', team: 'فريق', project: 'مشروع', portfolio: 'محفظة', attachment: 'ملف', private: 'خاص', closed: 'مغلقة',
    letsIn: 'لا يمكنه فتح هذه المهمة بعد. الإشارة إليه تتيح له ذلك.', noResults: 'لا نتائج', results: n => `عدد النتائج: ${n}`, mentionMenu: 'إشارة', insertMenu: 'إدراج',
    text: 'نص', h1: 'عنوان كبير', h2: 'عنوان متوسط', h3: 'عنوان صغير', bold: 'غامق', italic: 'مائل', strike: 'يتوسطه خط', link: 'رابط', code: 'رمز ضمن السطر', ul: 'قائمة نقطية', ol: 'قائمة مرقمة',
    quote: 'اقتباس', codeblock: 'مقطع برمجي', table: 'جدول', hr: 'فاصل', file: 'صورة أو ملف', mention: 'إشارة', undo: 'تراجع', redo: 'إعادة', formatting: 'التنسيق', more: 'المزيد', indent: 'زيادة المسافة', outdent: 'تقليل المسافة', hide: 'إخفاء', keyboard: 'لوحة المفاتيح',
    rowAdd: 'إضافة صف', colAdd: 'إضافة عمود', rowDel: 'حذف الصف', colDel: 'حذف العمود', tableDel: 'حذف الجدول', tableTools: 'أدوات الجدول',
    words: 'الكلمات', address: 'العنوان', apply: 'تطبيق', open: 'فتح', change: 'تغيير', remove: 'إزالة الرابط', small: 'صغير', medium: 'متوسط', full: 'كامل', removePic: 'إزالة', size: 'حجم الصورة', language: 'اللغة', plain: 'بلا ألوان',
    notSaved: 'لم يُحفظ: لا يوجد اتصال. كلماتك باقية هنا وستعيد حصانة المحاولة.', fallback: 'تعذر تحميل المحرر، لذلك يظهر النص بصيغة Markdown.', taskName: 'تجهيز صفحة بطولة الشتاء', due: 'تاريخ الاستحقاق', assignee: 'المكلف', uploading: 'جارٍ الرفع',
  },
}
export const t = (key, ...a) => { const w = words[lang][key]; return typeof w === 'function' ? w(...a) : w ?? key }
export const inBoth = key => [words.en[key], words.ar[key]]

const P = (id, en, ar, team, more = {}) => ({ kind: 'person', id, name: lang === 'ar' ? ar : en, other: lang === 'ar' ? en : ar, note: team, ...more })
const W = (kind, id, name, note, more = {}) => ({ kind, id, name, note, ...more })
export const items = [
  P(42, 'Sara Khalid', 'سارة خالد', 'Design', { near: 3 }), P(43, 'Omar Nasser', 'عمر ناصر', 'Server', { near: 2 }), P(44, 'Ahmad Saleh', 'أحمد صالح', 'Mobile', { near: 1 }),
  P(45, 'Lina Haddad', 'لينا حداد', 'Marketing', { outside: true }), P(46, 'Sami Aziz', 'سامي عزيز', 'Design'), P(47, 'Maya Stone', 'مايا ستون', 'QA', { outside: true }), P(48, 'Fatimah Ali', 'فاطمة علي', 'Server'),
  W('task', 118, 'Fix login on slow connections', 'Winter launch', { mine: true }), W('task', 119, 'رسم شعار البطولة', 'Winter launch', { mine: true }), W('task', 120, 'Write the rules page', 'Winter launch', { mine: true, closed: true }),
  W('task', 204, 'Sound for the final round', 'Game audio'), W('task', 311, 'مراجعة شروط الاشتراك', 'Policies'),
  W('team', 3, 'Design', '7'), W('team', 4, 'فريق الخوادم', '5'), W('project', 7, 'Winter launch', 'Design'), W('project', 8, 'إطلاق المتجر', 'Marketing'), W('portfolio', 2, 'Games 2027', '4'),
]
export const find = (kind, id) => items.find(i => i.kind === kind && i.id === Number(id))

const picture = (w, h, hue, label) => 'data:image/svg+xml,' + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}"><rect width="100%" height="100%" fill="hsl(${hue} 45% 82%)"/><circle cx="${w * .7}" cy="${h * .35}" r="${h * .18}" fill="hsl(${hue} 60% 55%)"/><path d="M0 ${h}L${w * .3} ${h * .4}L${w * .55} ${h}Z" fill="hsl(${hue} 40% 40%)"/><text x="16" y="34" font-family="sans-serif" font-size="22">${label}</text></svg>`)
function tone() { // one second of a quiet beep, as a WAV file
  const n = 8000, b = new Uint8Array(44 + n), v = new DataView(b.buffer), s = (o, x) => [...x].forEach((c, i) => b[o + i] = c.charCodeAt(0))
  s(0, 'RIFF'); v.setUint32(4, 36 + n, true); s(8, 'WAVEfmt '); v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 1, true); v.setUint32(24, n, true); v.setUint32(28, n, true); v.setUint16(32, 1, true); v.setUint16(34, 8, true); s(36, 'data'); v.setUint32(40, n, true)
  for (let i = 0; i < n; i++) b[44 + i] = 128 + 30 * Math.sin(i * .35)
  return URL.createObjectURL(new Blob([b], { type: 'audio/wav' }))
}
export const files = new Map([
  [9, { name: 'wireframe.png', type: 'image/png', url: picture(960, 540, 165, 'wireframe.png') }],
  [10, { name: 'theme.wav', type: 'audio/wav', url: tone() }],
  [11, { name: 'rules.pdf', type: 'application/pdf', url: '' }],
])
let nextFile = 100
/** Pretends to upload: the file stays in this page's memory. */
export function upload(file, done) {
  const id = nextFile++, entry = { name: file.name || 'pasted.png', type: file.type, url: URL.createObjectURL(file), progress: 0 }
  files.set(id, entry)
  const timer = setInterval(() => { entry.progress += 20; if (entry.progress >= 100) { clearInterval(timer); delete entry.progress; done?.(id) } document.dispatchEvent(new CustomEvent('upload', { detail: id })) }, 250)
  return id
}
export const uploading = () => [...files.values()].some(f => 'progress' in f)

export const samples = {
  mixed: `## Winter page

The page opens on **20 December**. [](hasana:person/42) draws it and [](hasana:person/43) builds it, see [](hasana:task/118).

تفتح الصفحة في 20 ديسمبر، وتراجع [](hasana:person/42) النصوص مع فريق [](hasana:team/4) قبل النشر.

- Banner with the prize
- شروط الاشتراك
- Link to the [rules page](https://example.com/rules)

![wireframe.png](hasana:attachment/9)

| Item | المسؤول | Due |
| --- | --- | --- |
| Banner | [](hasana:person/42) | 18 Dec |
| الشروط | عمر | 19 Dec |
`,
  empty: '',
  hard: `# Everything the format allows

First line\\
second line after a break, with \`code\`, ~~old~~, *soft* and ***both***.

> Quote with a mention of [](hasana:project/7)
>
> اقتباس بالعربية

3. Third
4. Fourth
   - Nested
   - متداخلة

- [ ] An old checklist line
- [x] A ticked one

\`\`\`csharp
var x = 1; // **not bold**
\`\`\`

---

Literal \\*\\*stars\\*\\* and # and <b>tag</b> and ~5 to 6~ and snake_case_name.

![theme.wav](hasana:attachment/10) ![wireframe.png](hasana:attachment/9?size=small)

[](hasana:attachment/11) [](hasana:task/999) [](hasana:portfolio/2)

| a | b |
| --- | --- |
| x \\| y | **z** |
|  | \`c\` |
`,
}
/** Sends what happened to the prototype's own server, so a test on a phone leaves a record. */
let queue = []
const session = Math.random().toString(36).slice(2, 8)
export function log(type, data = {}) { queue.push({ at: new Date().toISOString(), type, ...data }) }
export const flush = () => { if (!queue.length) return; const body = JSON.stringify({ session, ua: navigator.userAgent, screen: `${innerWidth}x${innerHeight}`, touch: isTouch, lang, swipe, tableWay, events: queue }); queue = []; navigator.sendBeacon?.('log', body) }
if (!params.has('nolog')) { setInterval(flush, 3000); addEventListener('pagehide', flush); addEventListener('error', e => log('error', { message: e.message, stack: e.error?.stack?.slice(0, 600) })); addEventListener('unhandledrejection', e => log('error', { message: String(e.reason?.stack ?? e.reason).slice(0, 600) })) }
