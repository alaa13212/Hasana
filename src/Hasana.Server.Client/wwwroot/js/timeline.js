import { NARROW } from "./page.js";

const CHART = "[data-first-day]";
const BAR = "[data-timeline-task]";
const GRIP = "[data-timeline-grip]";
const WHOLE_BAR = "Bar";
const DRAG_CALLBACK = "OnDragged";
const MOVED = "Moved";
const DROPPED = "Dropped";
const CANCELLED = "Cancelled";
const REFUSED = "Refused";
const START_THRESHOLD_PX = 4;
const TOUCH_HOLD_MS = 200;
const EDGE_PX = 56;
const TOP_SCROLL_PX_PER_MS = 0.6;

/** The day under a point of the window on a Timeline's chart, counted from the first day of year 1, with the part of that day left of the point as its fraction. */
export function dayAt(chart, clientX) {
    return Number(chart.dataset.firstDay) + (clientX - chart.getBoundingClientRect().left) / Number(chart.dataset.dayWidth);
}

/**
 * Lets the bars of the chart that scroll holds be dragged by whole days, by their edges or as a whole, while the screen is wide enough to show panes beside
 * the page, until the returned handle's remove is called. The page draws each day a drag comes to; Escape gives the drag up.
 */
export function enableTimelineDragging(scroll, receiver) {
    const narrow = matchMedia(NARROW);
    const saving = new Set();
    let drag = null;
    let isClickSpent = false;

    function press(event) {
        const bar = event.target.closest(BAR);
        if (drag || !bar || !event.isPrimary || event.button !== 0 || narrow.matches || saving.has(bar.dataset.timelineTask))
            return;

        drag = {
            bar,
            chart: bar.closest(CHART),
            grip: event.target.closest(GRIP)?.dataset.timelineGrip ?? WHOLE_BAR,
            pointerId: event.pointerId,
            isMouse: event.pointerType === "mouse",
            fromX: event.clientX,
            fromY: event.clientY,
            x: event.clientX,
            y: event.clientY,
            days: 0,
            isUnderWay: false,
            hasMoved: false,
            isOver: false,
        };
        drag.fromDay = dayAt(drag.chart, event.clientX);
        if (!drag.isMouse)
            drag.hold = setTimeout(start, TOUCH_HOLD_MS);

        window.addEventListener("pointermove", move);
        window.addEventListener("pointerup", release);
        window.addEventListener("pointercancel", cancel);
        window.addEventListener("keydown", giveUp, true);
    }

    function start() {
        drag.isUnderWay = true;
        if (drag.bar.hasAttribute("data-timeline-fixed"))
            return;

        scroll.dataset.dragging = drag.grip;
        drag.frame = requestAnimationFrame(scrollAtEdge);
    }

    function move(event) {
        if (event.pointerId !== drag.pointerId || drag.isOver)
            return;

        if (drag.isMouse && event.buttons === 0) {
            cancel(event);
            return;
        }

        drag.x = event.clientX;
        drag.y = event.clientY;
        if (!drag.isUnderWay) {
            if (Math.hypot(drag.x - drag.fromX, drag.y - drag.fromY) < START_THRESHOLD_PX)
                return;

            if (!drag.isMouse) {
                end();
                return;
            }

            start();
        }

        follow();
    }

    /** Tells the page when the pointer has come to another day. */
    function follow() {
        if (!drag.bar.isConnected) {
            stop();
            return;
        }

        const days = Math.round(dayAt(drag.chart, drag.x) - drag.fromDay);
        if (days === drag.days)
            return;

        drag.days = days;
        if (drag.bar.hasAttribute("data-timeline-fixed")) {
            report(REFUSED);
            stop();
            return;
        }

        if (!drag.hasMoved) {
            drag.hasMoved = true;
            scroll.setPointerCapture(drag.pointerId);
        }

        report(MOVED);
    }

    /** Scrolls the chart while the pointer is held at or past the edge it is moving to, faster the further it is. */
    function scrollAtEdge(now) {
        const elapsed = now - (drag.scrolledAt ?? now);
        drag.scrolledAt = now;
        const { left } = scroll.getBoundingClientRect();
        const first = left + (parseFloat(getComputedStyle(scroll).scrollPaddingInlineStart) || 0);
        const last = left + scroll.clientWidth;
        const past = drag.x > drag.fromX ? Math.max(0, drag.x - (last - EDGE_PX)) : Math.min(0, drag.x - (first + EDGE_PX));
        if (past !== 0) {
            scroll.scrollLeft += Math.max(-1, Math.min(1, past / EDGE_PX)) * TOP_SCROLL_PX_PER_MS * elapsed;
            follow();
        }

        if (drag && !drag.isOver)
            drag.frame = requestAnimationFrame(scrollAtEdge);
    }

    async function release(event) {
        if (event.pointerId !== drag.pointerId)
            return;

        const { bar, hasMoved, isOver } = drag;
        spendClick(hasMoved || isOver);
        if (!hasMoved || isOver) {
            end();
            return;
        }

        const id = bar.dataset.timelineTask;
        saving.add(id);
        const dropped = report(DROPPED);
        end();
        try {
            await dropped;
        } finally {
            saving.delete(id);
        }
    }

    function cancel(event) {
        if (event.pointerId !== drag.pointerId)
            return;

        if (drag.hasMoved && !drag.isOver)
            report(CANCELLED);

        end();
    }

    function giveUp(event) {
        if (event.key !== "Escape" || !drag.isUnderWay || drag.isOver)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        if (drag.hasMoved)
            report(CANCELLED);

        stop();
    }

    /** Leaves the rest of the press without effect until the pointer is let go. */
    function stop() {
        drag.isOver = true;
        cancelAnimationFrame(drag.frame);
        delete scroll.dataset.dragging;
    }

    function end() {
        clearTimeout(drag.hold);
        stop();
        if (scroll.hasPointerCapture(drag.pointerId))
            scroll.releasePointerCapture(drag.pointerId);

        drag = null;
        window.removeEventListener("pointermove", move);
        window.removeEventListener("pointerup", release);
        window.removeEventListener("pointercancel", cancel);
        window.removeEventListener("keydown", giveUp, true);
    }

    function report(stage) {
        return receiver.invokeMethodAsync(DRAG_CALLBACK, {
            taskId: Number(drag.bar.dataset.timelineTask),
            grip: drag.grip,
            stage,
            days: drag.days,
            x: Math.round(drag.x),
            y: Math.round(drag.y),
        });
    }

    /** Keeps the click that ends a drag from opening the task. */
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
        if (drag?.isUnderWay && !drag.isMouse)
            event.preventDefault();
    }

    function preventDefault(event) {
        event.preventDefault();
    }

    scroll.addEventListener("pointerdown", press);
    scroll.addEventListener("dragstart", preventDefault);
    scroll.addEventListener("contextmenu", keepStill);
    scroll.addEventListener("touchmove", keepStill, { passive: false });
    window.addEventListener("click", swallowClick, true);

    function remove() {
        if (drag)
            end();

        scroll.removeEventListener("pointerdown", press);
        scroll.removeEventListener("dragstart", preventDefault);
        scroll.removeEventListener("contextmenu", keepStill);
        scroll.removeEventListener("touchmove", keepStill);
        window.removeEventListener("click", swallowClick, true);
    }

    return { remove };
}
