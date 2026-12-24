# The Board drags with vendored SortableJS

The Board moves a card between sections by drag and drop, with SortableJS (MIT) vendored at `wwwroot/js/sortable.esm.js` and loaded from there, never from a CDN. A small JS interop module hands it the cards and reports each drop to Blazor, which sends the move through the same API call as every other move. This is Hasana's first third-party runtime JavaScript, and an exception to ADR 0009's "Hasana's own Blazor components". Blazor's HTML5 drag events don't fire on most touch phones, which would break "works at phone width", and daisyUI has no drag and drop to style. Hasana has to build the part itself, or take a small library that has solved touch.

The List and a task's subtasks drag the same way, by a handle on each row. The handle also takes the up and down arrow keys, which is the keyboard path, and it calls the same API as a drop. The Board's cards have no handle and no second control: an earlier "Move to" menu on each card was removed because it was clutter beside dragging. Their keyboard path is Ctrl+Up and Ctrl+Down, which move the highlighted card within its column through the same API call as a drop; whoever does not drag moves a task to another section in the List. The vendored file is pinned to one version and listed in `THIRD-PARTY-NOTICES.md`. Any later third-party runtime JavaScript needs its own ADR.

The Timeline and the Calendar view do not drag with SortableJS, which moves items between places in lists and can neither stretch a bar nor follow a pointer along days. The Timeline's bars, the project's dates in its header and the tasks of its Unscheduled panel drag, and its dependency lines are drawn, with pointer events in Hasana's own `wwwroot/js/timeline.js`; the Calendar view's tasks and those of its Unscheduled panel drag with `wwwroot/js/calendar.js`. Each is a gesture of the one press lifecycle in `wwwroot/js/dates.js`. Dates drag only on screens wide enough for panes beside the page; a drop makes the same API call as the date pickers of the Task pane or, for the project's dates, of the project page, which are the keyboard path.

## Considered Options

- **Pointer events in Hasana's own interop script**: rejected for moving cards and rows; it means writing and testing touch, scrolling, auto-scroll and drop targets ourselves, which SortableJS already does.
- **Blazor's HTML5 drag events**: rejected; they don't fire on most touch phones.
- **A CDN script tag**: rejected; Hasana needs only PostgreSQL to run (ADR 0008), and an install should not call out to a third party to open a page.
