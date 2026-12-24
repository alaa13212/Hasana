const WORKER = "service-worker.js";

/** How long ending push may hold up what the person does next. */
const END_MS = 2000;

const isApplePhone = () => /iPhone|iPad/.test(navigator.userAgent) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1);

const isOnHomeScreen = () => navigator.standalone === true || matchMedia("(display-mode: standalone)").matches;

/** Whether the browser can be turned on, by the names of PushAbility. */
export function readAbility() {
    if (!("serviceWorker" in navigator && "PushManager" in window && "Notification" in window))
        return isApplePhone() && !isOnHomeScreen() ? "NeedsHomeScreen" : "Unsupported";

    return { granted: "Allowed", denied: "Blocked" }[Notification.permission] ?? "Askable";
}

/** Asks the person to allow messages and registers with the browser's push service; null when either fails. */
export async function ask(publicKey) {
    return await Notification.requestPermission() === "granted" ? await register(publicKey) : null;
}

/** Registers with the browser's push service under the key, or keeps the registration made under it; null when the service refuses. */
export async function register(publicKey) {
    try {
        await navigator.serviceWorker.register(WORKER, { updateViaCache: "none" });
        const { pushManager } = await navigator.serviceWorker.ready;
        const existing = await pushManager.getSubscription();
        if (existing && keyOf(existing) === publicKey)
            return formOf(existing);

        await existing?.unsubscribe();
        return formOf(await pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: publicKey }));
    } catch (error) {
        console.warn("The browser could not register for push.", error);
        return null;
    }
}

/** The registration the browser holds; null for none. */
export async function find() {
    const held = await findHeld();
    return held && formOf(held);
}

/** Drops the registration the browser holds, if any. */
export async function end() {
    const ending = findHeld().then(held => held?.unsubscribe()).catch(() => null);
    await Promise.race([ending, new Promise(resolve => setTimeout(resolve, END_MS))]);
}

/** Calls the listener with the address of each message the person opens while this page is there to show it. */
export function watchOpened(listener) {
    const opened = event => {
        if (!event.data?.open)
            return;

        event.ports[0]?.postMessage(true);
        listener.invokeMethodAsync("OpenAsync", event.data.open);
    };
    navigator.serviceWorker?.addEventListener("message", opened);
    return {
        remove() {
            navigator.serviceWorker?.removeEventListener("message", opened);
        }
    };
}

async function findHeld() {
    const registration = await navigator.serviceWorker?.getRegistration();
    return await registration?.pushManager?.getSubscription() ?? null;
}

function formOf(held) {
    const { endpoint, keys } = held.toJSON();
    return { address: endpoint, publicKey: keys.p256dh, secret: keys.auth, hasTouch: navigator.maxTouchPoints > 1 };
}

function keyOf(held) {
    const bytes = new Uint8Array(held.options.applicationServerKey ?? []);
    return btoa(String.fromCharCode(...bytes)).replaceAll("+", "-").replaceAll("/", "_").replaceAll("=", "");
}
