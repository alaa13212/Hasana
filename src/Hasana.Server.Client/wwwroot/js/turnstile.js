const SCRIPT = "https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit";

/** How long Cloudflare may take to answer before it counts as out of reach. */
const WAIT_MS = 10000;
const LOOK_MS = 100;

/** The narrowest place Turnstile's flexible widget fits. */
const FLEXIBLE_WIDTH = 300;

/** The first digits of the errors that mean the visitor failed the check, not that it is out of reach. */
const FAILED_CHECK = /^[36]/;

/** The check on the page: its widget, the token it gave, whether it waits for the visitor, and whether they failed it or it is out of reach; null for none. */
let check = null;

/** Shows the check in the element, in place of one started before. */
export async function start({ elementId, siteKey, language }) {
    end();
    const started = { widget: null, token: null, isWaiting: false, isFailed: false, isUnreachable: false };
    check = started;
    try {
        const turnstile = await load();
        const place = document.getElementById(elementId);
        if (check !== started || !place)
            return;

        started.widget = turnstile.render(place, {
            sitekey: siteKey,
            language,
            size: place.clientWidth < FLEXIBLE_WIDTH ? "compact" : "flexible",
            "response-field": false,
            callback: token => Object.assign(started, { token, isWaiting: false, isFailed: false, isUnreachable: false }),
            "expired-callback": () => started.token = null,
            "before-interactive-callback": () => started.isWaiting = true,
            "error-callback": code => {
                const isFailed = FAILED_CHECK.test(String(code));
                Object.assign(started, { token: null, isFailed, isUnreachable: !isFailed });
                console.warn("Turnstile could not check the visitor.", code);
                return true;
            }
        });
    } catch (error) {
        started.isUnreachable = true;
        console.warn("Turnstile could not be loaded.", error);
    }
}

/** What the check gave, once it has or waits for the visitor; one out of reach is started again first. */
export async function read(place) {
    if (!check || check.isUnreachable)
        start(place);

    const until = performance.now() + WAIT_MS;
    const { token, isWaiting, isFailed } = await settle(until);
    return { token, isReached: token !== null || isWaiting || isFailed };
}

/** Has the check give another token. */
export function renew() {
    if (!check?.widget)
        return;

    Object.assign(check, { token: null, isWaiting: false, isFailed: false, isUnreachable: false });
    window.turnstile.reset(check.widget);
}

export function end() {
    if (check?.widget)
        window.turnstile.remove(check.widget);

    check = null;
}

async function settle(until) {
    while (check && !(check.token || check.isWaiting || check.isFailed || check.isUnreachable) && performance.now() < until)
        await new Promise(resolve => setTimeout(resolve, LOOK_MS));

    return check ?? { token: null, isWaiting: false, isFailed: false };
}

/** Loads Turnstile unless it is there. */
async function load() {
    if (window.turnstile)
        return window.turnstile;

    const script = document.createElement("script");
    script.src = SCRIPT;
    try {
        await new Promise((resolve, reject) => {
            setTimeout(() => reject(new Error("Cloudflare did not answer in time.")), WAIT_MS);
            script.addEventListener("load", resolve);
            script.addEventListener("error", () => reject(new Error("The browser could not reach Cloudflare.")));
            document.head.append(script);
        });
        return window.turnstile;
    } catch (error) {
        script.remove();
        throw error;
    }
}
