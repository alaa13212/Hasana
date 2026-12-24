/** What a person drags an item by, or moves it by with the arrow keys. */
export const HANDLE = "[data-drag-handle]";

/** The keys that move an item up or down by its handle. */
export const MOVE_KEYS = ["ArrowUp", "ArrowDown"];

/** How far the pointer goes along an axis before it moves dates or scrolls what it drags over. */
export const LEAST_MOVE_PX = 8;

/** How close to an edge of what it drags over the pointer scrolls it. */
export const EDGE_PX = 56;

/** How fast a pointer held at an edge scrolls at most. */
export const TOP_SCROLL_PX_PER_MS = 0.6;

/** Stops the arrow keys that move an item by its handle from scrolling the page as well. */
export function keepPageStill(event, keys) {
    if (keys.includes(event.key) && event.target.closest(HANDLE))
        event.preventDefault();
}

export function pointOf(event) {
    return { x: event.clientX, y: event.clientY };
}

/** Which way along one axis a pointer at position that started at first pulls what it drags over, whose edges are near and far, from -1 to 1: further from 0 the further it is into or past the edge it moved towards. */
export function pullOf(position, first, near, far) {
    if (first - position >= LEAST_MOVE_PX && position < near + EDGE_PX)
        return -Math.min(1, (near + EDGE_PX - position) / EDGE_PX);

    if (position - first >= LEAST_MOVE_PX && position > far - EDGE_PX)
        return Math.min(1, (position - far + EDGE_PX) / EDGE_PX);

    return 0;
}

/**
 * Follows the pointer that pressed, wherever in the window it goes, until the returned function is called: move and release run with its events, cancel when the browser
 * takes it away or a mouse turns out to have let go unseen, blur when the window loses focus, and escape with a press of Escape before anything else on the page hears it.
 */
export function followPointer(pressed, { move, release, cancel, blur, escape }) {
    const isMouse = pressed.pointerType === "mouse";
    const ofPointer = listener => event => {
        if (event.pointerId === pressed.pointerId)
            listener(event);
    };
    const listeners = {
        pointermove: ofPointer(event => isMouse && event.buttons === 0 ? cancel(event) : move(event)),
        pointerup: ofPointer(release),
        pointercancel: ofPointer(cancel),
        blur,
    };
    const keydown = event => {
        if (event.key === "Escape")
            escape(event);
    };
    Object.entries(listeners).forEach(([name, listener]) => window.addEventListener(name, listener));
    window.addEventListener("keydown", keydown, true);

    return () => {
        Object.entries(listeners).forEach(([name, listener]) => window.removeEventListener(name, listener));
        window.removeEventListener("keydown", keydown, true);
    };
}
