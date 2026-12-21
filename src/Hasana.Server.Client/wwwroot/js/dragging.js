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
