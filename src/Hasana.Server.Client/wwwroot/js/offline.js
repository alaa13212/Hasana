/** What this page does while there is no connection: what needs one stays off and says why; and how it learns of a new version of Hasana. */

const WORKER = "service-worker.js";
const CHECK_MS = 60 * 60 * 1000;

/** How long a version that is all here has to take over by itself. */
const TAKE_OVER_MS = 1000;

/** What a person can operate. */
const CONTROLS = "button, input, select, textarea, summary, [role=button], [role=menuitem], [role=checkbox], [role=switch], [contenteditable=true], a[href]";

/** What goes on without a connection: moving around, folding, closing, and everything in a part of the page marked so. */
const ALLOWED = [
    "[data-works-offline]", "[data-works-offline] *", "a[href]:not(.attachment-name, [href*='/api/'], [download])", "[command=close]", ".modal-backdrop *", ".drawer-toggle", ".drawer-overlay",
    ".section-heading .expand-button, .my-task-fold-button, .inbox-fold", "[data-pane-close]", "[aria-haspopup=menu]", "#account-shortcuts",
].join();

const BLOCKED_EVENTS = ["click", "beforeinput", "submit", "change", "pointerdown", "mousedown", "touchstart", "dragstart", "drop", "paste"];

let reason = null;

/** Calls the listener when the browser's network comes or goes, when the person tries what is off, when a hidden page is seen again, and when a newer version of Hasana is ready. */
export function watch(listener) {
    const moved = () => listener.invokeMethodAsync("NetworkChangedAsync");
    const blocked = event => block(event, listener);
    const told = event => event.data?.newest && tellVersion(listener);
    const shown = () => {
        if (isHidden())
            return;

        listener.invokeMethodAsync("SeenAsync");
        check(listener);
    };
    window.addEventListener("online", moved);
    window.addEventListener("offline", moved);
    BLOCKED_EVENTS.forEach(name => window.addEventListener(name, blocked, { capture: true, passive: false }));
    window.addEventListener("focusin", mark, true);
    window.addEventListener("pointerover", mark, true);
    navigator.serviceWorker?.addEventListener("message", told);
    document.addEventListener("visibilitychange", shown);
    const hourly = setInterval(() => check(listener), CHECK_MS);
    keepApp(listener);
    return {
        remove() {
            window.removeEventListener("online", moved);
            window.removeEventListener("offline", moved);
            BLOCKED_EVENTS.forEach(name => window.removeEventListener(name, blocked, true));
            window.removeEventListener("focusin", mark, true);
            window.removeEventListener("pointerover", mark, true);
            navigator.serviceWorker?.removeEventListener("message", told);
            document.removeEventListener("visibilitychange", shown);
            clearInterval(hourly);
            turn(null);
        }
    };
}

/** Turns off what needs a connection for the reason given, or on again for null. */
export function turn(words) {
    reason = words;
    document.documentElement.toggleAttribute("data-offline", words !== null);
    if (words === null)
        document.querySelectorAll("[data-off]").forEach(unmark);
}

/** Whether nobody can see the page, as in a tab behind another one. */
export function isHidden() {
    return document.visibilityState === "hidden";
}

/** Whether the control goes on without a connection. */
export function isAllowed(control) {
    return control.matches(ALLOWED) && !control.closest("[data-needs-connection]");
}

function controlOf(event) {
    const target = event.target instanceof Element ? event.target : null;
    return target?.closest(CONTROLS) ?? target?.closest("label")?.control ?? null;
}

function block(event, listener) {
    if (reason === null)
        return;

    const control = controlOf(event);
    const isPress = event.type === "pointerdown" || event.type === "touchstart" || event.type === "mousedown";
    if (control ? isAllowed(control) : event.type === "click" || (isPress && event.target.closest?.("[data-works-offline]")))
        return;

    event.stopImmediatePropagation();
    if (event.cancelable && !(isPress && !control?.matches("select")))
        event.preventDefault();

    if (event.type === "click" || event.type === "beforeinput" || (event.type === "mousedown" && control?.matches("select")))
        listener.invokeMethodAsync("BlockedAsync");
}

/** Says of the control reached that it is off, and why. */
function mark(event) {
    const control = reason === null ? null : controlOf(event);
    if (!control || control.dataset.off !== undefined || isAllowed(control))
        return;

    control.dataset.off = JSON.stringify([control.getAttribute("aria-disabled"), control.getAttribute("title")]);
    control.setAttribute("aria-disabled", "true");
    control.title = reason;
}

function unmark(control) {
    const [disabled, title] = JSON.parse(control.dataset.off);
    delete control.dataset.off;
    set(control, "aria-disabled", disabled);
    set(control, "title", title);
}

function set(control, name, value) {
    if (value === null)
        control.removeAttribute(name);
    else
        control.setAttribute(name, value);
}

/** Has the browser keep the app on this device. */
async function keepApp(listener) {
    try {
        const registration = await navigator.serviceWorker?.register(WORKER, { updateViaCache: "none" });
        registration?.addEventListener("updatefound", () => followInstall(registration));
        followInstall(registration);
        await navigator.serviceWorker?.ready;
        await tellVersion(listener);
    } catch (error) {
        console.warn("The browser could not store Hasana on this device.", error);
    }
}

/** Has a version that is all here, and still waits for the one before, take over. */
function followInstall(registration) {
    const takeOver = () => setTimeout(() => registration.waiting?.postMessage({ ask: "take over" }), TAKE_OVER_MS);
    registration?.installing?.addEventListener("statechange", takeOver);
    if (registration?.waiting)
        takeOver();
}

async function check(listener) {
    try {
        await (await navigator.serviceWorker?.getRegistration())?.update();
        await tellVersion(listener);
    } catch {
        return;
    }
}

/** Asks whether the version kept on this device is newer than the one this page opened with. */
async function tellVersion(listener) {
    const worker = navigator.serviceWorker?.controller;
    if (!worker)
        return;

    const { own, newest } = await new Promise(resolve => {
        const { port1, port2 } = new MessageChannel();
        port1.onmessage = event => resolve(event.data);
        worker.postMessage({ ask: "version" }, [port2]);
    });
    if (own !== newest)
        await listener.invokeMethodAsync("VersionReadyAsync");
}
