import { DRAG_THRESHOLD_PX } from "./page.js";

const WIDGET = "[data-widget]";
const HANDLE = "[data-drag-handle]";
const MOVE_KEYS = ["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight"];
const DROPPED_CALLBACK = "OnWidgetDropped";
const DRAGGED_CLASS = "is-dragged";
const LINE_CLASS = "widget-drop-line";
const LINE_PX = 4;
const EDGE_PX = 80;
const SCROLL_STEP_PX = 14;

/** Lets the Widgets in the grid root be dragged by their handles, with a line where one will land, until the returned handle's remove is called. Escape puts one back. */
export function enableWidgetDragging(root, receiver) {
    let drag = null;

    function press(event) {
        const handle = event.target.closest(HANDLE);
        if (!handle || event.button !== 0 || drag)
            return;

        drag = { widget: handle.closest(WIDGET), handle, pointerId: event.pointerId, x: event.clientX, y: event.clientY, line: null, target: null, frame: 0 };
        handle.setPointerCapture(event.pointerId);
    }

    function move(event) {
        if (event.pointerId !== drag?.pointerId)
            return;

        if (!drag.line) {
            if (Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < DRAG_THRESHOLD_PX)
                return;

            drag.widget.classList.add(DRAGGED_CLASS);
            drag.line = document.body.appendChild(document.createElement("div"));
            drag.line.className = LINE_CLASS;
            drag.frame = requestAnimationFrame(scrollAtEdge);
        }
        drag.x = event.clientX;
        drag.y = event.clientY;
        aim();
    }

    /** Scrolls the page while the pointer rests near its top or bottom. */
    function scrollAtEdge() {
        const step = drag.y < EDGE_PX ? -SCROLL_STEP_PX : drag.y > innerHeight - EDGE_PX ? SCROLL_STEP_PX : 0;
        if (step) {
            scrollBy(0, step);
            aim();
        }
        drag.frame = requestAnimationFrame(scrollAtEdge);
    }

    function aim() {
        drag.target = targetAt(root, drag);
        const { x, y, width, height } = drag.target.line;
        Object.assign(drag.line.style, { left: `${x}px`, top: `${y}px`, width: `${width}px`, height: `${height}px` });
    }

    function drop(event) {
        if (event.pointerId !== drag?.pointerId)
            return;

        const { widget, target } = drag;
        stop();
        if (target && target.before !== widget && target.before !== widget.nextElementSibling)
            receiver.invokeMethodAsync(DROPPED_CALLBACK, { kind: kindOf(widget), before: target.before && kindOf(target.before) });
    }

    function stop() {
        if (!drag)
            return;

        cancelAnimationFrame(drag.frame);
        drag.widget.classList.remove(DRAGGED_CLASS);
        drag.line?.remove();
        drag = null;
    }

    function key(event) {
        if (event.key === "Escape")
            stop();
        else if (MOVE_KEYS.includes(event.key) && event.target.closest(HANDLE))
            event.preventDefault();
    }

    const listeners = { pointerdown: press, pointermove: move, pointerup: drop, pointercancel: stop, keydown: key };
    Object.entries(listeners).forEach(([name, listener]) => root.addEventListener(name, listener));

    function remove() {
        stop();
        Object.entries(listeners).forEach(([name, listener]) => root.removeEventListener(name, listener));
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
