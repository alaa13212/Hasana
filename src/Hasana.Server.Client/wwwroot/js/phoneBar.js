/** The bar that shows now; null for none. */
let shown = null;

/** How much of the window over the keyboard the bar that shows covers. */
export function coveredHeight() {
    return shown?.offsetHeight ?? 0;
}

/** Shows the page's bar with barId over a phone's keyboard while the person writes in box; a wider screen has no such bar. */
export class PhoneBar {
    #box;
    #barId;
    #bar = null;
    #showing = null;

    constructor(box, barId) {
        this.#box = box;
        this.#barId = barId;
    }

    listen(signal) {
        const field = this.#box.closest(".editor-field");
        field.addEventListener("focusin", () => this.#update(), { signal });
        field.addEventListener("focusout", () => setTimeout(() => {
            if (document.hasFocus())
                this.#update();
        }), { signal });
        signal.addEventListener("abort", () => this.#hide());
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
        bar.showPopover();
        const resizing = new ResizeObserver(move);
        resizing.observe(bar);
        signal.addEventListener("abort", () => resizing.disconnect());
        visualViewport.addEventListener("resize", move, { signal });
        visualViewport.addEventListener("scroll", move, { signal });
        move();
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
