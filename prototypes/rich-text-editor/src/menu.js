// The @ and / menus: one plugin-free object that reads the text before the cursor after every change.
import { items, t, inBoth, isTouch, lang, log } from './data.js'
import { mentionParts } from './editor.js'
import { ICONS } from './bar.js'

const fold = s => s.toLowerCase().normalize('NFKD').replace(/[\u0300-\u036f\u064b-\u065f\u0670\u0640]/g, '').replace(/[أإآٱ]/g, 'ا').replace(/ة/g, 'ه').replace(/ى/g, 'ي').replace(/[٠-٩]/g, d => d.charCodeAt(0) - 0x660)
const score = (words, q) => { const w = fold(words); return w === q ? 4 : w.startsWith(q) ? 3 : w.split(/\s+/).some(p => p.startsWith(q)) ? 2 : w.includes(q) ? 1 : 0 }
const recent = []
function mentions(query) {
  const q = fold(query.trim())
  if (!q) return [...items.filter(i => i.near).sort((a, b) => b.near - a.near), ...recent.filter(i => !i.near)].slice(0, 7)
  return items.map(i => ({ i, s: Math.max(score(i.name, q), i.other ? score(i.other, q) : 0, i.kind === 'task' && String(i.id).startsWith(q.replace('#', '')) && /\d/.test(q) ? 4 : 0) - (i.closed ? 0.5 : 0) }))
    .filter(x => x.s > 0).sort((a, b) => b.s - a.s || (b.i.kind === 'person') - (a.i.kind === 'person') || !!b.i.mine - !!a.i.mine).map(x => x.i).slice(0, 8)
}
const INSERTS = ['text', 'h1', 'h2', 'h3', 'bold', 'italic', 'strike', 'ul', 'ol', 'quote', 'code', 'codeblock', 'table', 'hr', 'link', 'file', 'mention']
const inserts = query => { const q = fold(query.trim()); return !q ? INSERTS : INSERTS.map(k => ({ k, s: Math.max(...inBoth(k).map(w => score(w, q))) })).filter(x => x.s).sort((a, b) => b.s - a.s).map(x => x.k) }

