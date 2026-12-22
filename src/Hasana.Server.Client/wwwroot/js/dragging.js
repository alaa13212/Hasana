import Sortable from "./sortable.esm.js";
import { NARROW } from "./page.js";

const LIST = "[data-drop-list]";
const ITEM = "[data-drag-id]";
const HANDLE = "[data-drag-handle]";
const SECTION_LIST = "[data-section-list]";
const LISTS = `${LIST}, ${SECTION_LIST}`;
const MOVE_KEYS = ["ArrowUp", "ArrowDown"];
const TOUCH_HOLD_MS = 200;
const ANIMATION_MS = 120;
const TOUCH_START_THRESHOLD_PX = 4;
const DROPPED_CALLBACK = "OnDropped";
const SLOT_LIST = "[data-slot-list]";
const SLOT_ITEM = "[data-slot-item]";
const SLOT = "[data-drop-slot]";
const DAY = "[data-drop-day]";
const SLOT_DROPPED_CALLBACK = "OnSlotDropped";

/** Lets the items under root be dragged between its drop lists, by their handles when they have any, and its sections within their list by their handles, until the returned handle's remove is called. */
export function enableDragging(root, receiver) {
    const ownLists = [...root.querySelectorAll(LISTS)].filter(list => list.closest("dialog") === root.closest("dialog"));
    const sortables = ownLists.map(list => {
        const holdsSections = list.matches(SECTION_LIST);
        return Sortable.create(list, {
            group: holdsSections ? `${root.id}-sections` : root.id,
            draggable: ITEM,
            handle: holdsSections || root.hasAttribute("data-drag-by-handle") ? HANDLE : undefined,
            animation: ANIMATION_MS,
            delay: TOUCH_HOLD_MS,
            delayOnTouchOnly: true,
            touchStartThreshold: TOUCH_START_THRESHOLD_PX,
            onEnd: event => report(event, receiver),
        });
    });
    root.addEventListener("keydown", keepPageStill);

    function remove() {
        sortables.forEach(sortable => sortable.destroy());
        root.removeEventListener("keydown", keepPageStill);
    }

    return { remove };
}

/** Stops the arrow keys that move an item by its handle from scrolling the page as well. */
function keepPageStill(event) {
    if (MOVE_KEYS.includes(event.key) && event.target.closest(HANDLE))
        event.preventDefault();
}

function report(event, receiver) {
    const { item, from, to, oldDraggableIndex, newDraggableIndex } = event;
    if (from === to && oldDraggableIndex === newDraggableIndex)
        return;

    item.remove();
    from.insertBefore(item, from.querySelectorAll(`:scope > ${ITEM}`)[oldDraggableIndex] ?? null);
    const sectionId = to.dataset.sectionId ? Number(to.dataset.sectionId) : null;
    receiver.invokeMethodAsync(DROPPED_CALLBACK, { itemId: Number(item.dataset.dragId), sectionId, position: newDraggableIndex + 1, isSection: to.matches(SECTION_LIST) });
}

/** Lets the items of the slot lists under root, which come and go with it, be dragged onto its slots: a day of a list, or a whole slot, while the screen is wide enough to show panes beside the page, until the returned handle's remove is called. */
export function enableSlotDragging(root, receiver) {
    const sortables = new Map();
    const narrow = matchMedia(NARROW);
    const fitWidth = () => sortables.forEach(sortable => sortable.option("disabled", narrow.matches));
    let point = null;
    let heldDay = 0;
    const follow = event => point = pointOf(event);

    function sync() {
        const lists = new Set(root.querySelectorAll(SLOT_LIST));
        sortables.forEach((sortable, list) => {
            if (!lists.has(list)) {
                sortable.destroy();
                sortables.delete(list);
            }
        });
        lists.forEach(list => {
            if (!sortables.has(list))
                sortables.set(list, Sortable.create(list, {
                    group: { name: root.id, pull: true, put: false },
                    draggable: SLOT_ITEM,
                    sort: false,
                    disabled: narrow.matches,
                    forceFallback: true,
                    delay: TOUCH_HOLD_MS,
                    delayOnTouchOnly: true,
                    touchStartThreshold: TOUCH_START_THRESHOLD_PX,
                    onChoose: event => {
                        point = pointOf(event.originalEvent);
                        heldDay = dayAt(list, point.x) ?? 0;
                    },
                    onStart: () => {
                        document.addEventListener("pointermove", follow);
                        document.addEventListener("touchmove", follow);
                    },
                    onEnd: event => {
                        document.removeEventListener("pointermove", follow);
                        document.removeEventListener("touchmove", follow);
                        reportSlot(event.item, list, heldDay, point, root, receiver);
                    },
                }));
        });
    }

    const observer = new MutationObserver(sync);
    observer.observe(root, { childList: true, subtree: true });
    narrow.addEventListener("change", fitWidth);
    sync();

    function remove() {
        observer.disconnect();
        narrow.removeEventListener("change", fitWidth);
        sortables.forEach(sortable => sortable.destroy());
        sortables.clear();
    }

    return { remove };
}

