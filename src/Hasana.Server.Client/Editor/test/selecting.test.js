import assert from "node:assert/strict";
import { test } from "node:test";
import { listen, listenForMenus } from "../../wwwroot/js/selecting.js";

const ROW = { id: "task-1", parentElement: null };

/** An element in the row that stands inside whatever answers to these parts of a selector, or outside every row when it has none. */
function elementIn(parts, row = ROW) {
    const element = { id: "", parentElement: row, closest: selector => parts.some(part => selector.split(", ").includes(part)) ? element : null, matches: selector => parts.some(part => selector.split(", ").includes(part)), clicks: 0 };
    element.click = () => element.clicks++;
    ROW.contains = other => other.parentElement === ROW;
    return element;
}

/** What a right click on the target asks for, and whether the browser's own menu stays shut. */
function rightClick(target, { shiftKey = false, pointerType = "mouse", beneath = [] } = {}) {
    const asked = [];
    globalThis.window = new EventTarget();
    globalThis.document = { querySelectorAll: () => [], elementsFromPoint: () => [target, ...beneath] };
    Object.defineProperty(globalThis, "navigator", { value: { platform: "Win32" }, configurable: true });
    const listener = listen({ invokeMethodAsync: (_, place) => asked.push(place) });
    listener.mark([ROW.id], []);
    const event = Object.assign(new Event("contextmenu", { cancelable: true }), { shiftKey, pointerType, clientX: 7, clientY: 9 });
    Object.defineProperty(event, "target", { value: target });
    window.dispatchEvent(event);
    listener.remove();
    return { asked, isShut: event.defaultPrevented };
}

test("a right click in a row, or on its name, asks for the row's menu at the pointer", () => {
    const menu = { asked: [{ elementId: "task-1", left: 7, top: 9 }], isShut: true };
    assert.deepEqual(rightClick(elementIn([])), menu);
    assert.deepEqual(rightClick(elementIn(["a", ".row-link"])), menu);
});

test("the browser keeps its menu on a link or field of a row, outside rows, for a finger and with Shift", () => {
    const browsers = { asked: [], isShut: false };
    assert.deepEqual(rightClick(elementIn(["a"])), browsers);
    assert.deepEqual(rightClick(elementIn(["input"])), browsers);
    assert.deepEqual(rightClick(elementIn([], null)), browsers);
    assert.deepEqual(rightClick(elementIn([]), { pointerType: "touch" }), browsers);
    assert.deepEqual(rightClick(elementIn([]), { shiftKey: true }), browsers);
});

test("a right click beside an open row menu goes to the row under it, or closes the menu", () => {
    const backdrop = elementIn([".row-menu > [data-menu-backdrop]"], null);
    assert.equal(rightClick(backdrop, { beneath: [elementIn([])] }).asked.length, 1);
    assert.equal(backdrop.clicks, 0);
    assert.deepEqual(rightClick(backdrop, { beneath: [elementIn([], null)] }), { asked: [], isShut: true });
    assert.equal(backdrop.clicks, 1);
});

/** Sends the window an event of a finger on the target; whether the page kept it from the browser. */
function touch(type, target, clientY = 9) {
    const event = Object.assign(new Event(type, { cancelable: true }), { pointerType: "touch", isPrimary: true, clientX: 7, clientY });
    Object.defineProperty(event, "target", { value: target });
    window.dispatchEvent(event);
    return event.defaultPrevented;
}

/** Listens for the menu of the row, with timers that the test moves on; what was asked for. */
function listenToFinger(t) {
    t.mock.timers.enable({ apis: ["setTimeout"] });
    const asked = [];
    globalThis.window = new EventTarget();
    globalThis.document = { querySelectorAll: () => [] };
    const listener = listen({ invokeMethodAsync: (_, place) => asked.push(place) });
    listener.mark([ROW.id], []);
    t.after(() => listener.remove());
    return asked;
}

