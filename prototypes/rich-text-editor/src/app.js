// PROTOTYPE, throwaway. A task pane with a description that saves itself and a comment box.
import { createEditor, TextSelection } from './editor.js'
import { createMenu } from './menu.js'
import { createBar, followKeyboard } from './bar.js'
import { t, lang, swipe, tableWay, isTouch, samples, params, find, files, uploading, log } from './data.js'

const $ = s => document.querySelector(s), el = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); e.append(...kids); return e }
document.documentElement.lang = lang; document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr'; document.documentElement.classList.add(isTouch ? 'touch' : 'mouse')
document.querySelectorAll('[data-t]').forEach(e => { e.textContent = t(e.dataset.t) })
for (const [key, value] of [['lang', lang], ['swipe', swipe], ['table', tableWay]]) document.querySelectorAll(`[data-set-${key}]`).forEach(b => { const v = b.dataset[`set${key[0].toUpperCase()}${key.slice(1)}`]; b.setAttribute('aria-pressed', v === value); b.onclick = () => { const p = new URLSearchParams(location.search); p.set(key, v); location.search = p } })
followKeyboard()

let failing = false
const history = $('#log'), note = text => { history.prepend(el('li', { textContent: `${new Date().toLocaleTimeString('en-GB')} ${text}` })); log('event', { text }) }
const toast = text => { const e = $('#toast'); e.textContent = text; e.hidden = false; clearTimeout(toast.timer); toast.timer = setTimeout(() => { e.hidden = true }, 2500) }
document.addEventListener('open-item', e => { const [kind, id] = e.detail.split('/'); toast(`Would open: ${find(kind, id)?.name ?? files.get(Number(id))?.name ?? 'nothing, as it is private'}`) })

// One hidden editor stands in for the server: it turns stored Markdown into HTML for reading.
const renderer = await createEditor({ root: el('div'), label: '', editable: false })
const people = md => new Set([...md.matchAll(/hasana:person\/(\d+)/g)].map(m => Number(m[1])))
const showStored = md => { $('#stored').textContent = md || '(empty)' }

/** One text: its editor, bar and menu, and when the writer leaves it. */
async function write({ box, head, markdown, label, placeholder, attach, onKey, onDoc, onLeave }) {
  const frame = el('div', { className: 'frame' }), root = el('div', { className: 'root' }); frame.append(root); box.replaceChildren(frame)
  let bar, menu, panel = false, over = false
  const ed = await createEditor({ root, markdown, label, placeholder, attach,
    onChange: (view, changed) => { if (!bar) return; bar.refresh(); menu.changed(changed); if (changed) onDoc?.(); if (isTouch) requestAnimationFrame(keepCaretVisible) },
    onKey: (view, e) => menu?.key(e) || onKey?.(e) || (e.key === 'Escape' && bar?.hasPop() ? (bar.closePop(), true) : false) })
  bar = createBar({ ed, host: head ?? frame, wrap: frame, attach, onPanel: on => { panel = on } })
  menu = createMenu({ getEditor: () => ed, run: k => bar.run(k, 'slash'), host: frame })
  if (!head) frame.prepend(...frame.querySelectorAll('.bar'))
  box.replaceChildren(frame); document.documentElement.classList.add('writing')
  function keepCaretVisible() {
    if (over || document.activeElement !== ed.view.dom) return
    const caret = ed.view.coordsAtPos(ed.view.state.selection.head), vv = visualViewport, covered = bar.elements[0].offsetHeight + (menu.isOpen() ? document.querySelector('.menu:not([hidden])')?.offsetHeight ?? 0 : 0)
    const limit = vv.offsetTop + vv.height - covered - 8
    if (caret.bottom > limit) scrollBy(0, caret.bottom - limit); else if (caret.top < vv.offsetTop + 8) scrollBy(0, caret.top - vv.offsetTop - 60)
  }
  visualViewport?.addEventListener('resize', keepCaretVisible)
  const inside = n => n && (frame.contains(n) || bar.elements.some(b => b.contains(n)))
  const check = () => setTimeout(() => { if (!over && !panel && !inside(document.activeElement) && document.hasFocus()) leave() }, 120)
  const outside = e => { if (!inside(e.target) && !e.target.closest('.dev')) { panel = false; if (document.activeElement !== ed.view.dom) leave() } }
  frame.addEventListener('focusout', check); document.addEventListener('pointerdown', outside)
  function leave() { if (!over) { log('leave'); onLeave?.(ed) } }
  return { ed, leave, end() { over = true; menu.close(); bar.destroy(); visualViewport?.removeEventListener('resize', keepCaretVisible); document.removeEventListener('pointerdown', outside); document.documentElement.classList.remove('writing', 'menu-open'); ed.destroy() } }
}
/** An iPhone raises its keyboard only for a focus made during the tap itself, so a small field holds it while the editor loads. */
function holdKeyboard() { if (!isTouch) return () => {}; const f = el('input', { className: 'hold' }); f.setAttribute('aria-hidden', 'true'); f.style.top = scrollY + 200 + 'px'; document.body.append(f); f.focus({ preventScroll: true }); return () => f.remove() }

