# Rich text is Markdown with Hasana links

A task's description, and any later rich text such as comments, is stored as CommonMark Markdown with GitHub's tables, strikethrough and task lists. It is not HTML. Markdig (BSD-2-Clause) renders it on the server with raw HTML turned off, so no HTML a person or agent writes ever reaches a page. Markdig builds every tag from its syntax tree, and only `https`, `http`, `mailto` and `hasana` links survive. An image from another site renders as a link to it, so opening a task never makes the reader's browser contact a site the writer chose. Agents read and write the stored text as it is through MCP, and search indexes it without stripping tags.

Mentions and inline attachments are Markdown links with a `hasana:` address that names the item by id: `[@Sara Ali](hasana:person/42)`, `[#118 Fix login](hasana:task/118)`, `[Q1 Launch](hasana:project/7)`, `[Art](hasana:team/3)`, and `![wireframe.png](hasana:attachment/9)`. The text in brackets is only what was true when it was written. At render time Hasana shows the current name, and an item the reader cannot see shows as a private item, once Visibility exists. An address of an unknown kind, or for an item that no longer exists, renders as its bracket text. The mentions of a text are the `hasana:` links found in it when it is saved. An inline attachment renders through the attachment endpoint, which applies its own access check.

For now the editor is a Markdown text box with a toolbar that inserts the syntax, and a preview the server renders. It needs no JavaScript toolchain and no editor dependency. A WYSIWYG editor can replace it later without touching what is stored: Hasana's own, or an MIT one such as Tiptap or Milkdown.

## Considered Options

- **Sanitised HTML** (what #16 first built): rejected; the page trusts stored HTML, so one gap in the sanitiser or one write path that skips it is a stored XSS. Agents also read and write HTML poorly, and mentions would need custom attributes.
- **The editor's JSON document** (ProseMirror): rejected for now; it ties stored text to one editor, and MCP would still need Markdown both ways, so there would be two formats to keep in step.
- **Mentions by name** (`@Sara`): rejected; names change and repeat, and an id survives both.