export function createMenu({ getEditor, run, host }) {
  const box = document.createElement('div'), list = document.createElement('div'), say = document.createElement('div')
  box.className = 'menu'; box.hidden = true; list.setAttribute('role', 'listbox'); list.id = 'menu-' + Math.random().toString(36).slice(2, 7); say.className = 'vh'; say.setAttribute('role', 'status')
  box.append(list); host.append(box, say); box.addEventListener('mousedown', e => e.preventDefault())
  let open = null, index = 0, dismissed = null
  const view = () => getEditor().view
  function read() {
    const { selection: s } = view().state, p = s.$from.parent
    if (!s.empty || !p.isTextblock || p.type.spec.code || s.$from.marks().some(m => m.type.name === 'inlineCode')) return null
    const before = p.textBetween(0, s.$from.parentOffset, null, () => '\ufffc'), at = /(?:^|[\s(\[\ufffc])([@/])([^@/\n\ufffc]{0,30})$/u.exec(before)
    if (!at || /^\s/.test(at[2])) return null
    return { sign: at[1], query: at[2], from: s.from - at[2].length - 1, to: s.from }
  }
  function changed(typed) {
    const now = read()
    if (!now || now.from === dismissed) { if (!now) dismissed = null; return close() }
    if (!typed && !open) return
    const found = now.sign === '@' ? mentions(now.query) : inserts(now.query)
    if (!found.length && (now.sign === '/' || /\s/.test(now.query))) return close()
    const fresh = !open || open.query !== now.query || open.sign !== now.sign
    open = { ...now, found }; if (fresh) { index = 0; draw() }
    place()
  }
  function draw() {
    list.setAttribute('aria-label', t(open.sign === '@' ? 'mentionMenu' : 'insertMenu'))
    list.replaceChildren(...open.found.map((it, i) => {
      const o = document.createElement('div'); o.setAttribute('role', 'option'); o.id = `${list.id}-${i}`; o.className = 'opt'
      const icon = document.createElement('span'), name = document.createElement('bdi'), note = document.createElement('span')
      icon.className = 'ico'; icon.setAttribute('aria-hidden', 'true'); name.className = 'nm'; note.className = 'note'
      if (open.sign === '/') { icon.innerHTML = ICONS[it]; name.textContent = t(it) }
      else { const p = mentionParts(it.kind, it.id); icon.classList.add(`k-${it.kind}`); icon.textContent = it.kind === 'person' ? it.name[0] : p.glyph; name.textContent = it.kind === 'person' ? it.name : p.text; note.textContent = it.kind === 'person' ? it.note : `${t(it.kind)}${it.note && !/^\d+$/.test(it.note) ? ' · ' + it.note : ''}${it.closed ? ' · ' + t('closed') : ''}` }
      o.append(icon, name, note)
      if (it.outside) { const w = document.createElement('span'); w.className = 'warn'; w.textContent = t('letsIn'); o.append(w) }
      o.onclick = () => choose(i, 'tap'); return o
    }))
    if (!open.found.length) { const e = document.createElement('div'); e.className = 'none'; e.textContent = t('noResults'); list.append(e) }
    box.hidden = false; document.documentElement.classList.toggle('menu-open', true)
    const dom = view().dom; dom.setAttribute('aria-controls', list.id); dom.setAttribute('aria-expanded', 'true'); dom.setAttribute('aria-haspopup', 'listbox'); dom.setAttribute('aria-autocomplete', 'list')
    say.textContent = open.found.length ? t('results', open.found.length) : t('noResults'); mark(); log('menu', { sign: open.sign, query: open.query, found: open.found.length })
  }
  function mark() { [...list.querySelectorAll('.opt')].forEach((o, i) => o.setAttribute('aria-selected', i === index)); const o = list.children[index]; if (o?.id) { view().dom.setAttribute('aria-activedescendant', o.id); o.scrollIntoView({ block: 'nearest' }) } }
  function place() {
    if (isTouch) return // a full-width list above the bar, placed by the style sheet
    const c = view().coordsAtPos(open.from), h = host.getBoundingClientRect(), w = Math.min(380, h.width)
    box.style.width = w + 'px'
    const x = lang === 'ar' ? c.left - h.left - w : c.left - h.left; box.style.left = Math.max(0, Math.min(x, h.width - w)) + 'px'
    const under = innerHeight - c.bottom > box.offsetHeight + 12; box.style.top = (under ? c.bottom - h.top + 6 : c.top - h.top - box.offsetHeight - 6) + 'px'
  }
  function close() {
    if (!open) return; open = null; box.hidden = true; document.documentElement.classList.remove('menu-open'); say.textContent = ''
    const d = getEditor()?.view.dom; ['aria-controls', 'aria-expanded', 'aria-haspopup', 'aria-activedescendant', 'aria-autocomplete'].forEach(a => d?.removeAttribute(a))
  }
  function choose(i, how) {
    const it = open.found[i], { sign, from } = open, v = view(), to = v.state.selection.from
    log('choose', { sign, item: sign === '@' ? `${it.kind}/${it.id}` : it, how, composing: v.composing }); close()
    if (sign === '@') {
      if (!recent.includes(it)) recent.unshift(it)
      const next = v.state.doc.textBetween(to, Math.min(to + 1, v.state.doc.content.size), '\n'), tr = v.state.tr.replaceWith(from, to, v.state.schema.nodes.mention.create({ kind: it.kind, id: it.id }))
      v.dispatch((/^\s/.test(next) && next !== '\n' ? tr : tr.insertText(' ')).scrollIntoView())
    } else { v.dispatch(v.state.tr.delete(from, to)); run(it) }
    if (!isTouch || document.activeElement !== v.dom) v.focus()
  }
  function key(e) {
    if (!open) return false
    const n = open.found.length
    if (e.key === 'Escape') { dismissed = open.from; close(); return true }
    if (!n) return false
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { index = (index + (e.key === 'ArrowDown' ? 1 : n - 1)) % n; mark(); return true }
    if (e.key === 'Enter' && !e.ctrlKey && !e.metaKey || e.key === 'Tab') { choose(index, 'key'); return true }
    return false
  }
  return { changed, key, close, isOpen: () => !!open }
}
