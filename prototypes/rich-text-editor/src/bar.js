// The formatting bar on a computer, the bar above a phone's keyboard, and the boxes for links and picture sizes.
import { t, isTouch, log } from './data.js'
import { actions, addFiles, toLastCell } from './editor.js'

const svg = d => `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${d}</svg>`
const chars = (s, css = '') => `<span aria-hidden="true" style="font-weight:700;${css}">${s}</span>`
export const ICONS = {
  text: chars('T'), h1: chars('H1'), h2: chars('H2'), h3: chars('H3'), bold: chars('B'), italic: chars('I', 'font-style:italic;font-family:serif'), strike: chars('S', 'text-decoration:line-through'), mention: chars('@'), aa: chars('Aa'),
  link: svg('<path d="M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1"/><path d="M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1"/>'), code: svg('<path d="m8 8-4 4 4 4M16 8l4 4-4 4"/>'), codeblock: svg('<rect x="3" y="4" width="18" height="16" rx="2"/><path d="m9 9-3 3 3 3M15 9l3 3-3 3"/>'),
  ul: svg('<path d="M9 6h11M9 12h11M9 18h11"/><path d="M4 6h.01M4 12h.01M4 18h.01" stroke-width="3"/>'), ol: svg('<path d="M10 6h10M10 12h10M10 18h10M4 4v4M3.5 14h2l-2 4h2"/>'), quote: svg('<path d="M5 5v14M10 8h9M10 12h9M10 16h6"/>'),
  table: svg('<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 10h18M3 15h18M12 4v16"/>'), hr: svg('<path d="M4 12h16"/>'), file: svg('<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="10" r="1.5"/><path d="m5 18 5-5 3 3 3-3 4 4"/>'),
  undo: svg('<path d="M8 5 4 9l4 4"/><path d="M4 9h10a6 6 0 0 1 0 11h-3"/>'), redo: svg('<path d="m16 5 4 4-4 4"/><path d="M20 9H10a6 6 0 0 0 0 11h3"/>'), indent: svg('<path d="M4 5h16M11 12h9M11 19h9M4 10l3 3-3 3"/>'), outdent: svg('<path d="M4 5h16M11 12h9M11 19h9M7 10l-3 3 3 3"/>'), more: chars('+'), hide: svg('<path d="m6 9 6 6 6-6"/>'), keyboard: svg('<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M8 14h8"/>'),
}
const ALL = [['text', 'h1', 'h2', 'h3'], ['bold', 'italic', 'strike', 'code'], ['ul', 'ol', 'outdent', 'indent'], ['quote', 'codeblock', 'table', 'hr'], ['link', 'undo', 'redo']]
const TABLE = ['rowAdd', 'colAdd', 'rowDel', 'colDel', 'tableDel']

