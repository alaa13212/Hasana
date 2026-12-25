import { coveredHeight } from "./phoneBar.js";

const PHONE = "(width < 40rem)";
/** The space kept between a box and the line it belongs to, and the sides of the window. */
const GAP_PX = 6;
const EDGE_PX = 8;
/** The least height a box takes where the line leaves it no room. */
const LEAST_PX = 96;

/** What an @ may follow beside a space, without a space between them: an opening bracket, a quote or an Arabic comma. */
const OPENING = String.raw`\p{Ps}\p{Pi}"'،؛`;
/** The most letters after a sign that still search its menu. */
const LONGEST_NAME = 50;
const LONGEST_TOOL = 30;

/** The last @ at the start of a word or / after a space, up to the cursor, with what follows it, and all before it. */
const TYPED = new RegExp(String.raw`^(?<before>.*)(?<typed>`
    + String.raw`(?<=^|[\s${OPENING}\ufffc])@(?:[^\s@\ufffc][^@\n\ufffc]{0,${LONGEST_NAME - 1}})?`
    + String.raw`|(?<=^|\s)\/(?:[^\s\/\ufffc][^\/\n\ufffc]{0,${LONGEST_TOOL - 1}})?)$`, "su");
const WORD_END = new RegExp(String.raw`[^\s${OPENING}]$`, "u");

/** The keys that move through or pick from a menu. */
const MENU_KEYS = ["ArrowDown", "ArrowUp", "Enter", "Tab"];

/** Whether a sign or a mention put after the text before would run into its last word. */
export function runsIntoWord(before) {
    return WORD_END.test(before);
}

/**
 * Tells listener what is typed after an @ or a / in a text, and shows the page's boxes where it is typed. source answers what the text is written
 * in now, which has the element dom that takes the keys, beforeCursor(), caret(length) and linkAddress().
 */
export class TypedBoxes {
    #box;
    #field;
    #source;
    #listener;
    #typed = null;
    #dismissed = null;
    #shown = null;
    #link = null;
    #picture = null;
    #following = null;
    #move = null;

    constructor(box, source, listener) {
        this.#box = box;
        this.#field = box.closest(".editor-field");
        this.#source = source;
        this.#listener = listener;
    }

    /** What is typed from the @ or the / on; null when no menu is asked for. */
    get typed() {
        return this.#typed;
    }

    /** Whether the page shows a menu for what is typed. */
    get isMenuOpen() {
        return this.#typed !== null && Boolean(this.#shown?.listId);
    }

