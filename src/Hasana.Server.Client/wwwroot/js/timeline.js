import { DRAG_THRESHOLD_PX, NARROW, TOUCH_HOLD_MS } from "./page.js";

const CANVAS = "[data-first-day]";
const BAR = "[data-timeline-task]";
const SHAPE = ".timeline-bar";
const GRIP = "[data-timeline-grip]";
const DOT = ".timeline-dot";
const LINE = "[data-line]";
const DRAWING = ".timeline-drawing path";
const WHOLE_BAR = "Bar";
const DRAG_CALLBACK = "OnDragged";
const LINE_DRAWN_CALLBACK = "OnLineDrawn";
const MOVED = "Moved";
const DROPPED = "Dropped";
const CANCELLED = "Cancelled";
const REFUSED = "Refused";
/** How far the pointer goes along an axis before it moves dates or scrolls the chart: a click that slips stays under it. */
const LEAST_MOVE_PX = 8;
const EDGE_PX = 56;
const TOP_SCROLL_PX_PER_MS = 0.6;

/** The day under a point of the window on a Timeline's canvas, counted from the first day of year 1, with the part of that day left of the point as its fraction. */
export function dayAt(canvas, clientX) {
    return Number(canvas.dataset.firstDay) + (clientX - canvas.getBoundingClientRect().left) / Number(canvas.dataset.dayWidth);
}

/**
 * Lets the bars of the chart be dragged by whole days, by their edges or as a whole, while the screen is wide enough to show panes beside the page, and lines be
 * drawn from the dot of one bar onto another, until the returned handle's remove is called. The chart scrolls while the pointer is held at its edges and Escape
 * gives either up. Enter and Space click the line that has focus.
 */
export function enableTimeline(chart, receiver) {
    const narrow = matchMedia(NARROW);
    const saving = new Set();
    let press = null;
    let isClickSpent = false;

    function start(event) {
        if (press || !event.isPrimary || event.button !== 0)
            return;

        const gesture = drawingFrom(event) ?? dragFrom(event);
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
        if (press.gesture.element.isConnected)
            press.gesture.follow();
        else
            stop();
    }

    /** Scrolls the chart while the pointer is held at or past an edge it moved towards, faster the further it is. */
    function scrollAtEdges(elapsed) {
        const { first, point, gesture } = press;
        const { left, top } = chart.getBoundingClientRect();
        const { scrollPaddingLeft, scrollPaddingTop } = getComputedStyle(chart);
        const reach = TOP_SCROLL_PX_PER_MS * elapsed;
        const right = Math.min(left + chart.clientWidth, innerWidth);
        const bottom = Math.min(top + chart.clientHeight, innerHeight);
        chart.scrollBy({
            left: reach * pullOf(point.x, first.x, left + (parseFloat(scrollPaddingLeft) || 0), right),
            top: gesture.isSideways ? 0 : reach * pullOf(point.y, first.y, top + (parseFloat(scrollPaddingTop) || 0), bottom),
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
    function dragFrom(event) {
        const bar = event.target.closest(SHAPE)?.closest(BAR);
        if (!bar || narrow.matches || saving.has(bar.dataset.timelineTask))
            return null;

        const canvas = bar.closest(CANVAS);
        const grip = event.target.closest(GRIP)?.dataset.timelineGrip ?? WHOLE_BAR;
        const fromDay = dayAt(canvas, event.clientX);
        const isFixed = () => bar.hasAttribute("data-timeline-fixed");
        let days = 0;

        return {
            element: bar,
            isSideways: true,
            hasMoved: false,
            begin() {
                if (!isFixed())
                    chart.dataset.dragging = grip;
            },
            /** Tells the page when the pointer has come to another day. */
            follow() {
                const now = Math.round(dayAt(canvas, press.point.x) - fromDay);
                if (now === days || (!this.hasMoved && Math.abs(press.point.x - press.first.x) < LEAST_MOVE_PX))
                    return;

                days = now;
                if (isFixed()) {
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

                const id = bar.dataset.timelineTask;
                saving.add(id);
                try {
                    await report(DROPPED);
                } finally {
                    saving.delete(id);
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
            const { x, y } = press.point;
            return receiver.invokeMethodAsync(DRAG_CALLBACK, { taskId: Number(bar.dataset.timelineTask), grip, stage, days, x: Math.round(x), y: Math.round(y) });
        }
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

    chart.addEventListener("pointerdown", start);
    chart.addEventListener("dragstart", preventDefault);
    chart.addEventListener("contextmenu", keepStill);
    chart.addEventListener("touchmove", keepStill, { passive: false });
    chart.addEventListener("keydown", clickLine);
    window.addEventListener("click", swallowClick, true);

    function remove() {
        if (press)
            end();

        chart.removeEventListener("pointerdown", start);
        chart.removeEventListener("dragstart", preventDefault);
        chart.removeEventListener("contextmenu", keepStill);
        chart.removeEventListener("touchmove", keepStill);
        chart.removeEventListener("keydown", clickLine);
        window.removeEventListener("click", swallowClick, true);
    }

    return { remove };
}

function pointOf(event) {
    return { x: event.clientX, y: event.clientY };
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
