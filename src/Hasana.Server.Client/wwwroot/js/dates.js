import { followPointer, LEAST_MOVE_PX, pointOf } from "./gestures.js";
import { DRAG_THRESHOLD_PX, NARROW, TOUCH_HOLD_MS } from "./page.js";

const FIXED = "data-timeline-fixed";
const MOVED = "Moved";
const DROPPED = "Dropped";
const CANCELLED = "Cancelled";
const REFUSED = "Refused";

/**
 * Runs the gestures that begin with a press under root, one at a time, until the returned handle's remove is called: gestureFrom gives the gesture of a press, or null for none,
 * onFrame runs with the milliseconds since the last frame while one is under way, holder captures the pointer and wears data-dragging, and receiver hears of drags of dates.
 * Escape gives a gesture up. The handle also has the press under way, null for none, and dragOf, which makes a drag of dates.
 */
export function enableDateDrags(root, { holder, receiver, gestureFrom, onFrame }) {
    const narrow = matchMedia(NARROW);
    const saving = new Set();
    let press = null;
    let isClickSpent = false;

    function start(event) {
        if (press || !event.isPrimary || event.button !== 0)
            return;

        const gesture = gestureFrom(event);
        if (!gesture)
            return;

        const stopFollowing = followPointer(event, { move, release, cancel, blur: giveUp, escape: giveUpOnEscape });
        event.target.addEventListener("touchmove", keepStill, { passive: false });
        press = { gesture, stopFollowing, target: event.target, pointerId: event.pointerId, isMouse: event.pointerType === "mouse", first: pointOf(event), point: pointOf(event), isUnderWay: false, isOver: false };
        if (gesture.isImmediate) {
            event.preventDefault();
            begin();
        } else if (!press.isMouse) {
            press.hold = setTimeout(begin, TOUCH_HOLD_MS);
        }
    }

    function begin() {
        press.isUnderWay = true;
        press.gesture.begin();
        press.frame = requestAnimationFrame(step);
    }

    function move(event) {
        if (press.isOver)
            return;

        press.point = pointOf(event);
        if (!press.isUnderWay) {
            if (Math.hypot(press.point.x - press.first.x, press.point.y - press.first.y) < DRAG_THRESHOLD_PX)
                return;

            if (!press.isMouse) {
                end();
                return;
            }

            begin();
        }

        follow();
    }

    /** Tells of the time since the last frame and has the gesture follow what came under the pointer. */
    function step(now) {
        onFrame(now - (press.steppedAt ?? now));
        press.steppedAt = now;
        follow();
        if (press && !press.isOver)
            press.frame = requestAnimationFrame(step);
    }

    function follow() {
        if (press.gesture.element?.isConnected)
            press.gesture.follow();
        else
            giveUp();
    }

    function release(event) {
        const { gesture } = press;
        if (press.isUnderWay && !press.isOver) {
            press.point = pointOf(event);
            follow();
        }

        const { isOver, isUnderWay } = press;
        spendClick(isOver || gesture.hasMoved);
        if (isUnderWay && !isOver)
            gesture.drop();

        end();
    }

    function cancel() {
        giveUp();
        end();
    }

    function giveUpOnEscape(event) {
        if (!press.isUnderWay || press.isOver)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        giveUp();
    }

    function giveUp() {
        if (!press.isOver && press.isUnderWay)
            press.gesture.cancel();

        stop();
    }

    /** Leaves the rest of the press without effect until the pointer is let go. */
    function stop() {
        press.isOver = true;
        clearTimeout(press.hold);
        cancelAnimationFrame(press.frame);
        press.gesture.clear();
    }

    function end() {
        stop();
        if (holder.hasPointerCapture(press.pointerId))
            holder.releasePointerCapture(press.pointerId);

        press.target.removeEventListener("touchmove", keepStill);
        press.stopFollowing();
        press = null;
    }

    /**
     * A drag of dates, of the element find gives, that tells the page of what through callback each time placeAt takes the pointer to another place in unit than the last,
     * once it is far enough by distance; null while the screen is narrow or what has this key is being saved.
     */
    function dragOf({ key, find, kind, callback, what, unit, place, placeAt, distance, scrollsFrom }) {
        if (narrow.matches || saving.has(key))
            return null;

        return {
            get element() {
                return find();
            },
            isSideways: true,
            hasMoved: false,
            scrollsFrom,
            begin() {
                if (!isFixed(find()))
                    holder.dataset.dragging = kind;
            },
            follow() {
                if (!this.hasMoved && distance(press.first, press.point) < LEAST_MOVE_PX)
                    return;

                const now = placeAt(press.point);
                if (now === place)
                    return;

                place = now;
                if (isFixed(find())) {
                    report(REFUSED);
                    stop();
                    return;
                }

                if (!this.hasMoved) {
                    this.hasMoved = true;
                    holder.setPointerCapture(press.pointerId);
                }

                report(MOVED);
            },
            async drop() {
                if (!this.hasMoved)
                    return;

                saving.add(key);
                try {
                    await report(DROPPED);
                } finally {
                    saving.delete(key);
                }
            },
            cancel() {
                if (this.hasMoved)
                    report(CANCELLED);
            },
            clear() {
                delete holder.dataset.dragging;
            },
        };

        function report(stage) {
            return receiver.invokeMethodAsync(callback, { ...what, stage, [unit]: place, point: wholePointOf(press.point) });
        }
    }

    /** Keeps the click that ends a gesture from opening the task. */
    function spendClick(isSpent) {
        isClickSpent = isSpent;
        setTimeout(() => isClickSpent = false);
    }

    function swallowClick(event) {
        if (!isClickSpent)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
    }

    /** Keeps a touch that drags from scrolling the page or opening the browser's own menu. */
    function keepStill(event) {
        if (press?.isUnderWay && !press.isMouse)
            event.preventDefault();
    }

    function preventDefault(event) {
        event.preventDefault();
    }

    root.addEventListener("pointerdown", start);
    root.addEventListener("dragstart", preventDefault);
    root.addEventListener("contextmenu", keepStill);
    root.addEventListener("touchmove", keepStill, { passive: false });
    window.addEventListener("click", swallowClick, true);

    function remove() {
        if (press)
            end();

        root.removeEventListener("pointerdown", start);
        root.removeEventListener("dragstart", preventDefault);
        root.removeEventListener("contextmenu", keepStill);
        root.removeEventListener("touchmove", keepStill);
        window.removeEventListener("click", swallowClick, true);
    }

    return {
        get press() {
            return press;
        },
        dragOf,
        remove,
    };
}

/** Moves what the pointer carries to a point of the window. */
export function carryTo(point) {
    const { x, y } = wholePointOf(point);
    document.documentElement.style.setProperty("--timeline-carried-x", `${x}px`);
    document.documentElement.style.setProperty("--timeline-carried-y", `${y}px`);
}

/** A point in whole pixels. */
function wholePointOf({ x, y }) {
    return { x: Math.round(x), y: Math.round(y) };
}

/** Whether what is pressed stays still, or is gone. */
function isFixed(element) {
    return element?.hasAttribute(FIXED) ?? true;
}
