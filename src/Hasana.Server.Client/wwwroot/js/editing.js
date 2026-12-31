import { gather, within } from "./asking.js";
import { INTERLUDE } from "./elements.js";
import { describe, forget, offer } from "./files.js";
import { LEAVING, takeOpening } from "./page.js";
import { keepOverBar, PhoneBar } from "./phoneBar.js";
import { replaceText } from "./plainText.js";
import { TableTools } from "./tableTools.js";
import { runsIntoWord, TypedBoxes } from "./typed.js";

/** How long the editor's script may take before the person writes in the plain text box; shorter than OFFER_LIMIT in EditorFiles.razor. */
const LOAD_LIMIT_MS = 10000;
/** How long the page may take to tell where files stand before they show as if nothing were known of them. */
const STATE_LIMIT_MS = 5000;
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

/**
 * Writes the Rich text of textArea in an editor that shows it formatted and keeps the Markdown in textArea. The editor's script loads once there
 * is a text or the person starts to write, and it shows each text the page puts in textArea later. listener hears why
 * the person writes in the plain text box instead, or null once they no longer do.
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
    #field;
    #settings;
    #listener;
    #boxes;
    #tableTools;
    #phoneBar;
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
    /** Puts a text in the text box without showing it in the editor. */
    #write;
    #isLeavingOut = false;
    /** The keys of files that were given a place in the editor. */
    #placed = new Set();
    #reason = null;

    constructor(textArea, settings, listener) {
        this.#textArea = textArea;
        this.#box = textArea.parentElement;
        this.#field = textArea.closest(".editor-field");
        this.#settings = settings;
        this.#listener = listener;
        this.#plain = plainSource(textArea);
        this.#boxes = new TypedBoxes(this.#box, () => this.#source, listener);
        this.#tableTools = new TableTools(settings.tableToolsId, listener);
        this.#phoneBar = new PhoneBar(this.#box, settings.phoneBarId, () => this.#keepInSight());
    }

    get isShown() {
        return this.#editor !== null && this.#reason === null;
    }

    start() {
        const { signal } = this.#leaving;
        const textArea = this.#textArea;
        this.#followPage();
        textArea.addEventListener("focus", () => this.#load(), { signal });
        textArea.form?.addEventListener("submit", () => this.#leave(), { capture: true, signal });
        for (const move of ["input", "keyup", "click"]) {
            textArea.addEventListener(move, () => {
                if (this.isShown)
                    return;

                if (move === "input") {
                    this.#box.classList.add("is-settled");
                    this.#box.classList.remove("is-loading");
                }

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
        this.#phoneBar.listen(signal);
        if (this.#settings.isSentByKeys)
            this.#box.addEventListener("keydown", event => this.#sendOnKeys(event), { capture: true, signal });

        if (this.#settings.isLeftByKeys)
            this.#listenForLeaving(signal);

        for (let fieldset = textArea.closest("fieldset"); fieldset; fieldset = fieldset.parentElement.closest("fieldset"))
            this.#fieldsets.observe(fieldset, { attributeFilter: ["disabled"] });

        if (textArea.value) {
            this.#take();
            this.#show();
        } else if (document.activeElement === textArea) {
            this.#load();
        }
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

    /** The HTML that a page shows for markdown; null when the editor would lose some of it. */
    html(markdown) {
        return this.#editor.html(markdown);
    }

    /** Asks again for each file that did not show. */
    refreshFiles() {
        for (const file of this.#box.querySelectorAll(".editor-file.is-missing"))
            file.dispatchEvent(new Event("refresh"));
    }

    /** Lets the person choose files, which then go into the text at the cursor. */
    pickFiles() {
        const input = document.createElement("input");
        const { isForPicturesOnly, pictureEndings } = this.#settings;
        Object.assign(input, { type: "file", multiple: true, hidden: true, accept: isForPicturesOnly ? pictureEndings.join() : "" });
        input.addEventListener("cancel", () => input.remove());
        input.addEventListener("change", () => {
            input.remove();
            this.offerFiles([...input.files]);
        });
        this.#box.append(input);
        input.click();
    }

    /** Tells the page that files are coming, and offers them as offerExpected does. */
    async offerFiles(files) {
        if (files.length === 0)
            return;

        this.#listener.invokeMethodAsync("FilesComingAsync");
        await this.offerExpected(files);
    }

    /**
     * Gives the text the focus, marks where the pictures and audio among files, which the page knows are coming, go in it, which is at the cursor,
     * once the editor has loaded or failed, and tells the page to send them all; whether it did, which it does not once the text left the page
     * or when claim, asked just before, answers that they went elsewhere meanwhile.
     */
    async offerExpected(files, claim = () => true) {
        this.#textArea.focus();
        try {
            await this.#load();
        } catch (error) {
            console.error(error);
        }

        if (this.#leaving.signal.aborted || !claim())
            return false;

        const keys = files.map(offer);
        try {
            this.#markPlaces(files, keys);
        } catch (error) {
            console.error(error);
        }

        this.#tellOffered(keys);
        return true;
    }

    /**
     * Puts markdown, or nothing, where the file with key belongs, and returns the text box's text: at the cursor when it never had a place, and
     * nowhere when the person took its place away.
     */
    putFile(key, markdown) {
        forget(key);
        const wasPlaced = this.#placed.delete(key);
        if (this.isShown) {
            if (!this.#editor.fill(key, markdown) && markdown && !wasPlaced)
                this.#editor.insert(markdown);

            return this.flush();
        }

        if (markdown)
            replaceText(this.#textArea, markdown, this.#textArea.selectionStart, this.#textArea.selectionEnd);

        return this.#textArea.value;
    }

    /** Takes the file at address out of the text, and returns the text box's text. */
    removeFile(address) {
        this.#editor.removeFile(address);
        return this.flush();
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
            this.#write(this.#editor.markdown());
            this.#textArea.dispatchEvent(new Event("input", { bubbles: true }));
            this.#isSlow = performance.now() - start > SLOW_MS;
        }

        return this.#textArea.value;
    }

    remove() {
        clearTimeout(this.#pause);
        this.#leaving.abort();
        this.#fieldsets.disconnect();
        this.#tableTools.remove();
        this.#editor?.destroy();
        this.#editor = null;
        delete this.#textArea.value;
        started.delete(this.#textArea);
    }

    get #source() {
        return this.isShown ? this.#editor : this.#plain;
    }

    /** Takes each other text the page puts in the text box, and shows it before the person can do anything more. */
    #followPage() {
        const textArea = this.#textArea;
        const { get, set } = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, "value");
        this.#write = text => set.call(textArea, text);
        Object.defineProperty(textArea, "value", {
            configurable: true,
            get: () => get.call(textArea),
            set: text => {
                const before = textArea.value;
                this.#write(text);
                if (textArea.value === before)
                    return;

                this.#take();
                queueMicrotask(() => this.#show());
            },
        });
    }

    /** Takes the text of the text box, as Markdown, in place of what was written in the editor. */
    #take() {
        clearTimeout(this.#pause);
        this.#isChanged = false;
        this.#isMarkdown = this.#textArea.value !== "";
    }

    /** Shows the text of the text box in the editor, or hides its Markdown until the editor is there. */
    #show() {
        if (this.#editor) {
            this.#present();
            return;
        }

        const isAwaited = this.#isMarkdown && !this.#leaving.signal.aborted;
        if (isAwaited)
            this.#load();

        this.#box.classList.toggle("is-loading", isAwaited && this.#reason === null);
    }

    /**
     * Tells the page once focus went from the text and its bar to elsewhere in the page, but not to a dialog that gives it back, and has Escape and
     * Ctrl+Enter take it away. What was written is in the text box before the page is told, or closes.
     */
    #listenForLeaving(signal) {
        const press = event => this.#leaveOnKeys(event);
        this.#box.addEventListener("keydown", press, { capture: true, signal });
        this.#field.addEventListener("keydown", press, { signal });
        this.#field.addEventListener("focusout", ({ relatedTarget }) => {
            if (!document.hasFocus() || this.#field.contains(relatedTarget) || relatedTarget?.closest(INTERLUDE))
                return;

            setTimeout(() => {
                if (signal.aborted || this.#field.contains(document.activeElement))
                    return;

                this.#leave();
                this.#listener.invokeMethodAsync("LeftAsync");
            });
        }, { signal });
        for (const leaving of ["pagehide", LEAVING])
            window.addEventListener(leaving, () => this.#leave(), { signal });
    }

    #leaveOnKeys(event) {
        const isLeaving = event.key === "Escape" || (event.key === "Enter" && (event.ctrlKey || event.metaKey));
        if (!isLeaving || event.defaultPrevented || event.isComposing)
            return;

        event.preventDefault();
        event.stopPropagation();
        document.activeElement.blur();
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
                onScroll: () => this.#keepInSight(),
                keepFile: offer,
                onArrived: keys => {
                    this.#notePlaced(keys);
                    this.#tellOffered(keys);
                },
                onLeftOut: () => this.#tellLeftOut(),
                readFileState: gather(STATE_LIMIT_MS, ids => this.#listener.invokeMethodAsync("FileStatesAsync", ids)),
                findItem: address => this.#listener.invokeMethodAsync("AddressPastedAsync", address),
            })), late => late.destroy());
            if (signal.aborted) {
                editor.destroy();
                return;
            }

            this.#editor = editor;
        } catch (error) {
            console.error(error);
            if (!signal.aborted)
                this.#explain(UNAVAILABLE);

            return;
        } finally {
            this.#box.classList.remove("is-loading");
        }

        const editor = this.#editor;
        editor.dom.textArea = textArea;
        editor.dom.addEventListener("blur", event => event.relatedTarget?.closest(INTERLUDE) ? this.flush() : this.#leave(), { signal });
        const focus = textArea.focus;
        textArea.focus = options => this.isShown ? editor.focus() : focus.call(textArea, options);
        this.#present();
        if (this.isShown && document.activeElement === editor.dom)
            editor.goToEnd();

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
        this.#box.classList.add("is-settled");
        if (this.#reason === reason)
            return;

        this.#reason = reason;
        this.#tableTools.show(null);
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
        this.#tableTools.show(this.isShown ? this.#editor.table() : null);
    }

    /** Tells the page of files to send, or only their names in a text that takes none. */
    #tellOffered(keys) {
        const files = keys.map(describe);
        if (!this.#settings.canTakeFiles)
            keys.forEach(forget);

        this.#listener.invokeMethodAsync("FilesOfferedAsync", files);
    }

    /** Tells the page once, after the text box has what is being pasted, that some of its pictures or files did not go in. */
    #tellLeftOut() {
        if (this.#isLeavingOut)
            return;

        this.#isLeavingOut = true;
        setTimeout(() => {
            this.#isLeavingOut = false;
            if (this.#leaving.signal.aborted)
                return;

            this.flush();
            this.#listener.invokeMethodAsync("FilesLeftOutAsync");
        });
    }

    /** Marks where the pictures and audio among files, kept under keys, go in the editor, if it takes them. */
    #markPlaces(files, keys) {
        if (!this.isShown || !this.#settings.canTakeFiles)
            return;

        const placed = keys.filter((_, index) => this.#editor.showsFile(files[index].name));
        this.#notePlaced(placed);
        this.#editor.markPlaces(placed);
    }

    #notePlaced(keys) {
        keys.forEach(key => this.#placed.add(key));
    }

    /** Takes files that were copied without words. */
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

    /** Keeps the cursor over the bar on a phone's keyboard. */
    #keepInSight() {
        if (this.isShown)
            keepOverBar(this.#editor.dom, this.#editor.caret(0), this.#textArea.form?.querySelector("[type=submit]"));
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
            replaceText(textArea, isSpaced ? markdown.trimEnd() : markdown, end - length, end);
        },
        typeSign(sign) {
            const end = textArea.selectionEnd;
            replaceText(textArea, (runsIntoWord(textArea.value.slice(0, end)) ? " " : "") + sign, end, end);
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
