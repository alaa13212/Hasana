/** A screen narrower than this shows panes over the page, the Workload's week pane as a sheet from the bottom, and drags nothing on a Workload or Timeline; input.css uses the same width. */
export const NARROW = "(width < 64rem)";

/** How long a finger rests on an item before it drags it. */
export const TOUCH_HOLD_MS = 200;

/** How far a pointer goes before it drags what it pressed, or a finger that has not rested scrolls instead. */
export const DRAG_THRESHOLD_PX = 4;

/** Whether the screen is narrower than where panes sit beside the page. */
export function isNarrow() {
    return matchMedia(NARROW).matches;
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
