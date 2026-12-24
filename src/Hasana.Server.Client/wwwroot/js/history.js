/**
 * Offers each step through the history as a "historystep" event before Blazor hears of it, and keeps a step from Blazor
 * when that event is cancelled. index.html runs it before Blazor, as window calls its listeners in the order they were added.
 */
window.addEventListener("popstate", event => {
    if (!window.dispatchEvent(new Event("historystep", { cancelable: true })))
        event.stopImmediatePropagation();
});
