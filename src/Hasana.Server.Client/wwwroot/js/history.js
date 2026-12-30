/** The state of an entry that took the place of the one before it, as PaneSteps.cs writes it. */
const REPLACED = "replaced";

/** What starts the state a step through the history is given, before the place it leads to, as PaneSteps.cs reads it. */
const STEP = "step:";

/** Gives the entry a step leads to the state that says so, unless a page gave it one of its own. */
function markStep(entry) {
    const given = entry?.userState;
    if (entry && (!given || given === REPLACED || given.startsWith(STEP)))
        entry.userState = `${STEP}${entry._index ?? 0}`;
}

if (history.state === null)
    history.replaceState({ _index: 0 }, "");

/**
 * Offers each step through the history as a "historystep" event before Blazor hears of it, and keeps a step from Blazor
 * when that event is cancelled. index.html runs it before Blazor, as window calls its listeners in the order they were added.
 */
window.addEventListener("popstate", event => {
    if (window.dispatchEvent(new Event("historystep", { cancelable: true })))
        markStep(event.state);
    else
        event.stopImmediatePropagation();
});
