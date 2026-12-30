import { carryTo, enableDateDrags } from "./dates.js";
import { EDGE_PX, pullOf, TOP_SCROLL_PX_PER_MS } from "./gestures.js";

const CHART = ".timeline-scroll";
const CANVAS = "[data-first-day]";
const BAR = "[data-timeline-task]";
const SHAPE = ".timeline-bar";
const GRIP = "[data-timeline-grip]";
const FLAG = "[data-timeline-flag]";
const UNSCHEDULED = "[data-timeline-unscheduled]";
const FOLD = ".timeline-fold";
const DOT = ".timeline-dot";
/** The part of a task's name that has to be in sight for its row to need no pointer to it. */
const LEAST_NAME_IN_SIGHT = 0.65;
const LINE = "[data-line]";
const DRAWING = ".timeline-drawing path";
const WHOLE_BAR = "Bar";
const DRAG_CALLBACK = "OnDragged";
const FLAG_CALLBACK = "OnFlagDragged";
const SCHEDULED_CALLBACK = "OnScheduled";
const LINE_DRAWN_CALLBACK = "OnLineDrawn";
/** How long a task carried in from beside the chart rests at an edge of it before the chart scrolls. */
const EDGE_REST_MS = 400;

/** The day under a point of the window on a Timeline's canvas, counted from the first day of year 1, with the part of that day left of the point as its fraction. */
export function dayAt(canvas, clientX) {
    return Number(canvas.dataset.firstDay) + (clientX - canvas.getBoundingClientRect().left) / Number(canvas.dataset.dayWidth);
}

/**
 * Lets the bars of the timeline's chart be dragged by whole days, by their edges or as a whole, the project's dates by their names in its header, and the undated tasks
 * beside it onto a day, while the screen is wide enough to show panes beside the page, and lines be drawn from the dot of one bar onto another, until the returned
 * handle's remove is called. The chart scrolls while the pointer is held at its edges and Escape gives any of them up. Enter and Space click the line that has focus.
 */
