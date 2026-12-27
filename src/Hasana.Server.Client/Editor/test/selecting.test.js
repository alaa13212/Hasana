import assert from "node:assert/strict";
import { test } from "node:test";
import { listen } from "../../wwwroot/js/selecting.js";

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
    listen({ invokeMethodAsync: (_, place) => asked.push(place) }).mark([ROW.id], []);
    const event = Object.assign(new Event("contextmenu", { cancelable: true }), { shiftKey, pointerType, clientX: 7, clientY: 9 });
    Object.defineProperty(event, "target", { value: target });
    window.dispatchEvent(event);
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
