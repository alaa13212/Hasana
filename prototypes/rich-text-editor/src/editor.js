// Milkdown's kit with Hasana's own Mention, picture sizes, directions, paste and Markdown rules.
import { Editor, rootCtx, defaultValueCtx, editorViewCtx, editorViewOptionsCtx, serializerCtx, parserCtx, schemaCtx, commandsCtx, remarkStringifyOptionsCtx } from '@milkdown/kit/core'
import * as cm from '@milkdown/kit/preset/commonmark'
import * as gfm from '@milkdown/kit/preset/gfm'
import { history } from '@milkdown/kit/plugin/history'
import { $nodeSchema, $view, $remark, $prose } from '@milkdown/kit/utils'
import { Plugin, TextSelection, NodeSelection, Selection } from '@milkdown/kit/prose/state'
import { Decoration, DecorationSet } from '@milkdown/kit/prose/view'
import { DOMSerializer, Fragment, Slice } from '@milkdown/kit/prose/model'
import { closeHistory, undo, redo } from '@milkdown/kit/prose/history'
import { toggleMark, setBlockType } from '@milkdown/kit/prose/commands'
import { sinkListItem, liftListItem } from '@milkdown/kit/prose/schema-list'
import { deleteRow, deleteColumn, deleteTable, isInTable, TableMap } from '@milkdown/kit/prose/tables'
import { find, files, upload, t, lang, log } from './data.js'
import { cleanHtml, isBareHtml, mentionOf } from './paste.js'

const ADDRESS = /^hasana:(person|task|team|project|portfolio|attachment)\/(\d+)$/
const GLYPH = { person: '', task: '✓', team: '◍', project: '▤', portfolio: '▦', attachment: '📎' }

// ---- Markdown in and out ----
const walk = (node, fn) => { if (node.children) node.children = node.children.map(c => walk(c, fn) ?? c); return fn(node) }
const hasanaRemark = $remark('hasana', () => function () {
  const data = this.data()
  ;(data.micromarkExtensions ??= []).push({ disable: { null: ['htmlFlow', 'htmlText', 'gfmFootnoteCall', 'gfmFootnoteDefinition'] } })
  return tree => { walk(tree, n => {
    if (n.type === 'listItem') { delete n.checked; return n }
    const m = n.type === 'link' && ADDRESS.exec(n.url)
    if (m) return { type: 'mention', kind: m[1], id: Number(m[2]) }
    if (n.type === 'image' && !n.url.startsWith('hasana:')) return { type: 'link', url: n.url, children: [{ type: 'text', value: n.alt || n.url }] }
    return n
  }) }
})
export function mentionParts(kind, id) {
  if (kind === 'attachment') return { glyph: GLYPH[kind], text: files.get(id)?.name ?? `${t('private')} ${t(kind)}`, known: files.has(id) }
  const item = find(kind, id)
  return { glyph: item ? GLYPH[kind] : '🔒', text: !item ? (lang === 'ar' ? `${t(kind)} · ${t('private')}` : `${t('private')} ${t(kind).toLowerCase()}`) : kind === 'task' ? `#${id} ${item.name}` : kind === 'person' ? `@${item.name}` : item.name, known: !!item }
}
const mention = $nodeSchema('mention', () => ({
  inline: true, group: 'inline', atom: true, selectable: true, draggable: false, attrs: { kind: { default: 'task' }, id: { default: 0 } },
  leafText: n => { const p = mentionParts(n.attrs.kind, n.attrs.id); return p.text },
  parseDOM: [{ tag: '[data-mention]', priority: 100, getAttrs: d => { const [kind, id] = d.dataset.mention.split('/'); return { kind, id: Number(id) } } }],
  toDOM: n => { const { kind, id } = n.attrs, p = mentionParts(kind, id); return ['span', { class: `mention k-${kind}${p.known ? '' : ' is-private'}`, 'data-mention': `${kind}/${id}`, contenteditable: 'false' }, ['span', { class: 'vh' }, `${t(kind)}: `], ...(p.glyph ? [['i', { 'aria-hidden': 'true' }, p.glyph]] : []), ['bdi', {}, p.text]] },
  parseMarkdown: { match: n => n.type === 'mention', runner: (s, n, type) => s.addNode(type, { kind: n.kind, id: n.id }) },
  toMarkdown: { match: n => n.type.name === 'mention', runner: (s, n) => { s.openNode('link', undefined, { url: `hasana:${n.attrs.kind}/${n.attrs.id}` }); s.closeNode() } },
}))
// A cell without a stored alignment follows its own words, so the kit's "left" must not be the default.
const noAlign = schema => schema.extendSchema(prev => ctx => { const base = prev(ctx); return { ...base, attrs: { ...base.attrs, alignment: { default: null } }, parseDOM: base.parseDOM.map(r => ({ ...r, getAttrs: d => ({ ...(r.getAttrs?.(d) ?? {}), alignment: null }) })) } })

