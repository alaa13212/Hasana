import Sortable from "./sortable.esm.js";
import { HANDLE, MOVE_KEYS, keepPageStill } from "./gestures.js";
import { DRAG_THRESHOLD_PX, NARROW, TOUCH_HOLD_MS } from "./page.js";

const LIST = "[data-drop-list]";
const ITEM = "[data-drag-id]";
const SECTION_LIST = "[data-section-list]";
const LISTS = `${LIST}, ${SECTION_LIST}`;

/** What is pressed or held for its own ends and drags no item: a like button or an open menu. */
const UNDRAGGED = ".like, [popover]";
/** The events that end a drag which drops nothing. */
const CANCELLED = ["dragend", "pointercancel", "touchcancel"];
const ANIMATION_MS = 120;
/** How far beside a list its handles reach. */
const HANDLE_GUTTER_PX = 24;
const DROPPED_CALLBACK = "OnDropped";
const SLOT_LIST = "[data-slot-list]";
const SLOT_ITEM = "[data-slot-item]";
const SLOT = "[data-drop-slot]";
const DAY = "[data-drop-day]";
const SLOT_DROPPED_CALLBACK = "OnSlotDropped";

/** Lets the items under root be dragged between its drop lists, by their handles when they have any, and its sections within their list by their handles, until the returned handle's remove is called. */
export function enableDragging(root, receiver) {
    const ownLists = [...root.querySelectorAll(LISTS)].filter(list => list.closest("dialog") === root.closest("dialog"));
    let follower = null;
    let held = null;
    const takeDrop = event => {
        if (isOverTaker(event, held, root, ownLists))
            event.preventDefault();
    };
    const sortables = ownLists.map(list => {
        const holdsSections = list.matches(SECTION_LIST);
        return Sortable.create(list, {
            group: holdsSections ? `${root.id}-sections` : root.id,
            draggable: ITEM,
            handle: holdsSections || root.hasAttribute("data-drag-by-handle") ? HANDLE : undefined,
            filter: UNDRAGGED,
            preventOnFilter: false,
            animation: ANIMATION_MS,
            delay: TOUCH_HOLD_MS,
            delayOnTouchOnly: true,
            touchStartThreshold: DRAG_THRESHOLD_PX,
            onStart: event => {
                held = event.item;
                follower = held.nextSibling;
                document.addEventListener("dragover", takeDrop);
                document.addEventListener("touchcancel", cancelDrag);
            },
            onEnd: event => {
                stopFollowing();
                const isTaken = isDropped(event) && isOverTaker(event.originalEvent, held, root, ownLists);
                putBack(event, follower);
                if (isTaken)
                    report(event, receiver);
            },
        });
    });
    const key = event => keepPageStill(event, MOVE_KEYS);
    root.addEventListener("keydown", key);

    function stopFollowing() {
        document.removeEventListener("dragover", takeDrop);
        document.removeEventListener("touchcancel", cancelDrag);
    }

    function remove() {
        stopFollowing();
        sortables.forEach(sortable => sortable.destroy());
        root.removeEventListener("keydown", key);
    }

    return { remove };
}

/** Puts the dragged item, unless it was taken off the page meanwhile, back before what followed it, which may be a row that is not dragged. */
function putBack({ item, from, oldDraggableIndex }, follower) {
    if (!item.isConnected)
        return;

    item.remove();
    from.insertBefore(item, follower?.parentNode === from ? follower : from.querySelectorAll(`:scope > ${ITEM}`)[oldDraggableIndex] ?? null);
}

/** Ends the drag under way as a cancelled one. */
function cancelDrag() {
    Sortable.active?.handleEvent(new Event("dragend"));
}

/** Whether a drag ended with the item let go, and not with Escape or a touch the system took away. */
function isDropped({ originalEvent }) {
    return Boolean(originalEvent) && !CANCELLED.includes(originalEvent.type);
}

/** Whether the held item is still in a list and an event is over one of root's lists that takes it, beside it where its handles are, or over the rest of the section that shows the item. */
function isOverTaker(event, held, root, lists) {
    const shownIn = held.closest(LISTS);
    if (!shownIn)
        return false;

    const { x, y } = pointOf(event);
    const areas = lists.filter(list => list.matches(SECTION_LIST) === shownIn.matches(SECTION_LIST));
    const section = shownIn.closest("section");
    if (section !== root && root.contains(section))
        areas.push(section);
    return [x, x - HANDLE_GUTTER_PX, x + HANDLE_GUTTER_PX]
        .map(across => document.elementFromPoint(across, y))
        .some(under => areas.some(area => area.contains(under)));
}

/** Tells the receiver where an item was dropped: the section, the group of it and the place there. */
function report(event, receiver) {
    const { item, from, to, oldDraggableIndex, newDraggableIndex } = event;
    if (from === to && oldDraggableIndex === newDraggableIndex)
        return;

    const sectionId = to.dataset.sectionId ? Number(to.dataset.sectionId) : null;
    receiver.invokeMethodAsync(DROPPED_CALLBACK, { itemId: Number(item.dataset.dragId), sectionId, position: newDraggableIndex + 1, isSection: to.matches(SECTION_LIST), group: to.dataset.group ?? null });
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
                    touchStartThreshold: DRAG_THRESHOLD_PX,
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