function pointOf(event) {
    const touch = event?.changedTouches?.[0] ?? event?.touches?.[0] ?? event;
    return { x: touch?.clientX ?? 0, y: touch?.clientY ?? 0 };
}

/** The day of a slot list under the point's x, by its day cells; null when none is. */
function dayAt(list, x) {
    const day = [...list.querySelectorAll(DAY)].find(cell => {
        const { left, right } = cell.getBoundingClientRect();
        return x >= left && x < right;
    });
    return day ? Number(day.dataset.dropDay) : null;
}

function reportSlot(item, from, heldDay, point, root, receiver) {
    const slot = point && document.elementFromPoint(point.x, point.y)?.closest(SLOT);
    if (!slot || !root.contains(slot))
        return;

    const day = slot.matches(SLOT_LIST) ? dayAt(slot, point.x) : null;
    const week = slot.dataset.dropWeek ? Number(slot.dataset.dropWeek) : null;
    receiver.invokeMethodAsync(SLOT_DROPPED_CALLBACK, { itemId: Number(item.dataset.dragId), from: from.dataset.dropSlot, heldDay, to: slot.dataset.dropSlot, day, week });
}

const DOT = "[data-draw-from]";
const BAR = ".timeline-task";
const LINE = "[data-line]";
const LINE_DRAWN_CALLBACK = "OnLineDrawn";
const SCROLL_EDGE_PX = 48;
const SCROLL_STEP_PX = 16;
const SCROLL_START_PX = 8;

/**
 * Lets a line be drawn from the dot of a bar under root, which scrolls while the pointer is at its edges, onto another bar
 * when the person may change the task of either, and lets Enter and Space click the line that has focus, until the returned handle's remove is called. Escape ends a drawing with no line.
 */
