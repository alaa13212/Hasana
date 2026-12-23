// Turns what Word, Google Docs, Asana and web pages put on the clipboard into the few tags the format knows.
import { upload } from './data.js'
const SAFE = /^(https?:|mailto:)/i
export const HASANA = /^https?:\/\/hasana\.example\/(tasks|projects|teams|portfolios)\/(\d+)\/?$/i
export const mentionOf = url => { const m = HASANA.exec(url.trim()); return m && { kind: m[1].slice(0, -1).toLowerCase(), id: Number(m[2]) } }
const rename = (el, tag) => { const n = el.ownerDocument.createElement(tag); n.append(...el.childNodes); el.replaceWith(n); return n }
const unwrap = el => el.replaceWith(...el.childNodes)

export function cleanHtml(html) {
  const doc = new DOMParser().parseFromString(html, 'text/html'), body = doc.body, all = s => [...body.querySelectorAll(s)]
  if (body.querySelector('[data-pm-slice]')) return html // copied from this editor
  all('style,script,meta,link,title,xml,input').forEach(e => e.remove())
  const comments = doc.createTreeWalker(body, NodeFilter.SHOW_COMMENT), gone = []
  while (comments.nextNode()) gone.push(comments.currentNode)
  gone.forEach(c => c.remove())
  all('[id^="docs-internal-guid"]').forEach(unwrap)
  all('*').filter(e => e.tagName.includes(':')).forEach(unwrap)
  wordLists(doc)
  all('span,font').forEach(s => { // bold, italic and strikethrough written as styles
    const st = s.style, heading = s.closest('h1,h2,h3,h4,h5,h6,th')
    if ((parseInt(st.fontWeight) >= 600 || st.fontWeight === 'bold') && !heading) wrapIn(s, 'strong')
    if (st.fontStyle === 'italic') wrapIn(s, 'em')
    if (/line-through/.test(st.textDecoration + st.textDecorationLine)) wrapIn(s, 'del')
  })
  all('b,strong').forEach(b => { if (b.style.fontWeight && !(parseInt(b.style.fontWeight) >= 600 || b.style.fontWeight.startsWith('bold'))) unwrap(b) })
  all('s,strike').forEach(e => rename(e, 'del'))
  all('img').forEach(img => {
    const src = img.getAttribute('src') ?? ''
    if (src.startsWith('data:image/')) { img.setAttribute('src', `hasana:attachment/${upload(dataFile(src, img.alt))}`); return }
    if (!/^https?:/.test(src)) { img.remove(); return }
    const a = doc.createElement('a'); a.href = src; a.textContent = img.alt || src; img.replaceWith(a)
  })
  all('a').forEach(a => {
    const href = a.getAttribute('href') ?? ''
    if (!SAFE.test(href)) return unwrap(a)
    const m = mentionOf(href)
    if (m && a.textContent.trim() === href.trim()) { const s = doc.createElement('span'); s.dataset.mention = `${m.kind}/${m.id}`; a.replaceWith(s) }
  })
  all('table').forEach(flatTable)
  all('p,h1,h2,h3,h4,h5,h6').forEach(p => { if (!p.textContent.replace(/\u00a0/g, ' ').trim() && !p.querySelector('img,[data-mention]')) p.remove() })
  ;[...body.children].filter(c => c.tagName === 'BR').forEach(c => c.remove())
  return body.innerHTML.replace(/&nbsp;/g, ' ')
}
function wrapIn(el, tag) { const n = el.ownerDocument.createElement(tag); n.append(...el.childNodes); el.append(n) }
function dataFile(src, name) { const [head, data] = src.split(','), bytes = /base64/.test(head) ? Uint8Array.from(atob(data), c => c.charCodeAt(0)) : new TextEncoder().encode(decodeURIComponent(data)); return new File([bytes], name || 'pasted.png', { type: head.slice(5).split(/[;,]/)[0] }) }

/** Word writes a list as paragraphs whose style says "mso-list: l0 level2" and whose first span holds the bullet. */
function wordLists(doc) {
  let run = []
  const isItem = p => /mso-list:\s*\S+\s+level\d/i.test(p.getAttribute('style') ?? '')
  const close = () => {
    if (!run.length) return
    const root = doc.createElement('div'), stack = []
    run[0].before(root)
    for (const p of run) {
      const level = Number(/level(\d+)/i.exec(p.getAttribute('style'))[1])
      const mark = [...p.querySelectorAll('span')].find(s => /mso-list:\s*Ignore/i.test(s.getAttribute('style') ?? ''))
      const tag = /^[\p{L}\p{N}]+[.)]/u.test(mark?.textContent.trim() ?? '') ? 'ol' : 'ul'
      mark?.remove()
      while (stack.length > level) stack.pop()
      while (stack.length < level) { const l = doc.createElement(tag); (stack.at(-1)?.lastElementChild ?? stack.at(-1) ?? root).append(l); stack.push(l) }
      const li = doc.createElement('li'); li.append(...p.childNodes); stack.at(-1).append(li); p.remove()
    }
    unwrap(root); run = []
  }
  for (const p of [...doc.body.querySelectorAll('p')]) { if (isItem(p)) { if (run.length && run.at(-1).nextElementSibling !== p) close(); run.push(p) } else close() }
  close()
}
/** A cell holds one line, merged cells are split, and the first row is the heading row. */
function flatTable(table) {
  const doc = table.ownerDocument, rows = [...table.rows], grid = rows.map(() => [])
  rows.forEach((row, r) => { let c = 0; for (const cell of row.cells) {
    while (grid[r][c]) c++
    const w = Math.min(cell.colSpan || 1, 50), h = Math.min(cell.rowSpan || 1, rows.length - r)
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) grid[r + y][c + x] = y || x ? doc.createElement('td') : cell
  } })
  const width = Math.max(0, ...grid.map(g => g.length)), fresh = doc.createElement('table')
  grid.forEach((cells, r) => { const tr = fresh.insertRow(); for (let c = 0; c < width; c++) {
    const cell = doc.createElement(r ? 'td' : 'th'), from = cells[c]
    from?.querySelectorAll('br').forEach(b => b.replaceWith(' '))
    from?.querySelectorAll('p,div,li,h1,h2,h3,h4,h5,h6').forEach(b => { b.after(' ') })
    from?.querySelectorAll('p,div,li,ul,ol,h1,h2,h3,h4,h5,h6').forEach(unwrap)
    const p = doc.createElement('p'); if (from) p.append(...from.childNodes); p.normalize(); if (p.lastChild?.nodeType === 3) p.lastChild.data = p.lastChild.data.trimEnd(); cell.append(p); tr.append(cell)
  } })
  if (width && rows.length === 1) { const tr = fresh.insertRow(); for (let c = 0; c < width; c++) tr.insertCell().append(doc.createElement('p')) }
  table.replaceWith(fresh)
}
/** Whether pasted HTML only repeats plain text, as phones and code editors often send. */
export const isBareHtml = html => { const b = new DOMParser().parseFromString(html, 'text/html').body; return !b.querySelector('h1,h2,h3,h4,h5,h6,strong,b,em,i,a,ul,ol,table,blockquote,img,del,s,pre,code,hr,[data-mention],[style*="mso-list"],[style*="font-weight"]') }
