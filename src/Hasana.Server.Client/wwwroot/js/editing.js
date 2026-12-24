import { describe, forget, offer } from "./files.js";
import { takeOpening } from "./page.js";
import { runsIntoWord, TypedBoxes } from "./typed.js";

/** How long the editor's script may take before the person writes in the plain text box. */
const LOAD_LIMIT_MS = 10000;
/** A text that takes longer than this to write as Markdown is written once the person pauses. */
const SLOW_MS = 16;
const PAUSE_MS = 400;

const UNAVAILABLE = "unavailable";
const WOULD_LOSE_TEXT = "wouldLoseText";

/** The editor over each text box that has one started. */
const started = new WeakMap();

/** What startEditing started over textArea. */
export function editingOf(textArea) {
    return started.get(textArea);
}

/** The formatted editor shown over textArea; undefined while the person writes in the text box itself. */
export function editorOf(textArea) {
    const editing = started.get(textArea);
    return editing?.isShown ? editing : undefined;
}

/** What editorOf answers once an editor that loads for a text the person typed is there or has failed. */
export async function editorFor(textArea) {
    await started.get(textArea)?.whenTyped();
    return editorOf(textArea);
}

/** Shows the text of textArea in its editor, which loads for the first text; does nothing without a started editor. */
export function showText(textArea) {
    started.get(textArea)?.show();
}

/**
 * Writes the Rich text of textArea in an editor that shows it formatted and keeps the Markdown in textArea. The editor's script loads once there
 * is a text or the person starts to write. listener hears why the person writes in the plain text box instead, or null once they no longer do.
 */
export function startEditing(textArea, settings, listener) {
    const editing = new Editing(textArea, settings, listener);
    started.set(textArea, editing);
    editing.start();
    return editing;
}

class Editing {
    #textArea;
    #box;
    #settings;
    #listener;
    #boxes;
    #plain;
    #editor = null;
    #loading = null;
    #leaving = new AbortController();
    #fieldsets = new MutationObserver(() => this.#editor?.refresh());
    #pause = 0;
    #isChanged = false;
    #isSlow = false;
    #isShowing = false;
    #isTyped = false;
    #isMarkdown = false;
    #reason = null;

    constructor(textArea, settings, listener) {
        this.#textArea = textArea;
        this.#box = textArea.parentElement;
        this.#settings = settings;
        this.#listener = listener;
        this.#plain = plainSource(textArea);
        this.#boxes = new TypedBoxes(this.#box, () => this.#source, listener);
    }

    get isShown() {
        return this.#editor !== null && this.#reason === null;
    }

