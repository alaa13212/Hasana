# The rich text editor is Milkdown, bundled during the build

Rich text is written in Milkdown (MIT), an editor on ProseMirror and remark that shows formatted text and reads and writes the Markdown that ADR 0012 stores. Hasana uses its kit, not its ready-made interface: the bar, the `@` and `/` menus, the Mention node, the direction of each paragraph and the picture sizes are Hasana's own. It is Hasana's second third-party runtime JavaScript, after SortableJS (ADR 0013), and is served by Hasana itself, never from a CDN.

Milkdown has no ready file to copy as SortableJS has. Its packages are joined by esbuild during the build, at pinned and checksum-verified versions, and the result is not committed. This is an exception to "no Node.js" in ADR 0009: the Docker build and every contributor may need Node.js for this one file. The bundled packages are listed in `THIRD-PARTY-NOTICES.md`.

No formatted editor returns Markdown byte for byte. The first edit of a text may change its spacing and marks, which we accept. A text the editor would lose something from opens in the Markdown text box instead, and opening a text without changing it saves nothing.

A prototype confirmed the choice on an Android phone and a computer, with Arabic and English. It was not tried on an iPhone, which must happen before the first release. Milkdown reads slightly more Markdown than our server and turns typed marks into formatting, so Hasana leaves out those parts, and the editor and the server must keep to one set of rules for Markdown and for direction.

## Considered Options

- **The text box with an @ menu**: rejected; it is lossless, smallest and safest on phones, but people keep seeing Markdown marks, and pictures only in a preview.
- **Tiptap** (MIT): the second choice; it sets text direction by itself and is better documented, but its Markdown support is an early release and changed more of the text in our test.
- **Lexical**, **Toast UI Editor**: rejected; both broke or deleted Mentions, and Toast UI is no longer supported.
- **Committing the bundled file, checked by CI**: rejected by the owner, in favour of building it with the image. It would have kept Node.js out of contributors' builds.
