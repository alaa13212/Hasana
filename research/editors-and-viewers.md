# Rich text editors and file viewers

Research for ticket 357, checked 22 December 2026. Findings only; a later ticket makes the choice.

"Measured" marks a result from my own local run (Node 24, jsdom, .NET 11 on one Windows machine). Treat timings as rough. Versions, licences and dates come from the npm and NuGet registries and are linked at each package.

## The short answer

- No WYSIWYG editor tested here gives a byte-for-byte Markdown round trip. They read the Markdown into a tree and write it out again, so spacing, bullet marks and escapes change. Only editors that edit the Markdown text itself (a text box, OverType, CodeMirror) are lossless by design.
- Tiptap, Milkdown and Toast UI all **deleted** a mention with empty brackets, `[](hasana:task/119)`, which is the form ADR 0012 stores. Lexical damaged it. ADR 0012 fills the brackets with names before an editor sees them, but any path that misses that step loses mentions. A small custom mention node fixed it in both Tiptap and Milkdown (measured).
- Tiptap and Milkdown need a bundler run once to make a file to vendor. OverType, highlight.js and PhotoSwipe ship ready files, like SortableJS does.
- Hasana already serves uploads safely for what it shows today. Code and CSV can be shown safely as text the server reads and the page draws, without ever serving them as pages.

## What Hasana has now

Read from the repository, to know what a library must add:

- The editor is a `<textarea>` with a toolbar (`src/Hasana.Server.Client/wwwroot/js/textarea.js`). Mentions come from two dropdowns (`MentionPicker.razor`), not from typing `@`.
- The attachment endpoint sends `nosniff`, a Content-Security-Policy and range support. File types come from an allow list of extensions; everything else, including `.cs`, `.csv`, `.html` and `.svg`, is an `application/octet-stream` download with `default-src 'none'; sandbox` (`AttachmentEndpointExtensions.cs`, `AttachmentMedia.cs`).
- PDF is the one type with no policy header.
- With S3 or Azure storage the endpoint redirects to a signed link on the storage host, valid for 60 minutes (`AttachmentDownload.cs`).
- A video put in the text with `![...]` renders as a link, not a player (`MentionExtension.cs`).
- I found no Content-Security-Policy on Hasana's own pages, only on files and logos.

## Part 1: editors

### Round trip test (measured)

One sample held headings, marks, both hard-break styles, mentions with and without text, block and inline `hasana:` images, nested task lists, both bullet marks, a list starting at 3, a table with alignment and an escaped pipe, Arabic, raw HTML, a bare URL and a reference link. Each editor loaded it and wrote it back with no typing.