test("a finger that rests on a row asks for its menu, and lifting it opens nothing", t => {
    const asked = listenToFinger(t);
    const name = elementIn(["a", ".row-link"]);
    touch("pointerdown", name);
    t.mock.timers.tick(499);
    assert.deepEqual(asked, []);
    t.mock.timers.tick(1);
    assert.deepEqual(asked, [{ elementId: "task-1", left: 7, top: 9 }]);
    touch("pointerup", name);
    assert.equal(touch("click", name), true);
    assert.equal(touch("click", name), false);
});

test("a finger that rests on a card asks for its menu once it lifts in place, and none once it drags the card", t => {
    const asked = listenToFinger(t);
    const card = elementIn(["[data-drop-list] [data-drag-id]"]);
    card.querySelector = () => null;
    touch("pointerdown", card);
    t.mock.timers.tick(500);
    assert.equal(touch("contextmenu", card), true);
    assert.deepEqual(asked, []);
    touch("pointerup", card);
    assert.deepEqual(asked, [{ elementId: "task-1", left: 7, top: 9 }]);
    assert.equal(touch("click", card), true);

    touch("pointerdown", card);
    t.mock.timers.tick(500);
    touch("pointermove", card, 30);
    touch("pointerup", card, 30);
    assert.equal(asked.length, 1);
});

test("a finger that taps, moves, scrolls or rests on the like button asks for no menu", t => {
    const asked = listenToFinger(t);
    const row = elementIn([]);
    for (const [type, clientY] of [["pointerup", 9], ["pointermove", 30], ["scroll", 9], ["pointercancel", 9]]) {
        touch("pointerdown", row);
        touch(type, row, clientY);
        t.mock.timers.tick(1000);
    }

    touch("pointerdown", elementIn([".like"]));
    t.mock.timers.tick(1000);
    assert.deepEqual(asked, []);
});

test("a right click on a task of a page without rows to select tells which task it is, and none outside what the page names", () => {
    const task = { id: "timeline-task-7", dataset: { opensTask: "7" }, parentElement: null, contains: () => true, matches: () => false };
    task.closest = selector => ["[data-opens-task]", "[id]"].includes(selector) ? task : null;
    const askWithin = id => {
        const asked = [];
        globalThis.window = new EventTarget();
        globalThis.document = { getElementById: named => named === "timeline-scroll" ? { contains: element => element === task } : null };
        const listener = listenForMenus({ invokeMethodAsync: (_, place) => asked.push(place) }, [id]);
        const event = Object.assign(new Event("contextmenu", { cancelable: true }), { shiftKey: false, pointerType: "mouse", clientX: 7, clientY: 9 });
        Object.defineProperty(event, "target", { value: task });
        window.dispatchEvent(event);
        listener.remove();
        return { asked, isShut: event.defaultPrevented };
    };

    assert.deepEqual(askWithin("timeline-scroll"), { asked: [{ elementId: "timeline-task-7", taskId: 7, left: 7, top: 9 }], isShut: true });
    assert.deepEqual(askWithin("home"), { asked: [], isShut: false });
});

test("the row of a goal or a portfolio, which opens no task, asks for its menu by its element id", () => {
    const row = { id: "goal-12" };
    const name = { closest: selector => selector === "[data-item-menus]" ? { id: "goal-menus" } : selector === "li[id], tr[id]:not(.is-nested)" ? row : null };
    const asked = [];
    globalThis.window = new EventTarget();
    globalThis.document = { getElementById: () => ({ contains: element => element === row }) };
    const listener = listenForMenus({ invokeMethodAsync: (_, place) => asked.push(place) }, ["goal-menus"]);
    const event = Object.assign(new Event("contextmenu", { cancelable: true }), { shiftKey: false, pointerType: "mouse", clientX: 7, clientY: 9 });
    Object.defineProperty(event, "target", { value: name });

    window.dispatchEvent(event);
    listener.remove();

    assert.deepEqual(asked, [{ elementId: "goal-12", taskId: null, left: 7, top: 9 }]);
});
