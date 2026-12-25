import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { isAllowed, turn, watch } from "../../wwwroot/js/offline.js";

class FakeControl {
    dataset = {};
    attributes = new Map();

    /** A control whose nearest marked place is allowed, or one that is off. */
    constructor(isAllowed) {
        this.isAllowed = isAllowed;
    }

    matches(selector) {
        return selector === "select" ? false : this.isAllowed;
    }

    closest(selector) {
        return selector.startsWith("button") ? this : null;
    }

    getAttribute(name) {
        return this.attributes.get(name) ?? null;
    }

    setAttribute(name, value) {
        this.attributes.set(name, value);
    }

    removeAttribute(name) {
        this.attributes.delete(name);
    }

    set title(value) {
        this.attributes.set("title", value);
    }
}

const REASON = "There is no connection";
let marked;
let told;
let handlers;
let errors;

function send(name, target) {
    const event = { type: name, target, cancelable: true, isStopped: false, isPrevented: false };
    event.stopImmediatePropagation = () => event.isStopped = true;
    event.preventDefault = () => event.isPrevented = true;
    for (const handler of handlers.get(name) ?? [])
        handler(event);

    return event;
}

beforeEach(() => {
    marked = [];
    told = [];
    handlers = new Map();
    errors = null;
    globalThis.Element = FakeControl;
    globalThis.document = {
        documentElement: { toggleAttribute: (name, isOn) => marked.push([name, isOn]) },
        querySelectorAll: () => [],
        getElementById: () => errors,
        addEventListener() {},
        removeEventListener() {},
    };
    globalThis.window = {
        addEventListener: (name, handler) => handlers.set(name, [...handlers.get(name) ?? [], handler]),
        removeEventListener: (name, handler) => handlers.set(name, (handlers.get(name) ?? []).filter(kept => kept !== handler)),
    };
    Object.defineProperty(globalThis, "navigator", { value: {}, configurable: true });
    turn(null);
});

function start() {
    return watch({ invokeMethodAsync: name => Promise.resolve(told.push(name)) });
}

test("with a connection every control works", () => {
    const watching = start();
    const event = send("click", new FakeControl(false));
    watching.remove();

    assert.equal(event.isStopped, false);
    assert.deepEqual(told, []);
});

test("without one a control is off and the person is told why", () => {
    const watching = start();
    turn(REASON);
    const event = send("click", new FakeControl(false));
    assert.deepEqual(marked.at(-1), ["data-offline", true]);
    watching.remove();

    assert.equal(event.isStopped && event.isPrevented, true);
    assert.deepEqual(told, ["BlockedAsync"]);
});

test("what works without a connection stays on", () => {
    const watching = start();
    turn(REASON);
    const event = send("click", new FakeControl(true));
    watching.remove();

    assert.equal(event.isStopped, false);
    assert.equal(isAllowed(new FakeControl(true)), true);
});

test("a control that is off says so once reached, and no longer once the connection is back", () => {
    const watching = start();
    const control = new FakeControl(false);
    control.setAttribute("title", "Complete");
    document.querySelectorAll = () => control.dataset.off === undefined ? [] : [control];
    turn(REASON);
    send("focusin", control);
    assert.equal(control.getAttribute("aria-disabled"), "true");
    assert.equal(control.getAttribute("title"), REASON);

    turn(null);
    watching.remove();

    assert.equal(control.getAttribute("aria-disabled"), null);
    assert.equal(control.getAttribute("title"), "Complete");
});

test("the browser's network coming or going is told", () => {
    const watching = start();
    send("offline");
    send("online");
    watching.remove();
    send("online");

    assert.deepEqual(told, ["NetworkChangedAsync", "NetworkChangedAsync"]);
});

test("a version left waiting by the browser is asked to take over", async context => {
    context.mock.timers.enable({ apis: ["setTimeout"] });
    const asked = [];
    const registration = { waiting: { postMessage: message => asked.push(message.ask) }, addEventListener() {} };
    const serviceWorker = { register: async () => registration, ready: Promise.resolve(), addEventListener() {}, removeEventListener() {} };
    Object.defineProperty(globalThis, "navigator", { value: { serviceWorker }, configurable: true });

    const watching = start();
    await new Promise(resolve => setImmediate(resolve));
    context.mock.timers.tick(1000);
    watching.remove();

    assert.deepEqual(asked, ["take over"]);
});

test("an error met without a connection goes once it is back, and one from before stays", () => {
    const style = { display: "", removeProperty: name => style[name] = "" };
    errors = { style };
    turn(REASON);
    style.display = "block";
    turn(null);
    assert.equal(style.display, "");

    style.display = "block";
    turn(REASON);
    turn(null);

    assert.equal(style.display, "block");
});