// ---- Direction: each block by its first letter, a list or table by its first item ----
const STRONG = /\p{L}/u, RTL = /[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF]/
const UI = lang === 'ar' ? 'rtl' : 'ltr'
export const directionOf = text => { const c = STRONG.exec(text)?.[0]; return c && (RTL.test(c) ? 'rtl' : 'ltr') }
const wordsOf = node => { let s = ''; node.descendants(n => { if (n.isText) s += n.text; else if (n.isBlock) s += ' ' }); return s }
function directions(doc) {
  const out = []
  const visit = (parent, base, side) => { let last = null
    parent.forEach((node, offset) => {
      const from = base + offset, set = (dir, more = {}) => out.push(Decoration.node(from, from + node.nodeSize, { dir, ...more }))
      if (node.type.name === 'code_block' || node.isLeaf) return
      if (node.isTextblock) { const dir = directionOf(wordsOf(node)) ?? (node.content.size ? null : last) ?? side ?? UI; last = dir; set(dir, side && side !== dir ? { class: 'other-side' } : {}); return }
      if (['bullet_list', 'ordered_list', 'table'].includes(node.type.name)) { const dir = side ?? directionOf(wordsOf(node.type.name === 'table' ? node : node.firstChild)) ?? last ?? UI; set(dir); visit(node, from + 1, dir); return }
      visit(node, from + 1, side)
    }) }
  visit(doc, 0, null)
  return DecorationSet.create(doc, out)
}
/** The same rule for text that is only read. */
export function directDom(root, side) {
  let last = null
  for (const el of root.children) {
    if (el.matches('p,h1,h2,h3,h4,h5,h6')) { const c = el.cloneNode(true); c.querySelectorAll('.mention,.file').forEach(m => m.remove()); el.dir = directionOf(c.textContent) ?? side ?? UI; last = el.dir; if (side && side !== el.dir) el.classList.add('other-side') }
    else if (el.matches('ul,ol,table')) { const c = (el.matches('table') ? el : el.firstElementChild ?? el).cloneNode(true); c.querySelectorAll('.mention,.file').forEach(m => m.remove()); el.dir = side ?? directionOf(c.textContent) ?? last ?? UI; directDom(el, el.dir) }
    else if (!el.matches('pre,hr,.code')) directDom(el, side)
  }
}

