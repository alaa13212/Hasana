import { followPointer, HANDLE, keepPageStill, MOVE_KEYS, pointOf, pullOf, TOP_SCROLL_PX_PER_MS } from "./gestures.js";
import { DRAG_THRESHOLD_PX } from "./page.js";

const WIDGET = "[data-widget]";
const TOP_BAR = ".app-topbar";
const WIDGET_MOVE_KEYS = [...MOVE_KEYS, "ArrowLeft", "ArrowRight"];
const DROPPED_CALLBACK = "OnWidgetDropped";
const DRAGGED_CLASS = "is-dragged";
const LINE_CLASS = "widget-drop-line";
const LINE_PX = 4;

/** Lets the Widgets in the grid root be dragged by their handles, with a line where one will land, until the returned handle's remove is called. The page scrolls while the pointer is held at its top or bottom and Escape puts the Widget back. */
export function enableWidgetDragging(root, receiver) {
    let drag = null;

    function press(event) {
        const handle = event.target.closest(HANDLE);
        if (!handle || drag || !event.isPrimary || event.button !== 0)
            return;

        const stopFollowing = followPointer(event, { move, release, cancel: stop, blur: stop, escape: stopOnEscape });
        drag = { widget: handle.closest(WIDGET), stopFollowing, first: pointOf(event), point: pointOf(event), line: null, target: null };
        handle.setPointerCapture(event.pointerId);
    }

    function move(event) {
        drag.point = pointOf(event);
        if (!drag.line) {
            if (Math.hypot(drag.point.x - drag.first.x, drag.point.y - drag.first.y) < DRAG_THRESHOLD_PX)
                return;

            begin();
        }

        aim();
    }

    function begin() {
        drag.widget.classList.add(DRAGGED_CLASS);
        drag.line = document.body.appendChild(document.createElement("div"));
        drag.line.className = LINE_CLASS;
        drag.frame = requestAnimationFrame(step);
    }

    /** Scrolls the page for the time since the last frame while the pointer is held at its bottom or its top, under the top bar while that is in sight, and aims at what came under the pointer. */
    function step(now) {
        const reach = TOP_SCROLL_PX_PER_MS * (now - (drag.steppedAt ?? now));
        const top = Math.max(0, document.querySelector(TOP_BAR)?.getBoundingClientRect().bottom ?? 0);
        drag.steppedAt = now;
        scrollBy({ top: reach * pullOf(drag.point.y, drag.first.y, top, innerHeight), behavior: "instant" });
        aim();
        if (drag)
            drag.frame = requestAnimationFrame(step);
    }

    /** Draws the line where the Widget would land, and gives the drag up when the Widget is gone. */
    function aim() {
        if (!drag.widget.isConnected) {
            stop();
            return;
        }

        drag.target = targetAt(root, drag.point);
        const { x, y, width, height } = drag.target.line;
        Object.assign(drag.line.style, { left: `${x}px`, top: `${y}px`, width: `${width}px`, height: `${height}px` });
    }

    function release(event) {
        if (drag.line)
            move(event);

        if (!drag)
            return;

        const { widget, target } = drag;
        stop();
        if (target && target.before !== widget && target.before !== widget.nextElementSibling)
            receiver.invokeMethodAsync(DROPPED_CALLBACK, { kind: kindOf(widget), before: target.before && kindOf(target.before) });
    }

    function stopOnEscape(event) {
        if (!drag.line)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        stop();
    }

    function stop() {
        cancelAnimationFrame(drag.frame);
        drag.stopFollowing();
        drag.widget.classList.remove(DRAGGED_CLASS);
        drag.line?.remove();
        drag = null;
    }

    const key = event => keepPageStill(event, WIDGET_MOVE_KEYS);
    root.addEventListener("pointerdown", press);
    root.addEventListener("keydown", key);

    function remove() {
        if (drag)
            stop();

        root.removeEventListener("pointerdown", press);
        root.removeEventListener("keydown", key);
    }

    return { remove };
}

function kindOf(widget) {
    return Number(widget.dataset.widget);
}

/** The Widget that one dropped at the point goes before, null for the end, and the line that shows it: beside a half that shares its row, and above or below any other. */
function targetAt(root, point) {
    const { widget, box } = [...root.querySelectorAll(WIDGET)]
        .map(widget => ({ widget, box: widget.getBoundingClientRect() }))
        .reduce((nearest, next) => distance(next.box, point) < distance(nearest.box, point) ? next : nearest);
    const { columnGap, rowGap, direction } = getComputedStyle(root);
    const isBeside = box.width < root.clientWidth * 0.75;
    const isLeft = point.x < box.left + box.width / 2;
    const isFirst = isBeside ? isLeft === (direction === "ltr") : point.y < box.top + box.height / 2;
    const gap = (parseFloat(isBeside ? columnGap : rowGap) + LINE_PX) / 2;
    const line = isBeside
        ? { x: isLeft ? box.left - gap : box.right + gap - LINE_PX, y: box.top, width: LINE_PX, height: box.height }
        : { x: box.left, y: isFirst ? box.top - gap : box.bottom + gap - LINE_PX, width: box.width, height: LINE_PX };
    return { before: isFirst ? widget : widget.nextElementSibling, line };
}

function distance(box, point) {
    return Math.max(box.left - point.x, 0, point.x - box.right) + Math.max(box.top - point.y, 0, point.y - box.bottom);
}
