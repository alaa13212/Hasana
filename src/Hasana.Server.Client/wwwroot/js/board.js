import Sortable from "./sortable.esm.js";

const COLUMN = "[data-board-column]";
const CARD = "[data-task-id]";
const TOUCH_HOLD_MS = 200;
const ANIMATION_MS = 120;
const TOUCH_START_THRESHOLD_PX = 4;
const DROPPED_CALLBACK = "OnDropped";

/** Lets the cards of the board be dragged between its columns until the returned handle's remove is called. */
export function enableDragging(board, receiver) {
    const sortables = [...board.querySelectorAll(COLUMN)].map(column => Sortable.create(column, {
        group: board.id,
        draggable: CARD,
        animation: ANIMATION_MS,
        delay: TOUCH_HOLD_MS,
        delayOnTouchOnly: true,
        touchStartThreshold: TOUCH_START_THRESHOLD_PX,
        onEnd: event => report(event, receiver),
    }));

    function remove() {
        sortables.forEach(sortable => sortable.destroy());
    }

    return { remove };
}

function report(event, receiver) {
    const { item, from, to, oldIndex, newIndex } = event;
    if (from === to && oldIndex === newIndex)
        return;

    item.remove();
    from.insertBefore(item, from.querySelectorAll(CARD)[oldIndex] ?? null);
    const sectionId = to.dataset.sectionId ? Number(to.dataset.sectionId) : null;
    receiver.invokeMethodAsync(DROPPED_CALLBACK, { taskId: Number(item.dataset.taskId), sectionId, position: newIndex + 1 });
}
