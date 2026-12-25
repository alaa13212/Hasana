const SCRIPT = "https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit";

/** How long Cloudflare may take to answer before it counts as out of reach. */
const WAIT_MS = 10000;
const LOOK_MS = 100;

/** The narrowest place Turnstile's flexible widget fits. */
const FLEXIBLE_WIDTH = 300;

/** The errors that mean the visitor failed the check or let it time out, not that it is out of reach. */
const FAILED_CHECK = /^(3|6|1106)/;

/** The errors that mean Cloudflare refuses the site key: it is wrong, unknown, disabled or not for this host. */
const REFUSED_SITE_KEY = ["110100", "110110", "110200", "400020", "400021", "400070"];

/** What a check has given before Cloudflare answers. */
const UNANSWERED = { token: null, isWaiting: false, isFailed: false, isUnreachable: false, isSiteKeyRefused: false };

/** The check on the page: its widget, the token it gave, whether it waits for the visitor, whether they failed it or it is out of reach, and whether its site key is refused; null for none. */
let check = null;

/** Shows the check in the element, in place of one started before. */
export async function start({ elementId, siteKey, language }) {
    end();
    const started = { widget: null, ...UNANSWERED };
    check = started;
    try {
        const turnstile = await load();
        const place = document.getElementById(elementId);
        if (check !== started || !place)
            return;

        started.widget = render(turnstile, started, place, {
            sitekey: siteKey,
            language,
            size: place.clientWidth < FLEXIBLE_WIDTH ? "compact" : "flexible",
            "response-field": false,
            callback: token => Object.assign(started, UNANSWERED, { token }),
            "expired-callback": () => started.token = null,
            "before-interactive-callback": () => started.isWaiting = true,
            "error-callback": code => {
                const isFailed = FAILED_CHECK.test(String(code));
                Object.assign(started, { token: null, isFailed, isUnreachable: !isFailed, isSiteKeyRefused: REFUSED_SITE_KEY.includes(String(code)) });
                console.warn("Turnstile could not check the visitor.", code);
                return true;
            }
        });
    } catch (error) {
        started.isUnreachable = true;
        console.warn("Turnstile could not be loaded.", error);
    }
}

/** Turnstile's widget in the place; null when it refuses to make one, as it does for a site key that is not formed as one. */
function render(turnstile, started, place, options) {
    try {
        return turnstile.render(place, options);
    } catch (error) {
        Object.assign(started, { isUnreachable: true, isSiteKeyRefused: true });
        console.warn("Turnstile refused the site key.", error);
        return null;
    }
}

/** What the check gave, once it has or waits for the visitor; one out of reach is started again first. */
export async function read(place) {
    if (!check || check.isUnreachable)
        start(place);

    const until = performance.now() + WAIT_MS;
    const { token, isWaiting, isFailed, isSiteKeyRefused } = await settle(until);
    const isShown = token !== null || isWaiting;
    return { token, isReached: isShown || isFailed, isSiteKeyAccepted: isShown || (isSiteKeyRefused ? false : null) };
}

/** Has the check give another token. */
export function renew() {
    if (!check?.widget)
        return;

    Object.assign(check, UNANSWERED);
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

    return check ?? UNANSWERED;
}

/** Loads Turnstile unless it is there. */
async function load() {
    if (window.turnstile?.render)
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