// ---- Description ----
let stored = samples[params.get('text')] ?? samples.mixed, before = stored, session = null, starting = false
const desc = $('#description')
function read() {
  const view = renderer.html(stored); view.className = 'rich read'
  if (!stored) view.append(el('p', { className: 'ph', textContent: t('addDescription') }))
  const edit = el('button', { className: 'edit', type: 'button', textContent: stored ? t('edit') : t('addDescription'), onclick: () => start() })
  view.addEventListener('click', e => {
    const m = e.target.closest('.mention'); if (m) return void document.dispatchEvent(new CustomEvent('open-item', { detail: m.dataset.mention }))
    const a = e.target.closest('a'); if (a) { e.preventDefault(); return void window.open(a.href, '_blank', 'noopener') }
    if (e.target.closest('img')) return toast('Would open the picture in the viewer'); if (e.target.closest('audio')) return
    if (getSelection().isCollapsed) start({ left: e.clientX, top: e.clientY })
  })
  desc.replaceChildren(edit, view); showStored(stored)
}
async function start(at) {
  if (session || starting) return; starting = true
  const release = holdKeyboard(), begun = performance.now(); before = stored; let timer, dirty = false, first
  if (params.has('fallback')) return plainBox(release)
  const save = () => {
    clearTimeout(timer); if (!dirty || !session) return true
    if (uploading()) { timer = setTimeout(save, 500); return false }
    if (failing) { $('#problem').hidden = false; $('#problem').textContent = t('notSaved'); timer = setTimeout(save, 3000); return false }
    $('#problem').hidden = true; stored = session.ed.markdown(); dirty = false; showStored(stored); note('Saved'); log('stored', { markdown: stored }); return true
  }
  const s = await write({ box: desc, head: $('#head'), markdown: stored, label: t('description'), placeholder: t('addDescription'), attach: showFile,
    onDoc: () => { if (!session) return; if (session.ed.view.state.doc.eq(first)) { dirty = stored !== before; } else dirty = true; clearTimeout(timer); timer = setTimeout(save, 2000) },
    onKey: e => { if (e.key === 'Escape' || e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { session.leave(); $('.edit')?.focus(); return true } return false },
    onLeave: () => { if (!save()) return; const old = people(before); [...people(stored)].filter(p => !old.has(p)).forEach(p => note(`${find('person', p)?.name} is told and follows this task`)); clearTimeout(timer); session.end(); session = null; read() } })
  session = s; first = s.ed.view.state.doc; const { view } = s.ed
  const spot = at && view.posAtCoords(at); view.dispatch(view.state.tr.setSelection(spot ? TextSelection.near(view.state.doc.resolve(spot.pos)) : TextSelection.atEnd(view.state.doc)))
  view.focus(); release(); starting = false; log('editor-open', { ms: Math.round(performance.now() - begun), focused: document.activeElement === view.dom })
}
function plainBox(release) {
  const area = el('textarea', { value: stored, dir: 'auto' }); area.setAttribute('aria-label', t('description')); desc.replaceChildren(el('p', { className: 'why', textContent: t('fallback') }), area); area.focus(); release(); starting = false
  area.onblur = () => { if (area.value !== stored) { stored = area.value; note('Saved') } read() }
}
const showFile = id => { $('#files').append(el('li', { textContent: `📎 ${files.get(id).name}` })) }

// ---- Comments ----
const comments = []
function rest() {
  const b = el('button', { type: 'button', className: 'line', textContent: t('addComment') }); b.onclick = compose; $('#compose').replaceChildren(b)
  $('#posted').replaceChildren(...comments.map(md => { const h = renderer.html(md); h.className = 'rich posted'; h.addEventListener('click', e => { const m = e.target.closest('.mention'); if (m) document.dispatchEvent(new CustomEvent('open-item', { detail: m.dataset.mention })) }); return h }))
}
async function compose() {
  const release = holdKeyboard(), box = el('div'), post = () => { const md = c.ed.markdown(); if (!md || uploading()) return; comments.push(md); log('stored', { comment: true, markdown: md }); showStored(md); note('Comment posted'); people(md).forEach(p => note(`${find('person', p)?.name} is told and follows this task`)); c.end(); rest() }
  $('#compose').replaceChildren(box)
  const c = await write({ box, markdown: '', label: t('addComment'), placeholder: t('addComment'), attach: showFile, onKey: e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { post(); return true } return false }, onLeave: ed => { if (!ed.markdown()) { c.end(); rest() } } })
  const go = el('button', { type: 'button', className: 'primary post', textContent: t('post'), onclick: post }); go.addEventListener('mousedown', e => e.preventDefault()); box.append(go)
  c.ed.view.focus(); release()
}

// ---- The testing drawer ----
for (const b of document.querySelectorAll('[data-sample]')) b.onclick = () => { if (session) { session.end(); session = null } stored = samples[b.dataset.sample]; read(); scrollTo(0, 0) }
$('#fail').onchange = e => { failing = e.target.checked }
$('#again').onclick = () => { const out = renderer.html(stored), md = stored; renderer.parse(md); note(out.textContent.length ? 'Opened and read again' : 'Empty'); read() }
read(); rest()
window.proto = { renderer, get session() { return session }, get stored() { return stored }, set stored(v) { stored = v; read() }, comments }
document.documentElement.dataset.ready = '1'