// ---- Pictures, audio and files in the text ----
export function fillFile(dom, src, alt) {
  const m = /^hasana:attachment\/(\d+)(?:\?size=(small|medium|full))?$/.exec(src), id = Number(m?.[1]), f = files.get(id)
  dom.className = 'file'; dom.dataset.size = m?.[2] ?? 'medium'; dom.replaceChildren()
  const name = f?.name ?? alt ?? '', add = (tag, props) => dom.appendChild(Object.assign(document.createElement(tag), props))
  if (!f) { dom.classList.add('chip'); add('span', { textContent: `🔒 ${t('private')}` }) }
  else if ('progress' in f) { dom.classList.add('chip'); add('span', { textContent: `${t('uploading')} ${name}` }); add('progress', { max: 100, value: f.progress }) }
  else if (f.type.startsWith('image/')) add('img', { src: f.url, alt: name, draggable: false })
  else if (f.type.startsWith('audio/')) { dom.classList.add('audio'); add('span', { textContent: name }); add('audio', { src: f.url, controls: true, preload: 'metadata' }) }
  else { dom.classList.add('chip'); add('span', { textContent: `📎 ${name}` }) }
}
// The name sits in a shadow root, out of the text a phone's keyboard sees: with the name in the page, a swipe on the
// delete key selected its letters and then deleted nothing (Firefox on Android with Google Keyboard).
const mentionView = $view(mention.node, () => node => {
  const { kind, id } = node.attrs, dom = document.createElement('span'), p = mentionParts(kind, id); dom.className = `mention k-${kind}${p.known ? '' : ' is-private'}`; dom.dataset.mention = `${kind}/${id}`
  const into = dom.attachShadow({ mode: 'open' }); dom.contentEditable = 'false'
  const add = (tag, text, props = {}) => into.append(Object.assign(document.createElement(tag), { textContent: text }, props))
  into.innerHTML = '<style>.vh{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%)}i{font-style:normal;font-size:.82em;margin-inline-end:3px;opacity:.75}</style>'
  add('span', `${t(kind)}: `, { className: 'vh' }); if (p.glyph) add('i', p.glyph, { ariaHidden: 'true' }); add('bdi', p.text)
  return { dom, ignoreMutation: () => true }
})
const fileView = $view(cm.imageSchema.node, () => (node, view, getPos) => {
  const dom = document.createElement('span'); dom.contentEditable = 'false'
  const draw = () => fillFile(dom, node.attrs.src, node.attrs.alt), on = e => { if (node.attrs.src.startsWith(`hasana:attachment/${e.detail}`)) draw() }
  draw(); document.addEventListener('upload', on)
  return { dom, update: n => { if (n.type !== node.type) return false; if (n.attrs.src !== node.attrs.src) { node = n; draw() } node = n; return true }, destroy: () => document.removeEventListener('upload', on), stopEvent: e => !!e.target.closest?.('audio'), ignoreMutation: () => true,
    selectNode: () => { dom.classList.add('picked'); view.dom.dispatchEvent(new CustomEvent('pick-file', { detail: { dom, getPos, node: () => node } })) }, deselectNode: () => { dom.classList.remove('picked'); view.dom.dispatchEvent(new CustomEvent('pick-file', { detail: null })) } }
})
export const LANGUAGES = ['', 'csharp', 'javascript', 'typescript', 'python', 'json', 'yaml', 'sql', 'bash', 'html', 'css', 'cpp']
const codeView = $view(cm.codeBlockSchema.node, () => (node, view, getPos) => {
  const dom = document.createElement('div'), pick = document.createElement('select'), pre = document.createElement('pre'), code = document.createElement('code')
  dom.className = 'code'; dom.dir = 'ltr'; pick.contentEditable = 'false'; pick.setAttribute('aria-label', t('language'))
  const names = new Set([...LANGUAGES, node.attrs.language]); names.forEach(l => pick.add(new Option(l || t('plain'), l))); pick.value = node.attrs.language
  pick.onchange = () => { view.dispatch(view.state.tr.setNodeAttribute(getPos(), 'language', pick.value)); view.focus() }
  pre.append(code); dom.append(pick, pre)
  return { dom, contentDOM: code, update: n => { if (n.type !== node.type) return false; node = n; pick.value = n.attrs.language; return true }, stopEvent: e => e.target === pick, ignoreMutation: m => m.type !== 'selection' && !code.contains(m.target) }
})

