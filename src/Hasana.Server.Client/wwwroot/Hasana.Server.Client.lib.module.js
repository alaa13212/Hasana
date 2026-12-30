/** The state of an entry that took the place of the one before it, as PaneSteps.cs writes it. */
const REPLACED = "replaced";

/** Lets a component follow a menu the browser opens over the page and closes itself, as Blazor does not tell which of the two happened. */
export function afterStarted(blazor) {
    blazor.registerCustomEventType("menutoggle", {
        browserEventName: "toggle",
        createEventArgs: event => ({ isOpen: event.newState === "open" }),
    });
    document.addEventListener("click", click => followReplacing(blazor, click), true);
}

/** Has a plain click on a link that replaces a step go to its page in place of the one shown in the history, once the click has been heard. */
export function followReplacing(blazor, click) {
    const link = click.target.closest?.("a[data-replaces-step]");
    if (!link || click.button !== 0 || click.ctrlKey || click.metaKey || click.shiftKey || click.altKey)
        return;

    click.preventDefault();
    setTimeout(() => blazor.navigateTo(link.href, { replaceHistoryEntry: true, historyEntryState: REPLACED }));
}
