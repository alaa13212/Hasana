import Sortable from "./sortable.esm.js";

const COLUMN = "[data-board-column]";
const CARD = "[data-task-id]";
const TOUCH_HOLD_MS = 200;

/**
 * Lets the cards of the board be dragged between its columns, by mouse or by a held touch, until the returned handle's
 * remove is called. A drop puts the card back where the page had it and reports the move to receiver, so the page
 * redraws the board from the server's answer.
 */
export function enableDragging(board, receiver) {
    const sortables = [...board.querySelectorAll(COLUMN)].map(column => Sortable.create(column, {
        group: board.id,
        draggable: CARD,
        animation: 120,
        delay: TOUCH_HOLD_MS,
        delayOnTouchOnly: true,
        touchStartThreshold: 4,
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
    receiver.invokeMethodAsync("OnDropped", { taskId: Number(item.dataset.taskId), sectionId, position: newIndex + 1 });
}
