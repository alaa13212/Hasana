/** A screen narrower than this shows panes over the page, the Workload's week pane as a sheet from the bottom, and drags nothing on a Workload, Timeline or Calendar view; input.css uses the same width. */
export const NARROW = "(width < 64rem)";

/** How long a finger rests on an item before it drags it. */
export const TOUCH_HOLD_MS = 200;

/** How far a pointer goes before it drags what it pressed, or a finger that has not rested scrolls instead. */
export const DRAG_THRESHOLD_PX = 4;

/** Whether the screen is narrower than where panes sit beside the page. */
export function isNarrow() {
    return matchMedia(NARROW).matches;
}

/** How long after a press the place of the text still says where its editor opens. */
const OPENING_MS = 3000;

let opening = null;

/** Keeps where text stands as the person presses to write in it, and the point of the window they pressed in it; null for a press beside it. */
export function keepOpening(text, point) {
    const { top, height } = text.getBoundingClientRect();
    opening = { top, height, point, at: performance.now() };
}

/** Where the text the person just pressed to write in stood, once; null when they pressed none. */
export function takeOpening() {
    const taken = opening;
    opening = null;
    return taken && performance.now() - taken.at < OPENING_MS ? taken : null;
}

export function watchHidden(listener) {
    const hidden = () => {
        if (document.visibilityState === 'hidden')
            listener.invokeMethodAsync('HiddenAsync');
    };
    const left = () => listener.invokeMethodAsync('HiddenAsync');
    document.addEventListener('visibilitychange', hidden);
    window.addEventListener('pagehide', left);
    return {
        remove() {
            document.removeEventListener('visibilitychange', hidden);
            window.removeEventListener('pagehide', left);
        }
    };
}