/** Runs beside one editor. `host` is the frame the bar sits in, `wrap` everything that counts as still writing. */
export function createBar({ ed, host, wrap, attach, onPanel }) {
  const act = actions(ed), buttons = new Map(), { view } = ed
  let saved = null
  const run = (key, how = 'bar') => {
    log('format', { key, how })
    if (key === 'mention') { const s = view.state.selection, pre = s.$from.parent.textBetween(0, s.$from.parentOffset, null, '\ufffc'); view.focus(); view.dispatch(view.state.tr.insertText(pre && !/[\s\ufffc]$/.test(pre) ? ' @' : '@')); return }
    if (key === 'file') return pickFile()
    if (key === 'link') return linkBox()
    if (key === 'aa') return toggleAa()
    if (key === 'table' && act.inTable() && !isTouch) return tableBox()
    act[key].run(); view.focus(); refresh()
  }
  const button = (key, text) => {
    const b = document.createElement('button'); b.type = 'button'; b.innerHTML = ICONS[key] ?? ''; if (text || !ICONS[key]) b.append(Object.assign(document.createElement('span'), { textContent: t(key) }))
    b.setAttribute('aria-label', key === 'aa' ? t('formatting') : t(key)); b.title = t(key === 'aa' ? 'formatting' : key) + (act[key]?.key ? ` (${act[key].key})` : ''); b.onclick = () => run(key)
    ;(buttons.get(key) ?? buttons.set(key, []).get(key)).push(b); return b
  }
  const group = keys => { const g = document.createElement('span'); g.className = 'grp'; g.append(...keys.map(k => button(k))); return g }
  const bar = document.createElement('div'); bar.className = 'bar'; bar.setAttribute('role', 'toolbar'); bar.setAttribute('aria-label', t('formatting'))
  const tools = document.createElement('div'); tools.className = 'tabletools'; tools.setAttribute('role', 'toolbar'); tools.setAttribute('aria-label', t('tableTools')); tools.append(...TABLE.map(k => button(k, true)))
  let aa = null
  for (const el of [bar, tools]) el.addEventListener('mousedown', e => { if (!e.target.closest('select')) e.preventDefault() })

  if (isTouch) {
    // The keyboard bar: @, picture and Aa first, as decided; the looks differ in what Aa opens.
    bar.classList.add('phone'); aa = document.createElement('div'); aa.className = 'aa aa-A'; aa.hidden = true; aa.setAttribute('role', 'group'); aa.setAttribute('aria-label', t('formatting')); aa.addEventListener('mousedown', e => e.preventDefault())
    aa.append(...ALL.map(group))
    const top = document.createElement('div'); top.className = 'row'; top.append(button('mention'), button('file'), button('aa'), Object.assign(document.createElement('span'), { className: 'gap' }), button('undo'))
    bar.append(tools, aa, top); buttons.get('aa')[0].setAttribute('aria-expanded', 'false'); document.body.append(bar)
  } else { bar.append(group(['h1', 'h2', 'h3']), group(['bold', 'italic', 'strike', 'link']), group(['ul', 'ol', 'quote']), group(['code', 'codeblock', 'table', 'hr']), group(['mention', 'file'])); host.append(bar) }

  function toggleAa() {
    aa.hidden = !aa.hidden; buttons.get('aa')[0].setAttribute('aria-expanded', String(!aa.hidden))
    refresh()
  }
  function pickFile() {
    const input = Object.assign(document.createElement('input'), { type: 'file', multiple: true }); onPanel(true)
    const back = () => { onPanel(false); view.focus() }
    input.onchange = () => { addFiles(view, input.files, attach); back() }; input.oncancel = back; input.click()
  }
  let pop = null
  const closePop = focus => { pop?.remove(); pop = null; if (focus) view.focus() }
  function popup(label, at) {
    closePop(); pop = document.createElement('div'); pop.className = 'box'; pop.setAttribute('role', 'dialog'); pop.setAttribute('aria-label', label); wrap.append(pop)
    pop.addEventListener('keydown', e => { if (e.key === 'Escape') { e.stopPropagation(); e.preventDefault(); closePop(true) } })
    if (!isTouch) { const c = at ?? view.coordsAtPos(view.state.selection.from), h = wrap.getBoundingClientRect(); requestAnimationFrame(() => { if (!pop) return; pop.style.top = c.bottom - h.top + 6 + 'px'; pop.style.left = Math.max(0, Math.min(c.left - h.left, h.width - pop.offsetWidth)) + 'px' }) }
    return pop
  }
  // On a computer the table button opens what can be done with the table, so nothing pushes the text down.
  const handles = document.createElement('div'); handles.className = 'handles'; handles.hidden = true
  if (!isTouch) {
    // On the table itself: + at its end, level with the first row, adds a column; + under the first column adds a row; and the dots hold the rest.
    for (const [key, sign] of [['colAdd', '+'], ['rowAdd', '+'], ['tableTools', '⋯']]) { const b = Object.assign(document.createElement('button'), { type: 'button', className: key, textContent: sign, title: t(key), ariaLabel: t(key), tabIndex: -1 }); b.onclick = () => { if (key === 'tableTools') return tableBox(b); toLastCell(view); run(key, 'handle') }; handles.append(b) }
    handles.addEventListener('mousedown', e => e.preventDefault()); wrap.append(handles)
  }
  function placeHandles() {
    if (isTouch) return
    const inside = act.inTable()
    handles.hidden = !inside; if (!inside) return
    const $f = view.state.selection.$from; let d = $f.depth; while ($f.node(d).type.name !== 'table') d--
    const el = view.nodeDOM($f.before(d)), table = el.matches('table') ? el : el.querySelector('table'), r = table.getBoundingClientRect(), first = table.querySelector('th,td').getBoundingClientRect(), h = wrap.getBoundingClientRect(); Object.assign(handles.style, { left: r.left - h.left + 'px', top: r.top - h.top + 'px', width: Math.min(r.width, h.right - r.left) + 'px', height: r.height + 'px', direction: el.dir || 'ltr' }); handles.style.setProperty('--row', first.height / 2 + 'px'); handles.style.setProperty('--col', first.width / 2 + 'px')
  }
  function tableBox(from) {
    const box = popup(t('tableTools'), (from ?? buttons.get('table')[0]).getBoundingClientRect()); box.classList.add('col')
    TABLE.forEach(k => { const b = Object.assign(document.createElement('button'), { type: 'button', textContent: t(k), disabled: act[k].off?.() ?? false, onclick: () => { closePop(); run(k) } }); box.append(b) })
    box.querySelector('button').focus()
  }
  const linkRange = () => { const { $from } = view.state.selection, type = view.state.schema.marks.link, near = $from.marksAcross?.($from) ?? $from.marks(), m = type.isInSet($from.marks()) ?? type.isInSet($from.nodeAfter?.marks ?? []) ?? type.isInSet($from.nodeBefore?.marks ?? [])
    if (!m) return null; let from = $from.pos, to = $from.pos; const base = $from.start(); $from.parent.forEach((n, o) => { if (m.isInSet(n.marks) && base + o <= $from.pos && base + o + n.nodeSize >= $from.pos) { from = Math.min(from, base + o); to = Math.max(to, base + o + n.nodeSize) } }); return { from, to, href: m.attrs.href } }
  function linkBox(range = view.state.selection.empty ? linkRange() : null) {
    const s = view.state.selection, from = range?.from ?? s.from, to = range?.to ?? s.to, box = popup(t('link')), form = document.createElement('form')
    const field = (label, value, type) => { const l = document.createElement('label'), i = Object.assign(document.createElement('input'), { value, type, dir: type === 'url' ? 'ltr' : 'auto' }); if (type === 'url') i.inputMode = 'url'; l.append(t(label), i); form.append(l); return i }
    const words = field('words', view.state.doc.textBetween(from, to, ' '), 'text'), url = field('address', range?.href ?? '', 'url'); url.required = true
    const ok = Object.assign(document.createElement('button'), { textContent: t('apply'), className: 'primary' }), no = Object.assign(document.createElement('button'), { textContent: t('cancel'), type: 'button', onclick: () => closePop(true) }); const row = document.createElement('div'); row.className = 'btns'; row.append(ok, no); form.append(row); form.noValidate = true
    form.onsubmit = e => { e.preventDefault(); let href = url.value.trim(); if (!href) return url.focus(); if (!/^(https?:|mailto:)/i.test(href)) href = 'https://' + href
      const link = view.state.schema.marks.link.create({ href }), same = words.value === view.state.doc.textBetween(from, to, ' ') && to > from
      const tr = view.state.tr; if (same) tr.removeMark(from, to, view.state.schema.marks.link).addMark(from, to, link); else tr.replaceWith(from, to, view.state.schema.text(words.value || href, [link])); view.dispatch(tr.removeStoredMark(view.state.schema.marks.link)); closePop(true) }
    box.append(form); (words.value ? url : words).focus()
  }
  // A click on a link while writing shows what can be done with it.
  view.dom.addEventListener('click', e => {
    const m = e.target.closest?.('.mention'); if (m) { document.dispatchEvent(new CustomEvent('open-item', { detail: m.dataset.mention })); return }
    const a = e.target.closest?.('a'); if (!a) return pop && closePop(); e.preventDefault(); if (e.ctrlKey || e.metaKey) return window.open(a.href, '_blank', 'noopener')
    const range = linkRange() ?? { from: view.posAtDOM(a, 0), to: view.posAtDOM(a, 0) + a.textContent.length, href: a.getAttribute('href') }, box = popup(t('link'), a.getBoundingClientRect())
    const say = Object.assign(document.createElement('span'), { className: 'href', textContent: range.href, dir: 'ltr' }), b = (k, f) => Object.assign(document.createElement('button'), { type: 'button', textContent: t(k), onclick: f })
    box.append(say, b('open', () => window.open(range.href, '_blank', 'noopener')), b('change', () => linkBox(range)), b('remove', () => { view.dispatch(view.state.tr.removeMark(range.from, range.to, view.state.schema.marks.link)); closePop(true) })); box.addEventListener('mousedown', x => x.preventDefault())
  })
  view.dom.addEventListener('pick-file', e => {
    if (!e.detail) return closePop(); const { dom, getPos, node } = e.detail, src = node().attrs.src, box = popup(t('size'), dom.getBoundingClientRect()); box.addEventListener('mousedown', x => x.preventDefault())
    if (dom.querySelector('img')) for (const size of ['small', 'medium', 'full']) { const b = Object.assign(document.createElement('button'), { type: 'button', textContent: t(size) }); b.setAttribute('aria-pressed', dom.dataset.size === size)
      b.onclick = () => { const pos = getPos(), tr = view.state.tr.setNodeAttribute(pos, 'src', node().attrs.src.split('?')[0] + (size === 'medium' ? '' : `?size=${size}`)); closePop(); view.dispatch(tr); log('picture-size', { size }) }; box.append(b) }
    box.append(Object.assign(document.createElement('button'), { type: 'button', textContent: t('removePic'), onclick: () => { closePop(); view.dispatch(view.state.tr.deleteSelection()); view.focus() } }))
  })
  function refresh() {
    for (const [k, list] of buttons) { const on = act[k]?.on?.(); if (act[k]?.on) list.forEach(b => b.setAttribute('aria-pressed', String(!!on))); if (act[k]?.off) list.forEach(b => { b.disabled = act[k].off() }) }
    for (const k of ['indent', 'outdent']) buttons.get(k)?.forEach(b => { b.disabled = !act.inList() })
    tools.hidden = !act.inTable(); placeHandles()
  }
  const grown = isTouch && new ResizeObserver(() => document.documentElement.style.setProperty('--bar', bar.offsetHeight + 'px')); if (grown) grown.observe(bar)
  refresh()
  return { run, refresh, closePop, hasPop: () => !!pop, elements: [bar, tools], destroy: () => { closePop(); bar.remove(); tools.remove(); } }
}
/** Keeps things fixed to the bottom above the phone's keyboard; an iPhone does not move them by itself. */
export function followKeyboard() {
  const vv = window.visualViewport; if (!vv) return
  let last
  const place = () => { const kb = Math.max(0, Math.round(innerHeight - vv.height - vv.offsetTop)); if (kb !== last) { last = kb; document.documentElement.style.setProperty('--kb', kb + 'px'); log('keyboard', { kb, inner: innerHeight, visible: Math.round(vv.height) }) } }
  vv.addEventListener('resize', place); vv.addEventListener('scroll', place); place()
}
