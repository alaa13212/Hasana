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

/** The classes of an element. */
export class ClassList extends Set {
    contains(name) {
        return this.has(name);
    }

    remove(name) {
        this.delete(name);
    }

    toggle(name, isOn) {
        if (isOn)
            this.add(name);
        else
            this.delete(name);
    }
}

globalThis.HTMLTextAreaElement = TextBox;