const drop = (list, ...out) => { const gone = new Set(out.flat()); return list.filter(p => !gone.has(p)) }
const PLAIN = new Set(['doc', 'paragraph', 'text', 'hardbreak'])
const isFormatted = doc => { let yes = false; doc.descendants(n => { if (!PLAIN.has(n.type.name) || n.marks.length) yes = true }); return yes }
const openEnd = n => n?.isTextblock && n.type.name === 'paragraph' ? 1 : 0

function pasteText(view, text, parse, literal) {
  const { state } = view, { schema } = state, lines = text.replace(/\r\n?/g, '\n').replace(/\n+$/, '')
  if (state.selection.$from.parent.type.spec.code) { view.dispatch(state.tr.insertText(lines)); return true }
  const cell = isInTable(state)
  const plain = cell ? [schema.nodes.paragraph.create(null, schema.text(lines.replace(/\s*\n\s*/g, ' ')))] : lines.split(/\n+/).map(l => schema.nodes.paragraph.create(null, l ? schema.text(l) : null))
  const { from, to } = state.selection
  const tr = closeHistory(state.tr).replaceSelection(new Slice(Fragment.from(plain), 1, 1))
  view.dispatch(tr.scrollIntoView())
  const doc = !literal && !cell && parse(text)
  if (!doc || !isFormatted(doc)) return true
  // A second step of its own, so one Undo brings back the text as it was copied.
  const next = closeHistory(view.state.tr), end = tr.mapping.map(to, 1), c = doc.content
  next.replaceRange(from, end, new Slice(c, openEnd(c.firstChild), openEnd(c.lastChild)))
  view.dispatch(next.scrollIntoView().setMeta('paste-markdown', true))
  log('paste-markdown')
  return true
}

/** An address over selected words links them; a Hasana address alone becomes a Mention, any other a link. */
function pasteAddress(view, text) {
  const url = text.trim(), { state } = view, { schema, selection: s } = state
  if (!/^https?:\/\/\S+$/.test(url) || s.$from.parent.type.spec.code) return false
  if (!s.empty) { view.dispatch(state.tr.addMark(s.from, s.to, schema.marks.link.create({ href: url }))); return true }
  const m = mentionOf(url), node = m && find(m.kind, m.id) ? schema.nodes.mention.create(m) : schema.text(url, [schema.marks.link.create({ href: url })])
  view.dispatch(state.tr.replaceSelectionWith(node, false).insertText(' ').scrollIntoView()); return true
}
/**
 * What a delete should take out, when it touches a Mention or a picture; null leaves the browser to it.
 * A swipe on the delete key selects by letters, so it can start inside a Mention, where a browser deletes nothing.
 */
function deleteRange(view, e) {
  const { state } = view, atom = n => ['mention', 'image'].includes(n?.type.name)
  const place = (node, offset, end) => {
    const at = node.nodeType === 1 ? node : node.parentElement, dom = at?.closest('.mention,.file')
    if (!view.dom.contains(at)) return null
    if (dom && view.dom.contains(dom)) { const start = view.posAtDOM(dom.parentNode, [...dom.parentNode.childNodes].indexOf(dom)); return end ? start + 1 : start }
    return view.posAtDOM(node, offset, end ? 1 : -1)
  }
  const s = getSelection(), target = e.getTargetRanges?.()[0], spans = [[state.selection.from, state.selection.to]]
  if (target) spans.push([place(target.startContainer, target.startOffset), place(target.endContainer, target.endOffset, true)])
  if (s.rangeCount && !s.isCollapsed) { const r = s.getRangeAt(0); spans.push([place(r.startContainer, r.startOffset), place(r.endContainer, r.endOffset, true)]) }
  const known = spans.filter(([a, b]) => a != null && b != null), from = Math.min(...known.map(x => x[0])), to = Math.max(...known.map(x => x[1]))
  let touches = false; if (to > from) state.doc.nodesBetween(from, to, n => { if (atom(n)) touches = true })
  log('delete', { input: e.inputType, spans, touches, inside: target?.startContainer.parentElement?.className })
  if (touches) return { from, to }
  const before = state.selection.$from.nodeBefore
  return state.selection.empty && e.inputType === 'deleteContentBackward' && atom(before) ? { from: state.selection.from - before.nodeSize, to: state.selection.from } : null
}

