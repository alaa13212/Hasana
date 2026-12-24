/** Lets a component follow a menu the browser opens over the page and closes itself, as Blazor does not tell which of the two happened. */
export function afterStarted(blazor) {
    blazor.registerCustomEventType("menutoggle", {
        browserEventName: "toggle",
        createEventArgs: event => ({ isOpen: event.newState === "open" }),
    });
}
