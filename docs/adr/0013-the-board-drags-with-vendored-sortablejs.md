# The Board drags with vendored SortableJS

The Board moves a card between sections by drag and drop, with SortableJS (MIT) vendored at `wwwroot/js/sortable.esm.js` and loaded from there, never from a CDN. A small JS interop module hands it the cards and reports each drop to Blazor, which sends the move through the same API call as every other move. This is Hasana's first third-party runtime JavaScript, and an exception to ADR 0009's "Hasana's own Blazor components". Blazor's HTML5 drag events don't fire on most touch phones, which would break "works at phone width", and daisyUI has no drag and drop to style. Hasana has to build the part itself, or take a small library that has solved touch.

Every card also has a "Move to" menu, which chooses a section and a position. It is the keyboard and fallback path, and it calls the same API as a drop, so what a drag can do is never beyond what the menu and the API allow. The vendored file is pinned to one version and listed in `THIRD-PARTY-NOTICES.md`. Any later third-party runtime JavaScript needs its own ADR.

## Considered Options

- **Pointer events in Hasana's own interop script**: rejected; it means writing and testing touch, scrolling, auto-scroll and drop targets ourselves, which SortableJS already does.
- **Blazor's HTML5 drag events**: rejected; they don't fire on most touch phones.
- **A CDN script tag**: rejected; Hasana needs only PostgreSQL to run (ADR 0008), and an install should not call out to a third party to open a page.
