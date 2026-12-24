import { carryTo, enableDateDrags } from "./dates.js";
import { LEAST_MOVE_PX, pullOf, TOP_SCROLL_PX_PER_MS } from "./gestures.js";

const CALENDAR = ".calendar";
const DAY = "[data-calendar-day]";
const TASK = "[data-calendar-task]";
const CHECK = ".check-circle";
const UNSCHEDULED = "[data-timeline-unscheduled]";
const TURN = "[data-calendar-turn]";
const DRAG_CALLBACK = "OnTaskDragged";
const TURN_CALLBACK = "OnTurned";
/** How close to the calendar's left or right edge a task is held to turn the page. */
const TURN_EDGE_PX = 24;
/** How long a task is held there, or over previous or next, before the page turns, and before each further turn. */
const TURN_REST_MS = 700;
const TURN_AGAIN_MS = 1100;

/**
 * Lets the tasks on the days of the calendar under root, and the undated tasks beside it, be dragged onto a day while the screen is wide enough to show panes beside the page,
 * until the returned handle's remove is called. Holding one at the calendar's left or right edge, or over previous or next, turns the page; at its top or bottom it scrolls.
 */
export function enableCalendar(root, receiver) {
    const calendar = root.querySelector(CALENDAR);
    const drags = enableDateDrags(root, { holder: root, receiver, gestureFrom: event => taskDragFrom(event) ?? schedulingFrom(event), onFrame });
    let turn = 0;
    let turnsAt = 0;

    /** The drag of the dated task pressed, from the day under the pointer; null when the press is on none. */
    function taskDragFrom(event) {
        const id = event.target.closest(CHECK) ? null : event.target.closest(TASK)?.dataset.calendarTask;
        const heldDay = dayAt({ x: event.clientX, y: event.clientY });
        return id && heldDay !== null ? dragOf(id, { find: () => calendar.querySelector(`[data-calendar-task="${id}"]`) ?? root, heldDay }) : null;
    }

    /** The drag of the undated task pressed; null when the press is on none. */
    function schedulingFrom(event) {
        const id = event.target.closest(UNSCHEDULED)?.dataset.timelineUnscheduled;
        return id ? dragOf(id, { find: () => root.querySelector(`[data-timeline-unscheduled="${id}"]`) ?? root, heldDay: null }) : null;
    }

    function dragOf(id, { find, heldDay }) {
        turn = 0;
        return drags.dragOf({
            key: id,
            find,
            kind: "Task",
            callback: DRAG_CALLBACK,
            what: { taskId: Number(id), heldDay },
            unit: "day",
            distance: (from, to) => Math.hypot(to.x - from.x, to.y - from.y),
            placeAt(point) {
                carryTo(point);
                return dayAt(point);
            },
        });
    }

    /** The day under a point of the window, counted from the first day of year 1; null off the calendar's days. */
    function dayAt({ x, y }) {
        if (!calendar.contains(document.elementFromPoint(x, y)))
            return null;

        const day = Array.from(calendar.querySelectorAll(DAY)).find(cell => {
            const { left, top, right, bottom } = cell.getBoundingClientRect();
            return left <= x && x < right && top <= y && y < bottom;
        });
        return day ? Number(day.dataset.calendarDay) : null;
    }

    function onFrame(elapsed) {
        const { first, point, gesture } = drags.press;
        if (!gesture.hasMoved)
            return;

        turnPages();
        const scroller = scrollerOf(calendar);
        const { top, bottom } = scroller.getBoundingClientRect();
        const isWindow = scroller === document.scrollingElement;
        const pull = pullOf(point.y, first.y, isWindow ? 0 : Math.max(top, 0), isWindow ? innerHeight : Math.min(bottom, innerHeight));
        scroller.scrollBy({ top: TOP_SCROLL_PX_PER_MS * elapsed * pull, behavior: "instant" });
    }

    /** Turns the page once the task has been held long enough where that turns it. */
    function turnPages() {
        const now = performance.now();
        const held = turnAt(drags.press);
        if (held !== turn) {
            turn = held;
            turnsAt = now + TURN_REST_MS;
        } else if (turn !== 0 && now >= turnsAt) {
            turnsAt = now + TURN_AGAIN_MS;
            receiver.invokeMethodAsync(TURN_CALLBACK, turn);
        }
    }

    /** How many pages a task held at the pointer's place turns: 1, -1 for back, or 0. */
    function turnAt({ first, point }) {
        const button = document.elementFromPoint(point.x, point.y)?.closest(TURN);
        if (button)
            return Number(button.dataset.calendarTurn);

        const { left, top, right, bottom } = calendar.getBoundingClientRect();
        if (point.y < top || point.y > bottom)
            return 0;

        const isCarriedIn = first.x < left || first.x > right;
        const isAtLeft = point.x < left + TURN_EDGE_PX && (isCarriedIn ? point.x >= left : first.x - point.x >= LEAST_MOVE_PX);
        const isAtRight = point.x > right - TURN_EDGE_PX && (isCarriedIn ? point.x <= right : point.x - first.x >= LEAST_MOVE_PX);
        const forward = getComputedStyle(calendar).direction === "rtl" ? -1 : 1;
        return isAtLeft ? -forward : isAtRight ? forward : 0;
    }

    return drags;
}

/** What scrolls an element up and down: itself, the nearest one around it that does, or the page. */
function scrollerOf(element) {
    for (let around = element; around; around = around.parentElement) {
        if (around.scrollHeight > around.clientHeight && /auto|scroll/.test(getComputedStyle(around).overflowY))
            return around;
    }

    return document.scrollingElement;
}