    start() {
        const { signal } = this.#leaving;
        const textArea = this.#textArea;
        textArea.addEventListener("focus", () => this.#load(), { signal });
        textArea.form?.addEventListener("submit", () => this.#leave(), { capture: true, signal });
        for (const move of ["input", "keyup", "click"]) {
            textArea.addEventListener(move, () => {
                if (!this.isShown)
                    this.#boxes.read(move === "input");
            }, { signal });
        }

        this.#box.addEventListener("paste", event => this.#pasteFiles(event), { capture: true, signal });
        for (const move of ["dragover", "dragleave", "drop"])
            this.#box.addEventListener(move, event => this.#dropFiles(event), { capture: true, signal });

        this.#box.addEventListener("click", ({ target }) => {
            if (target.matches("img"))
                this.#boxes.pressPicture(this.#editor?.selectedPicture() ?? null);
        }, { signal });
        this.#boxes.listen(signal);
        if (this.#settings.isSentByKeys)
            this.#box.addEventListener("keydown", event => this.#sendOnKeys(event), { capture: true, signal });

        for (let fieldset = textArea.closest("fieldset"); fieldset; fieldset = fieldset.parentElement.closest("fieldset"))
            this.#fieldsets.observe(fieldset, { attributeFilter: ["disabled"] });

        if (textArea.value)
            this.show();
        else if (document.activeElement === textArea)
            this.#load();
    }

    /** Takes the text of the text box, as Markdown. */
    show() {
        clearTimeout(this.#pause);
        this.#isChanged = false;
        this.#isMarkdown = this.#textArea.value !== "";
        if (this.#editor)
            this.#present();
        else if (this.#isMarkdown)
            this.#load();
    }

    /** Waits for the editor unless the text box holds Markdown, which it takes without one. */
    whenTyped() {
        return this.#isMarkdown ? undefined : this.#load();
    }

    format(name) {
        this.#editor.focus();
        this.#editor.run(name);
        return this.flush();
    }

    /** Puts markdown in place of what is typed from the @ or the / on, and returns the text box's text. */
    replaceTyped(markdown) {
        const { typed } = this.#boxes;
        if (typed !== null)
            this.#source.replaceBefore(typed.length, markdown);

        return this.isShown ? this.flush() : this.#textArea.value;
    }

    /** Types sign at the cursor, which opens its menu, or closes the menu that is open. */
    typeSign(sign) {
        if (this.#boxes.isMenuOpen) {
            this.#boxes.dismiss();
            return this.#textArea.value;
        }

        this.#textArea.focus();
        if (this.#boxes.typed === sign) {
            this.#boxes.askAgain();
            return this.#textArea.value;
        }

        this.#source.typeSign(sign);
        if (this.isShown)
            return this.flush();

        this.#boxes.read(true);
        return this.#textArea.value;
    }

    showBox(box) {
        this.#boxes.show(box);
    }

    readLink() {
        return this.#editor.readLink();
    }

    setLink(link) {
        this.#editor.setLink(link);
        this.#editor.focus();
        return this.flush();
    }

    /** Asks again for each file that did not show. */
    refreshPictures() {
        for (const file of this.#box.querySelectorAll(".editor-file.is-missing"))
            file.dispatchEvent(new Event("refresh"));
    }

    /** Lets the person choose files, which then go into the text at the cursor. */
    pickFiles() {
        const input = document.createElement("input");
        Object.assign(input, { type: "file", multiple: true, hidden: true });
        input.addEventListener("cancel", () => input.remove());
        input.addEventListener("change", () => {
            input.remove();
            this.offerFiles([...input.files]);
        });
        this.#box.append(input);
        input.click();
    }

    /** Marks where the pictures and audio among files go in the text, which is at the cursor, and tells the page to send them all. */
    async offerFiles(files) {
        await this.#load();
        if (files.length === 0 || this.#leaving.signal.aborted)
            return;

        this.#textArea.focus();
        const keys = files.map(offer);
        if (this.isShown && this.#settings.canTakeFiles)
            this.#editor.markPlaces(keys.filter((_, index) => this.#isShownInText(files[index].name)));

        this.#tellOffered(keys);
    }

    /** Puts markdown, or nothing, where the file with key belongs, which is at the cursor when no place is marked, and returns the text box's text. */
    putFile(key, markdown) {
        if (this.isShown) {
            if (!this.#editor.fill(key, markdown) && markdown)
                this.#editor.insert(markdown);

            return this.flush();
        }

        if (markdown)
            this.#textArea.setRangeText(markdown, this.#textArea.selectionStart, this.#textArea.selectionEnd, "end");

        return this.#textArea.value;
    }

    /** Shows the selected picture in size, and returns the text box's text. */
    setPictureSize(size) {
        this.#editor.setPictureSize(size);
        this.#editor.focus();
        return this.flush();
    }

    /** Puts what was written since the last time in the text box, and returns the text box's text. */
    flush() {
        clearTimeout(this.#pause);
        if (this.#isChanged) {
            const start = performance.now();
            this.#isChanged = false;
            this.#textArea.value = this.#editor.markdown();
            this.#textArea.dispatchEvent(new Event("input", { bubbles: true }));
            this.#isSlow = performance.now() - start > SLOW_MS;
        }

        return this.#textArea.value;
    }

    remove() {
        clearTimeout(this.#pause);
        this.#leaving.abort();
        this.#fieldsets.disconnect();
        this.#editor?.destroy();
        this.#editor = null;
        started.delete(this.#textArea);
    }

    get #source() {
        return this.isShown ? this.#editor : this.#plain;
    }

    /** Takes what was written before the person goes on elsewhere. */
    #leave() {
        if (this.isShown)
            this.#editor.linkTyped();

        this.flush();
    }

    #load() {
        return this.#loading ??= this.#mount();
    }

    async #mount() {
        const textArea = this.#textArea;
        const { signal } = this.#leaving;
        const opening = takeOpening();
        this.#box.classList.toggle("is-loading", this.#isMarkdown);
        this.#box.style.minBlockSize = opening ? `${opening.height}px` : "";
        try {
            const host = textArea.nextElementSibling;
            const editor = await within(LOAD_LIMIT_MS, import("./editor.js").then(({ createEditor }) => createEditor(host, {
                ...this.#settings,
                placeholder: textArea.placeholder,
                attributes: { class: "rich-text editor-text", role: "textbox", "aria-multiline": "true", "aria-labelledby": textArea.getAttribute("aria-labelledby") },
                isEditable: () => !textArea.matches(":disabled"),
                onChange: () => this.#change(),
                onSelect: () => this.#select(),
                onLink: link => this.#boxes.pressLink(link),
                onMention: address => this.#openMention(address),
                runsIntoWord,
                keepFile: file => {
                    if (this.#settings.canTakeFiles)
                        return offer(file);

                    this.#tellOffered([offer(file)]);
                    return null;
                },
                onArrived: keys => this.#tellOffered(keys),
                readFileState: id => this.#listener.invokeMethodAsync("FileStateAsync", id),
                findItem: address => this.#listener.invokeMethodAsync("AddressPastedAsync", address),
            })), late => late.destroy());
            if (signal.aborted) {
                editor.destroy();
                return;
            }

            this.#editor = editor;
        } catch (error) {
            console.error(error);
            this.#box.style.minBlockSize = "";
            if (!signal.aborted)
                this.#explain(UNAVAILABLE);

            return;
        } finally {
            this.#box.classList.remove("is-loading");
        }

        const editor = this.#editor;
        editor.dom.textArea = textArea;
        editor.dom.addEventListener("blur", () => this.#leave(), { signal });
        const focus = textArea.focus;
        textArea.focus = options => this.isShown ? editor.focus() : focus.call(textArea, options);
        this.#present();
        this.#box.style.minBlockSize = "";
        if (opening && this.isShown)
            this.#settle(opening);
    }

    /** Scrolls the editor to where its text was read, with the cursor where the person pressed. */
    #settle({ top, point }) {
        const { dom } = this.#editor;
        scrollerOf(dom)?.scrollBy({ top: dom.getBoundingClientRect().top - top, behavior: "instant" });
        if (point && document.activeElement === dom)
            this.#editor.pointAt(point);
    }

    /** Shows the text of the text box in the editor, or the text box itself when the editor would lose some of it. */
    #present() {
        const textArea = this.#textArea;
        const text = textArea.value;
        const isLiteral = text !== "" && !this.#isMarkdown;
        const isFocused = document.activeElement === textArea || document.activeElement === this.#editor.dom;
        if (!isLiteral && !this.#editor.keeps(text)) {
            this.#explain(WOULD_LOSE_TEXT);
            if (isFocused)
                textArea.focus();

            return;
        }

        this.#isShowing = true;
        this.#editor.show(isLiteral ? "" : text);
        this.#isShowing = false;
        this.#explain(null);
        if (isFocused)
            this.#editor.focus();

        if (isLiteral)
            this.#editor.type(text, textArea.selectionStart, textArea.selectionEnd);

        this.#press();
    }

    #explain(reason) {
        this.#box.classList.toggle("is-formatted", this.#editor !== null && reason === null);
        if (this.#reason === reason)
            return;

        this.#reason = reason;
        this.#listener.invokeMethodAsync("PlainAsync", reason);
    }

    #change() {
        if (this.#isShowing)
            return;

        this.#isTyped = true;
        this.#isMarkdown = true;
        this.#isChanged = true;
        clearTimeout(this.#pause);
        if (this.#isSlow)
            this.#pause = setTimeout(() => this.flush(), PAUSE_MS);
        else
            this.flush();
    }

    #select() {
        this.#press();
        if (this.isShown && !this.#isShowing)
            this.#boxes.read(this.#isTyped);

        this.#isTyped = false;
        this.#boxes.selectPicture(this.#editor?.selectedPicture() ?? null);
    }

    /** Tells the page of files to send, or only their names in a text that takes none. */
    #tellOffered(keys) {
        const files = keys.map(describe);
        if (!this.#settings.canTakeFiles)
            keys.forEach(forget);

        this.#listener.invokeMethodAsync("FilesOfferedAsync", files);
    }

    #isShownInText(name) {
        const { pictureEndings, audioEndings } = this.#settings;
        return [...pictureEndings, ...audioEndings].some(ending => name.toLowerCase().endsWith(ending));
    }

    /** Takes files that were copied; those that come with words, as from a spreadsheet, are only a picture of the words. */
    #pasteFiles(event) {
        const { files, types } = event.clipboardData ?? { files: [], types: [] };
        if (files.length === 0 || (types.includes("text/plain") && event.clipboardData.getData("text/plain").trim()))
            return;

        event.preventDefault();
        event.stopPropagation();
        this.offerFiles([...files]);
    }

    /** Takes files dragged from the computer, and leaves what is dragged from a page or within the text to the browser. */
    #dropFiles(event) {
        const { types, files } = event.dataTransfer ?? { types: [] };
        if (!types.includes("Files") || types.includes("text/html"))
            return;

        event.preventDefault();
        event.stopPropagation();
        const isTaken = !this.#textArea.matches(":disabled");
        this.#box.classList.toggle("is-dropping", event.type === "dragover" && isTaken);
        if (event.type === "dragover")
            event.dataTransfer.dropEffect = isTaken ? "copy" : "none";

        if (event.type !== "drop" || !isTaken)
            return;

        if (this.isShown)
            this.#editor.pointAt({ x: event.clientX, y: event.clientY });

        this.offerFiles([...files]);
    }

    /** Opens the page of what a mention names in another tab, when it has one the person may open. */
    async #openMention(address) {
        const path = await this.#listener.invokeMethodAsync("MentionPressedAsync", address);
        if (path)
            window.open(path, "_blank", "noopener");
    }

    /** Marks the buttons of the bar whose format the selected text has. */
    #press() {
        for (const button of document.getElementById(this.#settings.toolbarId)?.querySelectorAll("[data-format]") ?? [])
            button.ariaPressed = String(this.isShown && this.#editor.isOn(button.dataset.format));
    }

    #sendOnKeys(event) {
        if (event.key !== "Enter" || !(event.ctrlKey || event.metaKey) || event.isComposing)
            return;

        event.preventDefault();
        event.stopPropagation();
        this.flush();
        this.#textArea.form.requestSubmit();
    }
}

/** The plain text box as what TypedBoxes reads, with the edits a menu makes. */
function plainSource(textArea) {
    return {
        dom: textArea,
        beforeCursor: () => textArea.selectionStart === textArea.selectionEnd ? textArea.value.slice(0, textArea.selectionStart) : null,
        caret: () => textArea.getBoundingClientRect(),
        linkAddress: () => null,
        replaceBefore(length, markdown) {
            const end = textArea.selectionEnd;
            const isSpaced = /^\s/.test(textArea.value.slice(end));
            textArea.setRangeText(isSpaced ? markdown.trimEnd() : markdown, end - length, end, "end");
        },
        typeSign(sign) {
            const end = textArea.selectionEnd;
            textArea.setRangeText((runsIntoWord(textArea.value.slice(0, end)) ? " " : "") + sign, end, end, "end");
        },
    };
}

/** What scrolls the page around element. */
function scrollerOf(element) {
    let scroller = element.parentElement;
    while (scroller && !(/auto|scroll/.test(getComputedStyle(scroller).overflowY) && scroller.scrollHeight > scroller.clientHeight))
        scroller = scroller.parentElement;

    return scroller ?? document.scrollingElement;
}

/** What work gives when it does so within limit milliseconds; discard takes what it gives after that. */
function within(limit, work, discard) {
    return new Promise((resolve, reject) => {
        let isLate = false;
        const timer = setTimeout(() => {
            isLate = true;
            reject(new Error("The editor took too long to load."));
        }, limit);
        work.then(result => isLate ? discard(result) : resolve(result), reject).finally(() => clearTimeout(timer));
    });
}