    listen(signal) {
        this.#box.addEventListener("keydown", event => this.#press(event), { capture: true, signal });
        this.#box.addEventListener("beforeinput", event => {
            if (event.inputType === "insertParagraph")
                this.#give(event, "Enter");
        }, { capture: true, signal });
        this.#field.addEventListener("focusout", ({ relatedTarget }) => {
            if (document.hasFocus() && !this.#field.contains(relatedTarget))
                this.close();
        }, { signal });
        signal.addEventListener("abort", () => this.#following?.abort());
    }

    /** Reads the text before the cursor after the cursor moved; isChanged tells whether the text changed too. */
    read(isChanged) {
        if (this.#link !== null && (isChanged || this.#source().linkAddress() !== this.#link))
            this.#leaveLink();

        const text = this.#source().beforeCursor();
        const { before, typed } = (text === null ? null : TYPED.exec(text))?.groups ?? {};
        if (typed === undefined) {
            this.#dismissed = null;
            this.#tell(null);
        } else if (this.#dismissed === before) {
            this.#tell(null);
        } else if (isChanged || this.#typed !== null) {
            this.#tell(typed);
        }
    }

    /** Closes the menu until another sign is typed. */
    dismiss() {
        const before = this.#source().beforeCursor();
        this.#dismissed = before?.slice(0, before.length - this.#typed.length) ?? null;
        this.#tell(null);
    }

    /** Asks again for the menu of what is typed. */
    askAgain() {
        const typed = this.#typed;
        this.#typed = null;
        this.#tell(typed);
    }

    /** Shows the box of a link the person pressed. */
    pressLink(link) {
        this.#link = link.address;
        this.#listener.invokeMethodAsync("LinkPressedAsync", link);
    }

    /** Shows the box of the picture that is selected, which stays closed once the person closed it; null once none is. */
    selectPicture(picture) {
        const { size, place } = this.#picture ?? {};
        if (picture?.size !== size || picture?.place !== place)
            this.pressPicture(picture);
    }

    /** Shows the box of the picture the person pressed, also when they closed it before. */
    pressPicture(picture) {
        this.#picture = picture;
        this.#listener.invokeMethodAsync("PictureSelectedAsync", picture?.size ?? null);
        this.#move?.();
    }

    close() {
        this.#tell(null);
        this.#leaveLink();
        this.selectPicture(null);
    }

    /** Puts box at the cursor, with the keys going to its options when it is a menu; null once no box shows. */
    show(box) {
        const { dom } = this.#source();
        this.#shown = box;
        this.#following?.abort();
        this.#box.toggleAttribute("data-closes-on-escape", box !== null);
        const list = box?.listId ? { haspopup: "listbox", expanded: "true", controls: box.listId, activedescendant: box.optionId } : {};
        for (const name of ["haspopup", "expanded", "controls", "activedescendant"]) {
            if (list[name])
                dom.setAttribute(`aria-${name}`, list[name]);
            else
                dom.removeAttribute(`aria-${name}`);
        }

        const element = box && document.getElementById(box.id);
        if (!element)
            return;

        if (!element.matches(":popover-open"))
            element.showPopover();

        this.#follow(element, this.#typed?.length ?? 0);
        if (box.optionId)
            document.getElementById(box.optionId)?.scrollIntoView({ block: "nearest" });
    }

    /** Keeps element at the text length letters before the cursor while the page around it moves. */
    #follow(element, length) {
        const following = this.#following = new AbortController();
        const { signal } = following;
        const move = () => {
            if (!element.isConnected || !this.#source().dom.isConnected)
                following.abort();
            else
                place(element, this.#source().caret(length));
        };
        this.#move = move;
        const resizing = new ResizeObserver(move);
        resizing.observe(element);
        resizing.observe(this.#source().dom);
        signal.addEventListener("abort", () => {
            resizing.disconnect();
            this.#move = null;
        });
        visualViewport.addEventListener("resize", move, { signal });
        visualViewport.addEventListener("scroll", move, { signal });
        document.addEventListener("scroll", event => {
            if (!element.contains(event.target))
                move();
        }, { capture: true, passive: true, signal });
        move();
    }

    #press(event) {
        if (!this.#shown || event.isComposing)
            return;

        if (event.key === "Escape") {
            stop(event);
            if (this.#typed !== null)
                this.dismiss();

            this.#leaveLink();
            if (this.#picture !== null)
                this.#listener.invokeMethodAsync("PictureSelectedAsync", null);
        } else if (MENU_KEYS.includes(event.key) && !(event.ctrlKey || event.metaKey || event.altKey || event.shiftKey)) {
            this.#give(event, event.key);
        }
    }

    /** Gives a key to the menu when it has an option for it or is about to. */
    #give(event, key) {
        if (this.#typed === null || !(this.#shown?.optionId || this.#shown?.isBusy))
            return;

        stop(event);
        this.#listener.invokeMethodAsync("MenuKeyAsync", key);
    }

    #tell(typed) {
        if (this.#typed === typed)
            return;

        this.#typed = typed;
        this.#listener.invokeMethodAsync("TypedAsync", typed);
    }

    #leaveLink() {
        if (this.#link === null)
            return;

        this.#link = null;
        this.#listener.invokeMethodAsync("LinkPressedAsync", null);
    }
}

function stop(event) {
    event.preventDefault();
    event.stopPropagation();
}

/**
 * Puts a box under the line caret is on, or over it where there is more room; on a phone it is as wide as the screen and stands on the bar over
 * the keyboard unless it would cover the line.
 */
function place(element, caret) {
    const { offsetTop, offsetLeft, width } = visualViewport;
    const height = visualViewport.height - coveredHeight();
    const isRightToLeft = getComputedStyle(element).direction === "rtl";
    const isPhone = matchMedia(PHONE).matches;
    const below = offsetTop + height - caret.bottom - 2 * GAP_PX;
    const above = caret.top - offsetTop - 2 * GAP_PX;
    element.style.maxBlockSize = "";
    element.style.inlineSize = isPhone ? `${width}px` : "";
    const wanted = element.offsetHeight;
    const isBelow = wanted <= below || below >= above;
    const room = Math.max(LEAST_PX, isBelow ? below : above);
    if (wanted > room)
        element.style.maxBlockSize = `${room}px`;

    const size = element.getBoundingClientRect();
    const start = isRightToLeft ? caret.right - size.width : caret.left;
    const left = isPhone ? offsetLeft : Math.max(offsetLeft + EDGE_PX, Math.min(start, offsetLeft + width - size.width - EDGE_PX));
    const top = !isBelow ? caret.top - GAP_PX - size.height : isPhone ? offsetTop + height - size.height : caret.bottom + GAP_PX;
    Object.assign(element.style, { left: `${left}px`, top: `${Math.max(offsetTop, top)}px` });
}
