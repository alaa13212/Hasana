import { DRAG_THRESHOLD_PX, NARROW, TOUCH_HOLD_MS } from "./page.js";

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
const FIXED = "data-timeline-fixed";
const DRAG_CALLBACK = "OnDragged";
const FLAG_CALLBACK = "OnFlagDragged";
const SCHEDULED_CALLBACK = "OnScheduled";
const LINE_DRAWN_CALLBACK = "OnLineDrawn";
const MOVED = "Moved";
const DROPPED = "Dropped";
const CANCELLED = "Cancelled";
const REFUSED = "Refused";
/** How far the pointer goes along an axis before it moves dates or scrolls the chart. */
const LEAST_MOVE_PX = 8;
const EDGE_PX = 56;
/** How long a task carried in from beside the chart rests at an edge of it before the chart scrolls. */
const EDGE_REST_MS = 400;
const TOP_SCROLL_PX_PER_MS = 0.6;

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
    const narrow = matchMedia(NARROW);
    const saving = new Set();
    let press = null;
    let isClickSpent = false;

    function start(event) {
        if (press || !event.isPrimary || event.button !== 0)
            return;

        const gesture = drawingFrom(event) ?? barDragFrom(event) ?? flagDragFrom(event) ?? schedulingFrom(event);
        if (!gesture)
            return;

        press = { gesture, pointerId: event.pointerId, isMouse: event.pointerType === "mouse", first: pointOf(event), point: pointOf(event), isUnderWay: false, isOver: false };
        window.addEventListener("pointermove", move);
        window.addEventListener("pointerup", release);
        window.addEventListener("pointercancel", cancel);
        window.addEventListener("blur", giveUp);
        window.addEventListener("keydown", giveUpOnEscape, true);
        if (gesture.isImmediate) {
            event.preventDefault();
            begin();
        } else if (!press.isMouse) {
            press.hold = setTimeout(begin, TOUCH_HOLD_MS);
        }
    }

    function begin() {
        press.isUnderWay = true;
        press.gesture.begin();
        press.frame = requestAnimationFrame(step);
    }

    function move(event) {
        if (event.pointerId !== press.pointerId)
            return;

        if (press.isMouse && event.buttons === 0) {
            cancel(event);
            return;
        }

        if (press.isOver)
            return;

        press.point = pointOf(event);
        if (!press.isUnderWay) {
            if (Math.hypot(press.point.x - press.first.x, press.point.y - press.first.y) < DRAG_THRESHOLD_PX)
                return;

            if (!press.isMouse) {
                end();
                return;
            }

            begin();
        }

        follow();
    }

    /** Scrolls the chart for the time since the last frame and has the gesture follow what came under the pointer. */
    function step(now) {
        scrollAtEdges(now - (press.steppedAt ?? now));
        press.steppedAt = now;
        follow();
        if (press && !press.isOver)
            press.frame = requestAnimationFrame(step);
    }

    function follow() {
        if (press.gesture.element?.isConnected)
            press.gesture.follow();
        else
            giveUp();
    }

    /** Scrolls the chart while the pointer is held at or past an edge it moved towards, faster the further it is. */
    function scrollAtEdges(elapsed) {
        const { point, gesture } = press;
        const { left, top, right, bottom } = areaOf(chart);
        const from = gesture.scrollsFrom ? gesture.scrollsFrom({ left, right }) : press.first;
        if (!from)
            return;

        const reach = TOP_SCROLL_PX_PER_MS * elapsed;
        chart.scrollBy({
            left: reach * pullOf(point.x, from.x, left, right),
            top: gesture.isSideways ? 0 : reach * pullOf(point.y, from.y, top, bottom),
            behavior: "instant",
        });
    }

    function release(event) {
        if (event.pointerId !== press.pointerId)
            return;

        const { gesture } = press;
        if (press.isUnderWay && !press.isOver) {
            press.point = pointOf(event);
            follow();
        }

        const { isOver, isUnderWay } = press;
        spendClick(isOver || gesture.hasMoved);
        if (isUnderWay && !isOver)
            gesture.drop();

        end();
    }

    function cancel(event) {
        if (event.pointerId !== press.pointerId)
            return;

        giveUp();
        end();
    }

    function giveUpOnEscape(event) {
        if (event.key !== "Escape" || !press.isUnderWay || press.isOver)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        giveUp();
    }

    function giveUp() {
        if (!press.isOver && press.isUnderWay)
            press.gesture.cancel();

        stop();
    }

    /** Leaves the rest of the press without effect until the pointer is let go. */
    function stop() {
        press.isOver = true;
        clearTimeout(press.hold);
        cancelAnimationFrame(press.frame);
        press.gesture.clear();
    }

    function end() {
        stop();
        if (chart.hasPointerCapture(press.pointerId))
            chart.releasePointerCapture(press.pointerId);

        press = null;
        window.removeEventListener("pointermove", move);
        window.removeEventListener("pointerup", release);
        window.removeEventListener("pointercancel", cancel);
        window.removeEventListener("blur", giveUp);
        window.removeEventListener("keydown", giveUpOnEscape, true);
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
        return dateDragOf({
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

        return dateDragOf({
            key: id,
            find: () => task,
            kind: "Task",
            callback: SCHEDULED_CALLBACK,
            what: { taskId: Number(id) },
            unit: "day",
            distance: (from, to) => Math.hypot(to.x - from.x, to.y - from.y),
            /** Carries the task to a point of the window and gives the day there, or null off the calendar. */
            placeAt(point) {
                const { x, y } = wholePointOf(point);
                document.documentElement.style.setProperty("--timeline-carried-x", `${x}px`);
                document.documentElement.style.setProperty("--timeline-carried-y", `${y}px`);
                return isOverCalendar(point) ? Math.floor(dayAt(canvas, point.x)) : null;
            },
            /** Where the pointer counts as having moved to an edge from: the middle of the chart, once it has rested at that edge; null before. */
            scrollsFrom({ left, right }) {
                const from = { x: (left + right) / 2 };
                const now = this.hasMoved && isOverCalendar(press.point) ? Math.sign(pullOf(press.point.x, from.x, left, right)) : 0;
                if (now !== edge) {
                    edge = now;
                    atEdgeSince = performance.now();
                }

                return edge !== 0 && performance.now() - atEdgeSince >= EDGE_REST_MS ? from : null;
            },
        });
    }

    /**
     * A drag of dates, of the element find gives, that tells the page of what through callback each time placeAt takes the pointer to another place in unit than the last,
     * once it is far enough by distance; null while the screen is narrow or what has this key is being saved.
     */
    function dateDragOf({ key, find, kind, callback, what, unit, place, placeAt, distance, scrollsFrom }) {
        if (narrow.matches || saving.has(key))
            return null;

        return {
            get element() {
                return find();
            },
            isSideways: true,
            hasMoved: false,
            scrollsFrom,
            begin() {
                if (!isFixed(find()))
                    chart.dataset.dragging = kind;
            },
            follow() {
                if (!this.hasMoved && distance(press.first, press.point) < LEAST_MOVE_PX)
                    return;

                const now = placeAt(press.point);
                if (now === place)
                    return;

                place = now;
                if (isFixed(find())) {
                    report(REFUSED);
                    stop();
                    return;
                }

                if (!this.hasMoved) {
                    this.hasMoved = true;
                    chart.setPointerCapture(press.pointerId);
                }

                report(MOVED);
            },
            async drop() {
                if (!this.hasMoved)
                    return;

                saving.add(key);
                try {
                    await report(DROPPED);
                } finally {
                    saving.delete(key);
                }
            },
            cancel() {
                if (this.hasMoved)
                    report(CANCELLED);
            },
            clear() {
                delete chart.dataset.dragging;
            },
        };

        function report(stage) {
            return receiver.invokeMethodAsync(callback, { ...what, stage, [unit]: place, point: wholePointOf(press.point) });
        }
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
                chart.setPointerCapture(press.pointerId);
            },
            /** Draws the line from the dot to the pointer and marks the bar under it. */
            follow() {
                const { point } = press;
                const { left, top } = chart.querySelector(DRAWING).parentElement.getBoundingClientRect();
                const box = dot.getBoundingClientRect();
                chart.querySelector(DRAWING).setAttribute("d", `M${box.left + box.width / 2 - left} ${box.top + box.height / 2 - top} L${point.x - left} ${point.y - top}`);
                mark(targetAt(point));
            },
            drop() {
                const { point } = press;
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

    /** Keeps the click that ends a gesture from opening the task. */
    function spendClick(isSpent) {
        isClickSpent = isSpent;
        setTimeout(() => isClickSpent = false);
    }

    function swallowClick(event) {
        if (!isClickSpent)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
    }

    /** Keeps a touch that drags from scrolling the page or opening the browser's own menu. */
    function keepStill(event) {
        if (press?.isUnderWay && !press.isMouse)
            event.preventDefault();
    }

    function preventDefault(event) {
        event.preventDefault();
    }

    /** Marks each row whose task lies out of sight with the side it lies on. */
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

    timeline.addEventListener("pointerdown", start);
    timeline.addEventListener("dragstart", preventDefault);
    timeline.addEventListener("contextmenu", keepStill);
    timeline.addEventListener("touchmove", keepStill, { passive: false });
    chart.addEventListener("keydown", clickLine);
    window.addEventListener("click", swallowClick, true);

    function remove() {
        if (press)
            end();

        cancelAnimationFrame(away);
        resized.disconnect();
        changed.disconnect();
        chart.removeEventListener("scroll", pointAwaySoon);
        timeline.removeEventListener("pointerdown", start);
        timeline.removeEventListener("dragstart", preventDefault);
        timeline.removeEventListener("contextmenu", keepStill);
        timeline.removeEventListener("touchmove", keepStill);
        chart.removeEventListener("keydown", clickLine);
        window.removeEventListener("click", swallowClick, true);
    }

    return { remove };
}

function pointOf(event) {
    return { x: event.clientX, y: event.clientY };
}

/** A point in whole pixels. */
function wholePointOf({ x, y }) {
    return { x: Math.round(x), y: Math.round(y) };
}

/** Whether what is pressed stays still, or is gone. */
function isFixed(element) {
    return element?.hasAttribute(FIXED) ?? true;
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

/** Which way along one axis a pointer at position that started at first pulls the chart, whose edges are near and far, from -1 to 1: further from 0 the further it is into or past the edge it moved towards. */
function pullOf(position, first, near, far) {
    if (first - position >= LEAST_MOVE_PX && position < near + EDGE_PX)
        return -Math.min(1, (near + EDGE_PX - position) / EDGE_PX);

    if (position - first >= LEAST_MOVE_PX && position > far - EDGE_PX)
        return Math.min(1, (position - far + EDGE_PX) / EDGE_PX);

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