export function enableTimeline(timeline, receiver) {
    const chart = timeline.querySelector(CHART);
    const drags = enableDateDrags(timeline, {
        holder: chart,
        receiver,
        gestureFrom: event => drawingFrom(event) ?? barDragFrom(event) ?? flagDragFrom(event) ?? schedulingFrom(event),
        onFrame: scrollAtEdges,
    });

    /** Scrolls the chart while the pointer is held at or past an edge it moved towards, faster the further it is. */
    function scrollAtEdges(elapsed) {
        const { first, point, gesture } = drags.press;
        const { left, top, right, bottom } = areaOf(chart);
        const from = gesture.scrollsFrom ? gesture.scrollsFrom({ left, right }) : first;
        if (!from)
            return;

        const reach = TOP_SCROLL_PX_PER_MS * elapsed;
        chart.scrollBy({
            left: reach * pullOf(point.x, from.x, left, right),
            top: gesture.isSideways ? 0 : reach * pullOf(point.y, from.y, top, bottom),
            behavior: "instant",
        });
    }

    /** The drag of the dates of the bar pressed, by one of its edges or as a whole; null when the press is on no bar or on one whose dates are being saved. */
    function barDragFrom(event) {
        const bar = event.target.closest(SHAPE)?.closest(BAR);
        if (!bar)
            return null;

        const id = bar.dataset.timelineTask;
        const grip = event.target.closest(GRIP)?.dataset.timelineGrip ?? WHOLE_BAR;
        return dayDragFrom(event, { key: id, find: () => bar, kind: grip, callback: DRAG_CALLBACK, what: { taskId: Number(id), grip } });
    }

    /** The drag of the project's date whose name is pressed; null when the press is on none or while one of the dates is being saved. */
    function flagDragFrom(event) {
        const flag = event.target.closest(FLAG)?.dataset.timelineFlag;
        if (!flag)
            return null;

        return dayDragFrom(event, { key: FLAG, find: () => chart.querySelector(`[data-timeline-flag="${flag}"]`), kind: flag, callback: FLAG_CALLBACK, what: { flag } });
    }

    /** A drag of dates by the whole days the pointer goes to the left or right. */
    function dayDragFrom(event, drag) {
        const canvas = chart.querySelector(CANVAS);
        const fromDay = dayAt(canvas, event.clientX);
        return drags.dragOf({
            ...drag,
            unit: "days",
            place: 0,
            placeAt: point => Math.round(dayAt(canvas, point.x) - fromDay),
            distance: (from, to) => Math.abs(to.x - from.x),
        });
    }

    /** The drag of the undated task pressed onto a day of the chart; null when the press is on none, while the screen is narrow or while its day is being saved. */
    function schedulingFrom(event) {
        const task = event.target.closest(FOLD) ? null : event.target.closest(UNSCHEDULED);
        if (!task)
            return null;

        const id = task.dataset.timelineUnscheduled;
        const canvas = chart.querySelector(CANVAS);
        let edge = 0;
        let atEdgeSince = 0;

        return drags.dragOf({
            key: id,
            find: () => task,
            kind: "Task",
            callback: SCHEDULED_CALLBACK,
            what: { taskId: Number(id) },
            unit: "day",
            distance: (from, to) => Math.hypot(to.x - from.x, to.y - from.y),
            /** Carries the task to a point of the window and gives the day there, or null off the calendar. */
            placeAt(point) {
                carryTo(point);
                return isOverCalendar(point) ? Math.floor(dayAt(canvas, point.x)) : null;
            },
            /** Where the pointer counts as having moved to an edge from: the middle of the chart, once it has rested at that edge; null before. */
            scrollsFrom({ left, right }) {
                const from = { x: (left + right) / 2 };
                const now = this.hasMoved && isOverCalendar(drags.press.point) ? Math.sign(pullOf(drags.press.point.x, from.x, left, right)) : 0;
                if (now !== edge) {
                    edge = now;
                    atEdgeSince = performance.now();
                }

                return edge !== 0 && performance.now() - atEdgeSince >= EDGE_REST_MS ? from : null;
            },
        });
    }

    /** Whether a point of the window is over the chart's days, with nothing before them. */
    function isOverCalendar({ x, y }) {
        const { left, right } = areaOf(chart);
        return left <= x && x < right && chart.contains(document.elementFromPoint(x, y));
    }

    /** The drawing of a line from the dot pressed, which may end on any other bar when the person may change the dot's task, else on one of a task they may change; null when the press is on no dot. */
    function drawingFrom(event) {
        const dot = event.target.closest(DOT);
        if (!dot)
            return null;

        const from = barBeside(dot);

        return {
            element: dot,
            isImmediate: true,
            hasMoved: true,
            begin() {
                chart.dataset.drawing = "";
                chart.setPointerCapture(drags.press.pointerId);
            },
            /** Draws the line from the dot to the pointer and marks the bar under it. */
            follow() {
                const { point } = drags.press;
                const { left, top } = chart.querySelector(DRAWING).parentElement.getBoundingClientRect();
                const box = dot.getBoundingClientRect();
                chart.querySelector(DRAWING).setAttribute("d", `M${box.left + box.width / 2 - left} ${box.top + box.height / 2 - top} L${point.x - left} ${point.y - top}`);
                mark(targetAt(point));
            },
            drop() {
                const { point } = drags.press;
                const onto = targetAt(point);
                if (onto)
                    receiver.invokeMethodAsync(LINE_DRAWN_CALLBACK, { fromTaskId: Number(from.dataset.timelineTask), toTaskId: Number(onto.dataset.timelineTask), x: point.x, y: point.y });
            },
            cancel() {
            },
            clear() {
                mark(null);
                chart.querySelector(DRAWING)?.removeAttribute("d");
                delete chart.dataset.drawing;
            },
        };

        function targetAt(point) {
            const under = document.elementFromPoint(point.x, point.y)?.closest(`${BAR}, ${DOT}`);
            const bar = under && chart.contains(under) ? barBeside(under) : null;
            return bar && bar !== from && (isChangeable(from) || isChangeable(bar)) ? bar : null;
        }

        function mark(bar) {
            const marked = chart.querySelector("[data-draw-target]");
            if (marked === bar)
                return;

            marked?.removeAttribute("data-draw-target");
            bar?.setAttribute("data-draw-target", "");
        }
    }

    /** Marks each row whose task lies out of sight with the side it lies on, and each whose bar is in sight but runs on past the right edge with its name. */
    function pointAway() {
        away = 0;
        const { left, right } = areaOf(chart);
        const places = Array.from(chart.querySelectorAll(BAR), bar => ({
            row: bar.parentElement,
            bar: bar.getBoundingClientRect(),
            name: bar.querySelector(".timeline-label").getBoundingClientRect(),
        }));
        for (const { row, bar, name } of places) {
            const side = name.right - name.width * LEAST_NAME_IN_SIGHT < left ? "before" : bar.left > right - EDGE_PX / 2 ? "after" : null;
            if (side)
                row.dataset.away = side;
            else
                delete row.dataset.away;

            row.toggleAttribute("data-runs-on", !side && name.left + name.width * LEAST_NAME_IN_SIGHT > right);
        }
    }

    function pointAwaySoon() {
        away ||= requestAnimationFrame(pointAway);
    }

    let away = 0;
    const resized = new ResizeObserver(pointAwaySoon);
    const changed = new MutationObserver(pointAwaySoon);
    resized.observe(chart);
    changed.observe(chart, { subtree: true, childList: true, attributes: true, attributeFilter: ["style"] });
    chart.addEventListener("scroll", pointAwaySoon, { passive: true });

    chart.addEventListener("keydown", clickLine);

    function remove() {
        drags.remove();
        cancelAnimationFrame(away);
        resized.disconnect();
        changed.disconnect();
        chart.removeEventListener("scroll", pointAwaySoon);
        chart.removeEventListener("keydown", clickLine);
    }

    return { remove };
}

/** The part of the window where the chart shows its days, under its header and beside its grid. */
function areaOf(chart) {
    const { left, top } = chart.getBoundingClientRect();
    const { scrollPaddingLeft, scrollPaddingTop } = getComputedStyle(chart);
    return {
        left: left + (parseFloat(scrollPaddingLeft) || 0),
        top: top + (parseFloat(scrollPaddingTop) || 0),
        right: Math.min(left + chart.clientWidth, innerWidth),
        bottom: Math.min(top + chart.clientHeight, innerHeight),
    };
}

/** The bar on the row of a bar or its dot. */
function barBeside(element) {
    return element.parentElement.querySelector(BAR);
}

/** Whether the person may change the task of this bar. */
function isChangeable(bar) {
    return "changeable" in bar.dataset;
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
