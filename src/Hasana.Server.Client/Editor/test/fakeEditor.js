import { registerHooks } from "node:module";
import { ClassList, TextBox } from "./textBox.js";

/** Stands for editor.js, whose editors come from globalThis.makeEditor. */
const EDITOR = "export const createEditor = (host, settings) => globalThis.makeEditor(settings);";

registerHooks({
    resolve: (specifier, context, next) => specifier === "./editor.js"
        ? { url: `data:text/javascript,${encodeURIComponent(EDITOR)}`, shortCircuit: true }
        : next(specifier, context),
});

globalThis.MutationObserver = class {
    disconnect() {}

    observe() {}
};
globalThis.window = new EventTarget();
globalThis.document = { getElementById: () => null, activeElement: null };

class FakeElement extends TextBox {
    classList = new ClassList();

    closest(selector) {
        return selector === ".editor-field" ? new FakeElement() : null;
    }

    getAttribute() {
        return null;
    }

    focus() {}
}

/** A text box holding value, in a box of its own. */
export function textBoxWith(value) {
    return Object.assign(new FakeElement(), { parentElement: new FakeElement(), value });
}