/** Adds chosen, dropped or pasted files: pictures and audio at the cursor, the rest under the text. */
export function addFiles(view, list, attach) {
  for (const file of list) {
    const id = upload(file, () => view.isDestroyed || view.dispatch(view.state.tr.setMeta('uploaded', true)))
    if (/^(image|audio)\//.test(file.type)) view.dispatch(view.state.tr.replaceSelectionWith(view.state.schema.nodes.image.create({ src: `hasana:attachment/${id}`, alt: file.name || 'pasted.png' }), false).scrollIntoView())
    else attach?.(id)
  }
}

export async function createEditor({ root, markdown = '', label, placeholder, onChange, onKey, attach, editable = true }) {
  let ctxOf
  const behaviour = $prose(ctx => new Plugin({
    state: { init: (_, s) => directions(s.doc), apply: (tr, old) => tr.docChanged ? directions(tr.doc) : old },
    props: {
      decorations(state) { return this.getState(state) },
      transformPastedHTML: cleanHtml,
      handleDOMEvents: {
        // Phone keyboards send no Backspace key, only this event: take a Mention out whole ourselves.
        beforeinput(view, e) {
          log('input', { input: e.inputType, data: e.data?.slice(0, 40), composing: view.composing })
          // A keyboard's own clipboard types the text in instead of pasting it.
          if (e.inputType === 'insertText' && /^https?:\/\/\S+$|\n/.test(e.data?.trim() ?? '')) { e.preventDefault(); return pasteAddress(view, e.data) || pasteText(view, e.data, ctxOf(parserCtx)) }
          if (!e.inputType.startsWith('delete') && e.inputType !== 'insertText') return false
          const range = deleteRange(view, e)
          if (range && e.inputType === 'insertText') { e.preventDefault(); view.dispatch(view.state.tr.insertText(e.data ?? '', range.from, range.to).scrollIntoView()); return true }
          if (!range) return false
          e.preventDefault(); view.dispatch(view.state.tr.delete(range.from, range.to).scrollIntoView()); return true
        },
        compositionstart: (_, e) => { log('composition', { data: e.data }); return false },
      },
      handlePaste(view, e) {
        const data = e.clipboardData, text = data.getData('text/plain'), html = data.getData('text/html'), literal = !!view.input?.shiftKey
        log('paste', { types: [...data.types], literal, html: html.slice(0, 1500), text: text.slice(0, 300) })
        const wordsInHtml = html && new DOMParser().parseFromString(html, 'text/html').body.textContent.trim()
        if (data.files.length && !wordsInHtml) { addFiles(view, data.files, attach); return true }
        if (!literal && pasteAddress(view, text)) return true
        if (!text) return false
        return literal || !html || isBareHtml(html) ? pasteText(view, text, ctxOf(parserCtx), literal) : false
      },
      handleDrop(view, e, _slice, moved) {
        if (moved || !e.dataTransfer?.files.length) return false
        e.preventDefault(); const at = view.posAtCoords({ left: e.clientX, top: e.clientY })
        if (at) view.dispatch(view.state.tr.setSelection(Selection.near(view.state.doc.resolve(at.pos))))
        addFiles(view, e.dataTransfer.files, attach); return true
      },
      attributes: state => { const empty = state.doc.childCount === 1 && state.doc.firstChild.type.name === 'paragraph' && !state.doc.firstChild.content.size; return empty ? { class: 'is-empty', 'data-placeholder': placeholder ?? '' } : {} },
    },
    // An address typed alone becomes a link once a space or Enter follows it.
    appendTransaction(trs, _old, state) {
      if (!trs.some(tr => tr.docChanged) || trs.some(tr => tr.getMeta('history$') || tr.getMeta('paste-markdown'))) return null
      const { $from, empty } = state.selection
      if (!empty || !$from.parent.isTextblock || $from.parent.type.spec.code) return null
      let block = $from.parent, start = $from.start(), text = block.textBetween(0, $from.parentOffset, null, '\ufffc'), m = /(?:^|\s)(https?:\/\/[^\s]+?)[.,،)]*\s$/u.exec(text)
      if (!text && $from.depth === 1 && $from.index(0) > 0) { block = state.doc.child($from.index(0) - 1); start = $from.before() - block.nodeSize + 1; if (block.type.name !== 'paragraph') return null; text = block.textBetween(0, block.content.size, null, '\ufffc'); m = /(?:^|\s)(https?:\/\/[^\s]+?)[.,،)]*$/u.exec(text) }
      if (!m) return null
      const at = start + m.index + m[0].indexOf(m[1]), link = state.schema.marks.link
      return state.doc.rangeHasMark(at, at + m[1].length, link) ? null : state.tr.addMark(at, at + m[1].length, link.create({ href: m[1] })).removeStoredMark(link)
    },
  }))
  const editor = await Editor.make().config(ctx => {
    ctx.set(rootCtx, root); ctx.set(defaultValueCtx, markdown)
    ctx.set(gfm.remarkGFMPlugin.options.key, { singleTilde: false })
    ctx.update(remarkStringifyOptionsCtx, o => ({ ...o, bullet: '-', rule: '-' }))
    ctx.set(editorViewOptionsCtx, { editable: () => editable, attributes: { 'aria-label': label, 'aria-multiline': 'true', class: 'rich', spellcheck: 'true', autocapitalize: 'sentences' }, scrollMargin: { top: 90, bottom: 120, left: 0, right: 0 }, scrollThreshold: { top: 90, bottom: 120, left: 0, right: 0 },
      handleKeyDown: (view, e) => { log('key', { key: e.key.length > 1 ? e.key : 'char' }); return onKey?.(view, e) || keys(view, e) },
      dispatchTransaction(tr) { const { state } = this.state.applyTransaction(tr); this.updateState(state); onChange?.(this, tr.docChanged) } })
  })
    .use(drop([...cm.schema, ...cm.commands, ...cm.keymap, ...cm.plugins], cm.remarkPreserveEmptyLinePlugin))
    .use([...gfm.schema, ...gfm.commands, ...gfm.keymap, ...gfm.plugins, ...gfm.pasteRules])
    .use(noAlign(gfm.tableCellSchema)).use(noAlign(gfm.tableHeaderSchema))
    .use(hasanaRemark).use(mention).use(history).use(mentionView).use(fileView).use(codeView).use(behaviour).create()
  ctxOf = key => editor.ctx.get(key)
  const view = ctxOf(editorViewCtx)
  // A swipe on a phone's delete key can select letters of a file's name, which is in the page. ProseMirror would move that selection off the
  // file, and a keyboard that finds its selection changed gives the swipe up. So leave such a selection alone; when
  // the delete arrives, deleteRange takes the whole file.
  const leave = e => {
    const sel = getSelection(); if (!sel.rangeCount || sel.isCollapsed || !view.dom.contains(sel.anchorNode)) return
    const inside = n => (n.nodeType === 1 ? n : n.parentElement).closest('.file')
    if (inside(sel.anchorNode) || inside(sel.focusNode)) { log('swipe-selection', { text: sel.toString().slice(0, 40) }); e.stopImmediatePropagation() }
  }
  if (editable) document.addEventListener('selectionchange', leave, true)
  return { view, destroy: () => { document.removeEventListener('selectionchange', leave, true); return editor.destroy() }, markdown: () => ctxOf(serializerCtx)(view.state.doc).trimEnd(), parse: md => ctxOf(parserCtx)(md), call: (c, p) => ctxOf(commandsCtx).call(c.key, p),
    html(md) { // stands in for the HTML the server renders
      const div = document.createElement('div'); div.append(DOMSerializer.fromSchema(ctxOf(schemaCtx)).serializeFragment(ctxOf(parserCtx)(md).content))
      div.querySelectorAll('img').forEach(i => { const s = document.createElement('span'); fillFile(s, i.getAttribute('src'), i.alt); i.replaceWith(s) })
      div.querySelectorAll('[contenteditable]').forEach(e => e.removeAttribute('contenteditable'))
      div.querySelectorAll('pre').forEach(p => { const w = document.createElement('div'); w.className = 'code'; w.dir = 'ltr'; w.append(Object.assign(document.createElement('span'), { className: 'lang', textContent: p.dataset.language || '' })); p.replaceWith(w); w.append(p) }); directDom(div)
      div.querySelectorAll('table').forEach(tb => { const w = document.createElement('div'); w.className = 'tableWrapper'; w.dir = tb.dir; tb.replaceWith(w); w.append(tb) }); return div
    } }
}

