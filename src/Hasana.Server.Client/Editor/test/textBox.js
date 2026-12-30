/** What a page can listen to and holds a text, as a text box does. */
export class TextBox extends EventTarget {
    #value = "";

    get value() {
        return this.#value;
    }

    set value(text) {
        this.#value = text;
    }
}

globalThis.HTMLTextAreaElement = TextBox;
