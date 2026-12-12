import Sortable from "./sortable.esm.js";

const LIST = "[data-drop-list]";
const ITEM = "[data-drag-id]";
const HANDLE = "[data-drag-handle]";
const MOVE_KEYS = ["ArrowUp", "ArrowDown"];
const TOUCH_HOLD_MS = 200;
const ANIMATION_MS = 120;
const TOUCH_START_THRESHOLD_PX = 4;
const DROPPED_CALLBACK = "OnDropped";

/** Lets the items under root be dragged between its drop lists, by their handles when they have any, until the returned handle's remove is called. */
export function enableDragging(root, receiver) {
    const ownLists = [...root.querySelectorAll(LIST)].filter(list => list.closest("dialog") === root.closest("dialog"));
    const sortables = ownLists.map(list => Sortable.create(list, {
        group: root.id,
        draggable: ITEM,
        handle: root.hasAttribute("data-drag-by-handle") ? HANDLE : undefined,
        animation: ANIMATION_MS,
        delay: TOUCH_HOLD_MS,
        delayOnTouchOnly: true,
        touchStartThreshold: TOUCH_START_THRESHOLD_PX,
        onEnd: event => report(event, receiver),
    }));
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
    receiver.invokeMethodAsync(DROPPED_CALLBACK, { itemId: Number(item.dataset.dragId), sectionId, position: newDraggableIndex + 1 });
}