function keys(view, e) {
  const { state } = view, { selection: sel } = state
  if (e.key === 'Enter' && !e.shiftKey && !e.ctrlKey && !e.metaKey && isInTable(state)) return tableEnter(view)
  if (e.key === 'Enter' && e.shiftKey && isInTable(state)) return true
  if (e.key === 'Backspace' && sel.empty && !e.ctrlKey && !e.altKey && !e.metaKey) { const b = sel.$from.nodeBefore; if (['mention', 'image'].includes(b?.type.name)) { view.dispatch(state.tr.delete(sel.from - b.nodeSize, sel.from)); return true } }
  if ((e.ctrlKey || e.metaKey) && !e.altKey && e.shiftKey && e.code === 'KeyX') return toggleMark(state.schema.marks.strike_through)(state, view.dispatch)
  return false
}
/** A cell holds one line, so Enter goes to the cell below, and from the last row out of the table. */
function tableEnter(view) {
  const { state } = view, $f = state.selection.$from
  let d = $f.depth; while (d && !/^table_(cell|header)$/.test($f.node(d).type.name)) d--
  if (!d) return false
  const table = $f.node(d - 2), start = $f.start(d - 2), map = TableMap.get(table), below = map.nextCell($f.before(d) - start, 'vert', 1)
  if (below != null) { view.dispatch(state.tr.setSelection(Selection.near(state.doc.resolve(start + below + 1))).scrollIntoView()); return true }
  const after = $f.after(d - 2), tr = state.tr
  if (state.doc.resolve(after).nodeAfter?.type.name !== 'paragraph') tr.insert(after, state.schema.nodes.paragraph.create())
  view.dispatch(tr.setSelection(Selection.near(tr.doc.resolve(after + 1))).scrollIntoView()); return true
}

