/** A screen narrower than this shows panes over the page, the Workload's week pane as a sheet from the bottom, and drags no Workload or Timeline bars; input.css uses the same width. */
export const NARROW = "(width < 64rem)";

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
