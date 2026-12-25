/** The room kept between the bar and the line that is written. */
const ROOM_PX = 5;

/** The bar that shows now; null for none. */
let shown = null;

/** How much of the window over the keyboard the bar that shows covers. */
export function coveredHeight() {
    return shown?.offsetHeight ?? 0;
}

/**
 * Scrolls what element is in until line, the place in the window that is written in, stands over the bar that shows, and with it the button after
 * the text where both fit in half of the window.
 */
export function keepOverBar(element, line, button) {
    if (!shown)
        return;

    const { offsetTop, height } = visualViewport;
    const end = offsetTop + height - shown.offsetHeight;
    const after = button?.getBoundingClientRect().bottom ?? 0;
    const isButtonNear = after > line.bottom && after - line.top < (end - offsetTop) / 2;
    let hidden = (isButtonNear ? after : line.bottom) + ROOM_PX - end;
    let { top } = line;
    for (const scroller of scrollersOf(element)) {
        const start = Math.max(offsetTop, scroller.getBoundingClientRect().top);
        const move = Math.ceil(Math.min(hidden, top - start - ROOM_PX));
        if (move <= 0)
            continue;

        const before = scroller.scrollTop;
        scroller.scrollTop += move;
        const moved = scroller.scrollTop - before;
        hidden -= moved;
        top -= moved;
    }
}

/** What scrolls element, from the outermost to the closest. */
function scrollersOf(element) {
    const scrollers = [];
    for (let parent = element; parent; parent = parent.parentElement) {
        const { overflowY, position } = getComputedStyle(parent);
        if (parent === document.scrollingElement || /auto|scroll/.test(overflowY))
            scrollers.unshift(parent);

        if (/fixed|sticky/.test(position))
            break;
    }

    return scrollers;
}

/** Shows the page's bar with barId over a phone's keyboard while the person writes in box; a wider screen has no such bar. onResize runs once the bar shows and when it covers more or less. */
export class PhoneBar {
    #box;
    #barId;
    #onResize;
    #bar = null;
    #showing = null;

    constructor(box, barId, onResize) {
        this.#box = box;
        this.#barId = barId;
        this.#onResize = onResize;
    }

    listen(signal) {
        const field = this.#box.closest(".editor-field");
        field.addEventListener("focusin", () => this.#update(), { signal });
        field.addEventListener("focusout", () => setTimeout(() => {
            if (document.hasFocus())
                this.#update();
        }), { signal });
        const redrawing = new MutationObserver(() => this.#update());
        redrawing.observe(field, { childList: true });
        signal.addEventListener("abort", () => {
            redrawing.disconnect();
            this.#hide();
        });
    }

    #update() {
        const bar = document.getElementById(this.#barId);
        const isWriting = [this.#box, bar].some(element => element?.contains(document.activeElement));
        if (bar !== this.#bar || !isWriting)
            this.#hide();

        if (bar && isWriting && !this.#bar)
            this.#show(bar);
    }

    #show(bar) {
        this.#bar = shown = bar;
        this.#showing = new AbortController();
        const { signal } = this.#showing;
        const move = () => {
            if (bar.isConnected)
                place(bar);
            else
                this.#hide();
        };
        const resize = () => {
            move();
            this.#onResize();
        };
        bar.showPopover();
        const resizing = new ResizeObserver(resize);
        resizing.observe(bar);
        signal.addEventListener("abort", () => resizing.disconnect());
        visualViewport.addEventListener("resize", resize, { signal });
        visualViewport.addEventListener("scroll", move, { signal });
        resize();
    }

    #hide() {
        if (!this.#bar)
            return;

        this.#showing.abort();
        if (this.#bar.isConnected)
            this.#bar.hidePopover();

        if (shown === this.#bar) {
            shown = null;
            document.documentElement.style.removeProperty("--phone-bar");
        }

        this.#bar = null;
    }
}

/** Puts bar on the keyboard, or at the bottom of the window without one, and tells the styles how far up from there the page is covered. */
function place(bar) {
    const { offsetTop, height } = visualViewport;
    const keyboard = Math.max(0, Math.round(innerHeight - height - offsetTop));
    bar.style.insetBlockEnd = `${keyboard}px`;
    document.documentElement.style.setProperty("--phone-bar", `${keyboard + bar.offsetHeight}px`);
}