export function enableDrawing(root, receiver) {
    let drawing = null;

    root.addEventListener("pointerdown", start);
    root.addEventListener("keydown", clickLine);

    function start(event) {
        const dot = event.target.closest(DOT);
        if (!dot || event.button !== 0 || drawing)
            return;

        event.preventDefault();
        dot.setPointerCapture(event.pointerId);
        const point = pointOf(event);
        drawing = { taskId: dot.dataset.drawFrom, isChangeable: isChangeable(dot.parentElement.querySelector(BAR)), pointerId: event.pointerId, first: point, point };
        root.dataset.drawing = "";
        addEventListener("pointermove", follow);
        addEventListener("pointerup", finish);
        addEventListener("pointercancel", stop);
        addEventListener("blur", stop);
        addEventListener("keydown", stopOnEscape, true);
        drawing.frame = requestAnimationFrame(step);
    }

    function follow(event) {
        if (event.pointerId === drawing.pointerId)
            drawing.point = pointOf(event);
    }

    /** Scrolls the chart when the pointer is at the edge of what shows of it, then draws the line from the dot to the pointer and marks the bar under it. */
    function step() {
        const dot = root.querySelector(`[data-draw-from="${drawing.taskId}"]`);
        if (!dot) {
            stop();
            return;
        }

        scrollAtEdges();
        const { left, top } = root.querySelector(".timeline-drawing").getBoundingClientRect();
        const from = dot.getBoundingClientRect();
        root.querySelector(".timeline-drawing path").setAttribute("d",
            `M${from.left + from.width / 2 - left} ${from.top + from.height / 2 - top} L${drawing.point.x - left} ${drawing.point.y - top}`);
        mark(barAt(drawing.point));
        drawing.frame = requestAnimationFrame(step);
    }

    function scrollAtEdges() {
        const { first, point } = drawing;
        const { left, top, right, bottom } = root.getBoundingClientRect();
        const { scrollPaddingLeft, scrollPaddingTop } = getComputedStyle(root);
        root.scrollBy({
            left: stepOf(point.x, first.x, left + parseFloat(scrollPaddingLeft), Math.min(right, innerWidth)),
            top: stepOf(point.y, first.y, top + parseFloat(scrollPaddingTop), Math.min(bottom, innerHeight)),
            behavior: "instant",
        });
    }

    /** The bar under the point that the line may end on: not the one it is drawn from, and one of the two of a task the person may change. */
    function barAt(point) {
        const row = document.elementFromPoint(point.x, point.y)?.closest(`${BAR}, ${DOT}`)?.parentElement;
        const bar = row && root.contains(row) ? row.querySelector(BAR) : null;
        return bar && bar.dataset.drawOnto !== drawing.taskId && (drawing.isChangeable || isChangeable(bar)) ? bar : null;
    }

    function mark(bar) {
        const marked = root.querySelector("[data-draw-target]");
        if (marked === bar)
            return;

        marked?.removeAttribute("data-draw-target");
        bar?.setAttribute("data-draw-target", "");
    }

    function finish(event) {
        if (event.pointerId !== drawing.pointerId)
            return;

        const { taskId } = drawing;
        const { x, y } = pointOf(event);
        const toTaskId = barAt({ x, y })?.dataset.drawOnto;
        stop();
        if (toTaskId)
            receiver.invokeMethodAsync(LINE_DRAWN_CALLBACK, { fromTaskId: Number(taskId), toTaskId: Number(toTaskId), x, y });
    }

    function stopOnEscape(event) {
        if (event.key !== "Escape")
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        stop();
    }

    function stop() {
        if (!drawing)
            return;

        cancelAnimationFrame(drawing.frame);
        mark(null);
        root.querySelector(".timeline-drawing path")?.removeAttribute("d");
        delete root.dataset.drawing;
        drawing = null;
        removeEventListener("pointermove", follow);
        removeEventListener("pointerup", finish);
        removeEventListener("pointercancel", stop);
        removeEventListener("blur", stop);
        removeEventListener("keydown", stopOnEscape, true);
    }

    function remove() {
        stop();
        root.removeEventListener("pointerdown", start);
        root.removeEventListener("keydown", clickLine);
    }

    return { remove };
}

/** Whether the person may change the task of this bar. */
function isChangeable(bar) {
    return "changeable" in bar.dataset;
}

/** How far to scroll along one axis for a pointer at position that started at first, between the edges near and far: further the closer it is to one it moved towards. */
function stepOf(position, first, near, far) {
    if (first - position > SCROLL_START_PX && position < near + SCROLL_EDGE_PX)
        return -SCROLL_STEP_PX * Math.min(1, (near + SCROLL_EDGE_PX - position) / SCROLL_EDGE_PX);

    if (position - first > SCROLL_START_PX && position > far - SCROLL_EDGE_PX)
        return SCROLL_STEP_PX * Math.min(1, (position - far + SCROLL_EDGE_PX) / SCROLL_EDGE_PX);

    return 0;
}

/** Clicks the line that has focus on Enter or Space, on the middle of the part of it in sight. */
function clickLine(event) {
    const line = event.target.closest(LINE);
    if (!line || (event.key !== "Enter" && event.key !== " "))
        return;

    event.preventDefault();
    const box = line.getBoundingClientRect();
    const chart = event.currentTarget.getBoundingClientRect();
    const clientX = (Math.max(box.left, chart.left) + Math.min(box.right, chart.right)) / 2;
    const clientY = (Math.max(box.top, chart.top) + Math.min(box.bottom, chart.bottom)) / 2;
    line.dispatchEvent(new MouseEvent("click", { bubbles: true, clientX, clientY }));
}