/** The + at a table's edge adds after the last row or column, wherever the cursor is. */
export function toLastCell(view) {
  const $f = view.state.selection.$from; let d = $f.depth; while ($f.node(d).type.name !== 'table') d--
  view.dispatch(view.state.tr.setSelection(Selection.near(view.state.doc.resolve($f.after(d) - 1), -1)))
}

// ---- What the bar and the / menu do ----
export function actions(ed) {
  const { view } = ed, S = () => view.state, n = S().schema.nodes, m = S().schema.marks, run = cmd => { cmd(view.state, view.dispatch, view) }
  const within = name => { const $f = S().selection.$from; for (let d = $f.depth; d > 0; d--) if ($f.node(d).type.name === name) return true; return false }
  const mark = type => () => { const { from, to, empty, $from } = S().selection; return empty ? !!type.isInSet(S().storedMarks ?? $from.marks()) : S().doc.rangeHasMark(from, to, type) }
  const heading = level => () => S().selection.$from.parent.type === n.heading && S().selection.$from.parent.attrs.level === level
  const block = (type, attrs) => () => run(setBlockType(type, attrs)), toggleHeading = l => () => heading(l)() ? block(n.paragraph)() : block(n.heading, { level: l })()
  const insert = node => { const tr = S().tr.replaceSelectionWith(node), at = tr.mapping.map(S().selection.from, -1); return { tr, at } }
  const list = (cmd, name) => () => ed.call(cmd)
  return {
    text: { run: block(n.paragraph), on: () => S().selection.$from.parent.type === n.paragraph },
    h1: { run: toggleHeading(1), on: heading(1) }, h2: { run: toggleHeading(2), on: heading(2) }, h3: { run: toggleHeading(3), on: heading(3) },
    bold: { run: () => run(toggleMark(m.strong)), on: mark(m.strong), key: 'Ctrl+B' }, italic: { run: () => run(toggleMark(m.emphasis)), on: mark(m.emphasis), key: 'Ctrl+I' }, strike: { run: () => run(toggleMark(m.strike_through)), on: mark(m.strike_through), key: 'Ctrl+Shift+X' },
    code: { run: () => run(toggleMark(m.inlineCode)), on: mark(m.inlineCode), key: 'Ctrl+E' },
    ul: { run: list(cm.toggleBulletListCommand), on: () => within('bullet_list') }, ol: { run: list(cm.toggleOrderedListCommand), on: () => within('ordered_list') }, quote: { run: list(cm.toggleBlockquoteCommand), on: () => within('blockquote') },
    codeblock: { run: () => within('code_block') ? block(n.paragraph)() : block(n.code_block)(), on: () => within('code_block') },
    hr: { run: () => { const { tr } = insert(n.hr.create()); const end = tr.selection.$to; if (!end.nodeAfter && end.parent.type === n.doc) tr.insert(end.pos, n.paragraph.create()); tr.setSelection(Selection.near(tr.doc.resolve(Math.min(tr.selection.to, tr.doc.content.size)), 1)); view.dispatch(tr.scrollIntoView()) } },
    table: { run: () => { const cells = type => [0, 1].map(() => type.createAndFill()), tbl = n.table.create(null, [n.table_header_row.create(null, cells(n.table_header)), ...[0, 1].map(() => n.table_row.create(null, cells(n.table_cell)))])
      const from = S().selection.$from, tr = S().tr; const empty = from.parent.isTextblock && !from.parent.content.size && from.depth === 1
      const at = empty ? from.before() : from.after(1); empty ? tr.replaceWith(at, from.after(), tbl) : tr.insert(at, tbl)
      if (!tr.doc.resolve(at + tbl.nodeSize).nodeAfter) tr.insert(at + tbl.nodeSize, n.paragraph.create())
      view.dispatch(tr.setSelection(Selection.near(tr.doc.resolve(at + 3))).scrollIntoView()) }, on: () => isInTable(S()) },
    undo: { run: () => run(undo) }, redo: { run: () => run(redo) },
    indent: { run: () => run(sinkListItem(n.list_item)) }, outdent: { run: () => run(liftListItem(n.list_item)) },
    rowAdd: { run: () => ed.call(gfm.addRowAfterCommand) }, colAdd: { run: () => ed.call(gfm.addColAfterCommand) },
    rowDel: { run: () => { if (!within('table_header_row')) run(deleteRow) }, off: () => within('table_header_row') }, colDel: { run: () => run(deleteColumn) }, tableDel: { run: () => run(deleteTable) },
    inTable: () => isInTable(S()), inList: () => within('list_item'),
  }
}
export { TextSelection, NodeSelection, Selection }
