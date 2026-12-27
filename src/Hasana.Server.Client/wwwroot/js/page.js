/** A screen narrower than this shows panes over the page, the Workload's week pane as a sheet from the bottom, and drags nothing on a Workload, Timeline or Calendar view; input.css uses the same width. */
export const NARROW = "(width < 64rem)";

/** A screen narrower than this shows My Tasks as one list, and menus as sheets from the bottom; input.css uses the same width. */
const PHONE = "(width < 40rem)";

/** How long a finger rests on an item before it drags it. */
export const TOUCH_HOLD_MS = 200;

/** How far a pointer goes before it drags what it pressed, or a finger that has not rested scrolls instead. */
export const DRAG_THRESHOLD_PX = 4;

/** Whether the screen is narrower than where panes sit beside the page. */
export function isNarrow() {
    return matchMedia(NARROW).matches;
}

/** Whether the screen is a phone's. */
export function isPhone() {
    return matchMedia(PHONE).matches;
}

/** The longest wait for the browser to draw, which it stops doing for a page that nobody can see. */
const DRAWN_WITHIN_MS = 1000;

/** Answers true once the browser has drawn what the page holds now, at once while the page is hidden. */
export function whenDrawn() {
    if (document.visibilityState === 'hidden')
        return true;

    return new Promise(resolve => {
        const drawn = () => resolve(true);
        setTimeout(drawn, DRAWN_WITHIN_MS);
        requestAnimationFrame(() => setTimeout(drawn));
    });
}

/** Goes back to the page of this site open before this one in the same tab, and says whether there was one. */
export function goBack() {
    if (!window.navigation?.canGoBack)
        return false;

    history.back();
    return true;
}

/** Goes back when the page open before this one in the same tab is the one at the path, and says whether it was. */
export function goBackTo(path) {
    const { canGoBack, currentEntry } = window.navigation ?? {};
    if (!canGoBack || new URL(window.navigation.entries()[currentEntry.index - 1].url).pathname !== new URL(path, document.baseURI).pathname)
        return false;

    history.back();
    return true;
}

/** How long after a press the place of the text still says where its editor opens. */
const OPENING_MS = 3000;

let opening = null;

/** Keeps where text stands as the person presses to write in it, and the point of the window they pressed in it; null for a press beside it. */
export function keepOpening(text, point) {
    opening = { top: text.getBoundingClientRect().top, point, at: performance.now() };
}

/** Where the text the person just pressed to write in stood, once; null when they pressed none. */
export function takeOpening() {
    const taken = opening;
    opening = null;
    return taken && performance.now() - taken.at < OPENING_MS ? taken : null;
}

/** Tells the listener whether the screen is a phone's, before it returns and whenever that changes. */
export async function watchPhone(listener) {
    const phone = matchMedia(PHONE);
    const tell = () => listener.invokeMethodAsync('ChangedAsync', phone.matches);
    phone.addEventListener('change', tell);
    await tell();
    return {
        remove() {
            phone.removeEventListener('change', tell);
        }
    };
}

/** The event that has every text on the page hand over what was written, before the page is told that it is left. */
export const LEAVING = 'hasana:leaving';

/** Has listener hear of method as the page is closed or left for another, once every text handed over what was written. */
function tellLeaving(listener, method) {
    window.dispatchEvent(new Event(LEAVING));
    listener.invokeMethodAsync(method);
}

export function watchHidden(listener) {
    const hidden = () => {
        if (document.visibilityState === 'hidden')
            listener.invokeMethodAsync('HiddenAsync');
    };
    const left = () => tellLeaving(listener, 'HiddenAsync');
    document.addEventListener('visibilitychange', hidden);
    window.addEventListener('pagehide', left);
    return {
        remove() {
            document.removeEventListener('visibilitychange', hidden);
            window.removeEventListener('pagehide', left);
        }
    };
}

/** Tells the listener as the page is closed or left for another. */
export function watchLeft(listener) {
    const left = () => tellLeaving(listener, 'LeftAsync');
    window.addEventListener('pagehide', left);
    return {
        remove() {
            window.removeEventListener('pagehide', left);
        }
    };
}

/** Tells the listener whenever the page shows again after it was hidden. */
export function watchShown(listener) {
    const shown = () => {
        if (document.visibilityState === 'visible')
            listener.invokeMethodAsync('ShownAsync');
    };
    document.addEventListener('visibilitychange', shown);
    return {
        remove() {
            document.removeEventListener('visibilitychange', shown);
        }
    };
}

/** Tells the listener the address and the name of a link of this site that is pressed and names one thing, before anything else hears of the press. */
export function watchPressedLinks(listener) {
    const pressed = press => {
        const link = press.target.closest?.('a[href]');
        const names = link?.querySelectorAll('bdi') ?? [];
        if (names.length === 1 && link.origin === location.origin)
            listener.invokeMethodAsync('Pressed', link.pathname + link.search, names[0].textContent);
    };
    document.addEventListener('click', pressed, true);
    return {
        remove() {
            document.removeEventListener('click', pressed, true);
        }
    };
}