| | Tiptap 3.35.3 | Milkdown 7.26.1 | Lexical 0.54.0 | Toast UI 3.2.3 |
|---|---|---|---|---|
| Mention with text | kept | kept | kept | kept |
| Mention with empty brackets | **deleted** | **deleted** | **broken** (`[&#93;(`) | **deleted** |
| Same, with a small custom node | kept | kept | not tried | not tried |
| Block `hasana:` image | kept | kept | kept as text | kept |
| Task list, nested | kept | kept | kept, indent doubled | kept, `-` became `*` |
| Table | kept, columns re-padded, extra blank lines | kept, columns re-padded | not a table without extra code; `a \| b` lost its escape | kept |
| Strikethrough | kept | kept | kept | kept |
| Bullets `*` | became `-` | kept | kept | kept |
| Hard break `\` | became two spaces | kept | kept | **lost**, words joined |
| Rule `---` | kept | became `***` | kept | became `***` |
| Bare URL | became `[url](url)` | became `<url>` | kept | kept |
| Raw HTML `<b>` | became `**bold**` | kept as is | escaped | kept |
| Reference link | made inline | made inline | broken | escaped, broken |
| Second pass same as first | yes | yes | yes | **no** |

Limits of the test: Lexical was run with its stock `TRANSFORMERS` plus the check list, headless. Toast UI was switched to WYSIWYG and back. No browser typing was tested.

CodeMirror, OverType, EasyMDE and a plain text box hold the Markdown string itself, so there is nothing to convert. OverType draws a styled preview under a real textarea ([README](https://github.com/panphora/overtype#readme)).

### Comparison

Sizes are minified, then gzip. "Bundle" sizes are my own esbuild bundles of the parts Hasana would need, without CSS.

| Editor | Licence, latest | Lossless | Mentions | Images in place | Right to left | Phone | Size | Vendoring |
|---|---|---|---|---|---|---|---|---|
| Today's text box plus [text-expander-element](https://github.com/github/text-expander-element) 2.9.4 | MIT | Yes | `@` and `#` menu; you supply the options | No, preview only | Browser's own; `dir="auto"` works per paragraph | Native | 26 KB / 8 KB with [markdown-toolbar-element](https://github.com/github/markdown-toolbar-element) | Its npm package has a ready `dist/bundle.js` |
| [OverType](https://github.com/panphora/overtype) 2.9.0 | MIT | Yes | Not built in; a [documented recipe](https://github.com/panphora/overtype/blob/main/docs/AUTOCOMPLETE.md) | No, by design | One direction for the whole editor | Native textarea | 158 KB / 44 KB | Ready ESM file |
| [CodeMirror 6](https://codemirror.net/) with Markdown | MIT | Yes | Autocomplete module | Possible with widgets you write | Built for mixed text | Own engine, native selection | 540 KB / 184 KB bundle | Bundler needed |
| [Milkdown](https://github.com/Milkdown/milkdown) 7.26.1 (kit) | MIT | Near, normalises | Build on the slash plugin | Yes | CSS or `dir`, untested by its authors | ProseMirror | 571 KB / 180 KB bundle | Bundler needed |
| Milkdown Crepe 7.26.1 | MIT | As above | As above | Yes | As above | As above | 3.2 MB / 1.05 MB bundle | Bundler needed |
| [Tiptap](https://github.com/ueberdosis/tiptap) 3.35.3 with `@tiptap/markdown` | MIT | Near, most changes | [Mention](https://tiptap.dev/docs/editor/extensions/nodes/mention) extension; you draw the menu | Yes | [`textDirection: 'auto'`](https://tiptap.dev/docs/editor/api/editor) | ProseMirror, many open Android bugs | 552 KB / 176 KB bundle | Bundler needed |
| [Lexical](https://github.com/meta/lexical) 0.54.0 | MIT | Weakest on mentions and tables | Write it | Write it | Not checked | Not checked | 567 KB / 188 KB bundle | Bundler needed |

Ruled out:

- **Toast UI Editor**: [npm](https://www.npmjs.com/package/@toast-ui/editor) marks it "Package no longer supported" and its [repository](https://github.com/nhn/tui.editor) is archived. Its round trip also failed.
- **BlockNote**: [MPL-2.0](https://www.npmjs.com/package/@blocknote/core), not MIT, and it is built around its own block model.
- **CKEditor 5**: licence is ["SEE LICENSE IN LICENSE.md"](https://www.npmjs.com/package/ckeditor5), not a plain permissive one.
- **MDXEditor**, **react-md-editor**, **Carta**: need React or Svelte ([MDXEditor](https://www.npmjs.com/package/@mdxeditor/editor), [react-md-editor](https://www.npmjs.com/package/@uiw/react-md-editor), [Carta](https://www.npmjs.com/package/carta-md)).
- **Quill** ([npm](https://www.npmjs.com/package/quill)): its document format is its own Delta, not Markdown.
- **EasyMDE** 2.21.0: [depends on CodeMirror 5](https://github.com/Ionaru/easy-markdown-editor), 327 KB / 107 KB, with one `ltr` or `rtl` direction for the editor. It gives nothing over the options above.
- **TinyMDE** ([README](https://github.com/jefago/tiny-markdown-editor#readme)): small (71 KB / 21 KB, MIT) but its README does not mention tables, task lists, right to left or accessibility.
- **Vditor** ([npm](https://www.npmjs.com/package/vditor)): MIT, but its `dist` folder is 24 MB. Not tested further.

### Notes on each serious candidate

**Text box plus GitHub's elements.** `text-expander` fires an event with the typed text, takes back a list, and lets the page set the inserted value ([README](https://github.com/github/text-expander-element#usage)). That fits a server search that returns `[@Sara Ali](hasana:person/42)`. Its shipped code sets combobox roles, `aria-activedescendant` and `aria-expanded` on the text box and tracks IME composition, which is the pattern the [WAI-ARIA guide](https://www.w3.org/WAI/ARIA/apg/patterns/combobox/) describes. MDN says that for a textarea with `dir="auto"` the direction is [worked out for each paragraph](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/dir), so an Arabic paragraph and an English one each align correctly. The toolbar element duplicates what Hasana has and has had no release since [March 2024](https://www.npmjs.com/package/@github/markdown-toolbar-element); only the expander adds something. Weak point: people still see Markdown syntax, and long `hasana:` links are noisy in a text box.

**OverType.** One file, no build. Its own [limitations](https://github.com/panphora/overtype#limitations) say images are never drawn, syntax stays visible and all text has one size. For direction it takes `ltr`, `rtl` or `auto`, but its `auto` follows the page around it and [does not look at the text](https://github.com/panphora/overtype#writing-direction). That is weaker than a plain text box for mixed text. Arabic also needs its `proportional` option. Its autocomplete is a recipe to copy; the recipe sets `aria-selected`, and the project says full combobox semantics are more than it wants to own.

**CodeMirror 6.** Its site lists [bidirectional text, mobile and accessibility](https://codemirror.net/) as features and has a page on [isolating mixed-direction syntax](https://codemirror.net/examples/bidi/), useful for Arabic names next to `hasana:task/118`. Its shipped code turns off spelling check, autocorrect and autocapitalise by default, which must be reversed for prose on phones. Android TalkBack moving by line is an [open bug](https://github.com/codemirror/dev/issues/1556). Browsers [cannot load its modules without a bundler](https://codemirror.net/docs/guide/). The GitHub copy of the source is archived; npm now points to [code.haverbeke.berlin](https://www.npmjs.com/package/@codemirror/view), and releases continue.

**Milkdown.** Built on ProseMirror and remark, so its Markdown handling was the closest of the WYSIWYG set: most changes were cosmetic. A mention node took about ten lines (measured). Autocomplete is built from the [slash plugin](https://milkdown.dev/docs/api/plugin-slash), whose trigger can be changed from `/`. On right to left, the project's answer to a [bidirectional text request](https://github.com/Milkdown/milkdown/issues/1438) is a link to a ProseMirror thread. There the author says CSS `direction` "should just work" but that it ["hasn't been rigorously tested yet"](https://discuss.prosemirror.net/t/does-prosemirror-support-rtl-languages-editing/1318). Only 23 issues and pull requests are open. Crepe, the ready-made interface, is about six times larger, so the kit plus Hasana's own toolbar fits better.

**Tiptap.** The fullest documentation of the set. `textDirection: 'auto'` put `dir="auto"` on every paragraph, cell and list item (measured), the best direction support of the WYSIWYG set. But its Markdown extension is described by Tiptap as an ["early release"](https://tiptap.dev/docs/editor/markdown) with edge cases, and table cells may hold only one child node. Open bugs include [`&` in links breaking after a round trip](https://github.com/ueberdosis/tiptap/issues/8468), [bold lost in some positions](https://github.com/ueberdosis/tiptap/issues/8958), [consecutive hard breaks lost](https://github.com/ueberdosis/tiptap/issues/8478) and [slow parsing of long texts](https://github.com/ueberdosis/tiptap/issues/8458). On Android, [mentions](https://github.com/ueberdosis/tiptap/issues/4947), [deleting task items](https://github.com/ueberdosis/tiptap/issues/4114) and [Enter removing a word](https://github.com/ueberdosis/tiptap/issues/4022) are open. The [accessibility guide](https://tiptap.dev/docs/guides/accessibility) leaves menus and roles to the app.

**Android and ProseMirror.** Milkdown and Tiptap share ProseMirror, which has its own open Android bugs, such as [Enter deleting earlier content](https://github.com/ProseMirror/prosemirror/issues/1268). Fewer reports against Milkdown may only mean fewer users.

**Images and video in place.** In any WYSIWYG, Hasana must map `hasana:attachment/9` to the attachment address when drawing, while saving the original link. Tiptap's image extension [only displays, it does not upload](https://tiptap.dev/docs/editor/extensions/nodes/image). Markdown has no video syntax, so `![clip.mp4](hasana:attachment/9)` must be drawn as `<video>` by custom code in every candidate, and in the server renderer. With a text box, the same result comes from a live server-rendered preview.

### Vendoring without a build step

- Tiptap, Milkdown, Lexical and CodeMirror publish modules that import other packages by bare name. They need bundling. Tiptap's [no-build route](https://tiptap.dev/docs/editor/getting-started/install/vanilla-javascript) uses jsDelivr, which ADR 0013 rules out.
- A maintainer can run [esbuild](https://esbuild.github.io/getting-started/) once per version and commit one file, so contributors and the Docker build need no Node.js. The bundle must then be rebuilt on each security update, all bundled packages' licences listed in the notices file, and the exact inputs pinned so others can reproduce it. This is a bigger promise than copying `sortable.esm.js`.
- Blazor must not manage the DOM inside the editor. Microsoft says to change the DOM with JavaScript [only where the object does not interact with Blazor](https://learn.microsoft.com/en-us/aspnet/core/blazor/javascript-interoperability/), and to clean up with a `MutationObserver`.
- ADR 0013 requires a new ADR for any added third-party runtime JavaScript.

### Editor shortlist

1. **Text box, plus `text-expander-element`** for `@` and `#`. Lossless, native phone typing, per-paragraph direction, 8 KB. No WYSIWYG.
2. **Milkdown kit** (not Crepe) if WYSIWYG is wanted: cleanest Markdown, but needs a vendored bundle, our own mention node and right to left testing.
3. **Tiptap** if direction support and documentation matter more than Markdown fidelity today.

CodeMirror 6 is a fallback for a richer source editor; it would also serve as a code viewer. For either WYSIWYG, ship a source mode, and guard against silent loss: compare the set of `hasana:` links before and after loading, and do not write back text the person did not change.

## Part 2: viewers

### Code highlighting

| Option | Licence | Where | Size | Languages | Measured, 1 MB of C# | Notes |
|---|---|---|---|---|---|---|
| [highlight.js](https://github.com/highlightjs/highlight.js) 11.13.0 | BSD-3-Clause | Browser | 137 KB / 46 KB | 36 in the ready file, [over 180](https://github.com/highlightjs/highlight.js#supported-languages) in all | 0.35 s, 5.9 MB HTML | Ready ESM file with each language apart; can run in a [web worker](https://github.com/highlightjs/highlight.js#using-web-workers); [no line numbers by choice](https://highlightjs.readthedocs.io/en/latest/line-numbers.html) |
| [Prism](https://github.com/PrismJS/prism) 1.30.0 | MIT | Browser | 58 KB / 17 KB for the default file | More by add-on | Not run | v1 takes [only security fixes](https://github.com/PrismJS/prism/blob/v2/README.md) while v2 is built |
| [Shiki](https://shiki.style/guide/install) 4.7.0 | MIT | Browser or Node | 10.8 MB / 1.8 MB if fully bundled | Many | Not run | Loads WebAssembly and grammars on demand; needs bundling and pruning |
| [TextMateSharp](https://github.com/danipen/TextMateSharp) 3.0.2 | MIT | .NET server or WebAssembly | About 9.6 MB of DLLs | 50+ by its README | 0.93 s | Fully managed since 3.0, no native library; VS Code grammars; gives tokens per line, so line numbers and paging are easy; we write the HTML |
| [ColorCode](https://www.nuget.org/packages/ColorCode.HTML) 2.0.15 | MIT | .NET | 146 KB of DLLs | 24, no Go, Rust, YAML or Bash | 0.57 s | Writes CSS-class HTML; repository last pushed [May 2024](https://github.com/CommunityToolkit/ColorCode-Universal) |
| CodeMirror 6 read-only | MIT | Browser | See above | Per-language packages | Not run | Draws only the visible lines, so large files work well |

Both highlight.js and ColorCode escaped an `<img onerror>` sample correctly (measured). highlight.js output grows the page about six times: 5 MB of code gave 30 MB of HTML and 705,000 elements. The limit for large files is the browser drawing them, not the highlighting. The file-size cap matters more than the library.

### CSV as a table

| Option | Licence | Where | Size | Notes |
|---|---|---|---|---|
| [Sep](https://github.com/nietras/Sep) 0.19.0 | MIT | .NET | One package | Fast, streaming, trimmable; unescaping quotes is off unless asked for |
| [CsvHelper](https://github.com/JoshClose/CsvHelper) 34.1.0 | MS-PL or Apache-2.0, pick one | .NET | One package | Most used; choose Apache-2.0 for the notices |
| [Papa Parse](https://www.papaparse.com/docs) 5.7.2 | MIT | Browser | 19 KB / 7 KB | Worker, chunk and preview options; 4.8 MB with quotes and Arabic in 0.13 s (measured) |

Reading on the server lets the page fetch rows in slices. Blazor's own [`Virtualize`](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/virtualization) with `ItemsProvider` asks only for visible rows, so no grid library is needed. Set `dir="auto"` on each cell. It also avoids a storage problem: with S3 or Azure a browser `fetch` follows the redirect to another host, which works only if the bucket sends [CORS](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CORS) headers. A new server read path would be needed for text previews on those stores.

### Photos and video

| Option | Licence | Size | Notes |
|---|---|---|---|
| Native [`<dialog>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dialog) and `<img>` | None needed | 0 | Modal, Esc to close, rest of page inert; no pinch zoom inside the dialog or swipe unless we write them |
| [PhotoSwipe](https://photoswipe.com/) 5.4.4 | MIT | About 69 KB / 21 KB | Swipe, zoom, [focus trap and return](https://photoswipe.com/options/); ready ESM files; must be told [each image's width and height](https://photoswipe.com/getting-started/) first, and is "not designed to display very large images"; [mainly for photos](https://photoswipe.com/custom-content/), so video is custom work; last release May 2024 |
| Native [`<video controls>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/video) | None needed | 0 | Use `preload="metadata"` and `playsinline`; seeking uses [range requests](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/Range_requests), which the endpoint supports |
| [Plyr](https://www.npmjs.com/package/plyr) 3.8.5 | MIT | Not measured | Ruled out: npm marks it deprecated, security updates only |
| [Video.js](https://www.npmjs.com/package/video.js) 10 | Apache-2.0 | Not measured | Only worth it for streaming formats or a custom look |

Other points: MDN says QuickTime `.mov` is [mostly an Apple format](https://developer.mozilla.org/en-US/docs/Web/Media/Guides/Formats/Containers#quicktime), so iPhone clips may not play everywhere; always keep a download link. Hasana does not store image sizes or make thumbnails as far as I saw, so a photo strip downloads full files. PhotoSwipe would need the sizes.

### Large files

- Cap text previews by bytes read, not by the file's own claim, and say "showing the first part" with a download link. My timings suggest highlighting up to a few hundred KB, plain text above that, and virtual rows for long files. These numbers are a judgement, not from a source.
- Highlight per line on the server, or in a web worker in the browser, so typing and scrolling do not freeze.
- Give the server work a time and size limit. OWASP asks for [time, memory and output limits](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Document_and_Media_Rendering_Cheat_Sheet.html) when rendering untrusted files on the server.
- Video needs only range requests. A signed link lasts 60 minutes, so a long or paused video on S3 or Azure may fail to seek later.

### Security of showing uploads on the app's origin

What the sources say:

- Google's guidance: images, downloads and other inactive content [can now be served safely without a separate domain](https://web.dev/articles/securely-hosting-user-data) if the type is a known safe one and `nosniff` is set. Active content, such as HTML or SVG opened as a page, needs an isolated domain.
- With `nosniff`, a browser [will not treat `text/plain` as HTML](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/X-Content-Type-Options) even if it holds markup.
- OWASP says uploaded `Content-Type` [cannot be trusted](https://cheatsheetseries.owasp.org/cheatsheets/File_Upload_Cheat_Sheet.html), and lists a different host as the strongest storage choice. Hasana takes the type from its own list, which matches the first point.
- The CSP [`sandbox`](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Content-Security-Policy/sandbox) header stops scripts and gives the file its own origin. MDN warns against [`allow-scripts` with `allow-same-origin`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe#sandbox), which undoes the sandbox.
- Script in an SVG is off when it is shown [through `<img>`](https://developer.mozilla.org/en-US/docs/Web/SVG/Guides/SVG_as_an_image) but not when it is opened directly.
- A sandbox [can block the built-in PDF viewer](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe#sandbox), which MDN says already sandboxes active content. This supports leaving the PDF without the sandbox policy.
- Text should be set with [`textContent`, not `innerHTML`](https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html).
- [CSV injection](https://owasp.org/www-community/attacks/CSV_Injection) is about spreadsheet programs running formulas. It is not a risk of an HTML table, but it is one for files people download and open.

What follows for Hasana (my reading):

- Keep `.cs`, `.csv`, `.html`, `.svg` and the rest as sandboxed downloads. Do not add them to the "opened" list. The viewer gets the text through an API that applies the same access and malware checks, and draws it as text nodes in Blazor.
- Prefer highlighters that return tokens (TextMateSharp). If a library returns HTML, its escaping becomes part of the security boundary; a page-wide Content-Security-Policy would be a second layer, and Hasana has none that I found.
- Show HTML files as source only. Allow SVG previews only through `<img>`, with the file address still sandboxed.
- A separate file domain gives the most protection, but adds a DNS name and certificate to each install, which cuts against ADR 0008's simple setup. It is not needed unless Hasana runs uploaded HTML.

### Viewer shortlist

1. **Code**: TextMateSharp on the server (no new JavaScript, per-line tokens, adds about 9.6 MB), or highlight.js vendored (46 KB, one ready file, HTML output). Decide by image size against client script.
2. **CSV**: Sep or CsvHelper on the server with Blazor's `Virtualize`. Papa Parse only if reading must happen in the browser.
3. **Photos and video**: native `<dialog>`, `<img>` and `<video>` first; PhotoSwipe if swipe and pinch zoom are wanted, once image sizes are stored.

## Where sources are silent

- I found no editor that publishes a list of which Markdown survives a round trip, so the table above rests on one sample.
- I found no WCAG conformance report in the pages read. Real screen readers were not tested.
- Milkdown and ProseMirror offer no tested claim for Arabic. I found nothing on how a mention menu behaves in a right to left page. This needs a prototype.
- Phone keyboard quality is known only from bug reports, and OverType's "perfect native" mobile claim is its own. Needs a test on real Android and iOS phones with an Arabic keyboard.
- I found nothing in the editor pages read about use from Blazor.
- The highlighter and CSV pages read give no safe file-size limit for a browser.
- The sources read do not say whether a browser seeking in a video asks the first address again or the redirected one, which decides if expired signed links break playback.
- Video.js 10, Lexical's phone and direction support, and HEIC photos were not researched in depth.
