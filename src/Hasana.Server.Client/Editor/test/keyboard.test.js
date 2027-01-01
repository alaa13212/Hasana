import assert from "node:assert/strict";
import { test } from "node:test";
import { isAtEdge, preventKeyDefaults, watchEdge } from "../../wwwroot/js/keyboard.js";

globalThis.getComputedStyle = box => ({ direction: box.direction });

/** A box holding value with the caret at start, or with the text up to end selected. */
function boxOf(value, { start = 0, end = start, direction = "ltr", badInput = false } = {}) {
    return { value, selectionStart: start, selectionEnd: end, direction, validity: { badInput } };
}

test("the key back is free in an empty box and before the first letter only", () => {
    assert.equal(isAtEdge(boxOf(""), "ArrowLeft"), true);
    assert.equal(isAtEdge(boxOf("rig"), "ArrowLeft"), true);
    assert.equal(isAtEdge(boxOf("rig", { start: 2 }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("rig", { start: 0, end: 3 }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("عرض", { direction: "rtl" }), "ArrowRight"), true);
    assert.equal(isAtEdge(boxOf("عرض", { start: 3, direction: "rtl" }), "ArrowRight"), false);
});

test("in a text that reads against the interface the key is free after the last letter", () => {
    assert.equal(isAtEdge(boxOf("عرض", { start: 3, direction: "rtl" }), "ArrowLeft"), true);
    assert.equal(isAtEdge(boxOf("عرض", { direction: "rtl" }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("rig", { start: 3 }), "ArrowRight"), true);
});

test("a text of both directions and a number, whose caret is not known, keep the key", () => {
    assert.equal(isAtEdge(boxOf("عرض 5", { start: 5, direction: "rtl" }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("rig عرض"), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("5", { start: null }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("", { start: null, badInput: true }), "ArrowLeft"), false);
    assert.equal(isAtEdge(boxOf("", { start: null }), "ArrowLeft"), true);
});

/** What an arrow key pressed on target does: whether the browser's own action is stopped, and what the listener is told. */
function press(listenOn, target, event = {}) {
    let pressed;
    const element = { addEventListener: (_, handle) => pressed = handle, removeEventListener: () => pressed = null };
    const told = [];
    let isStopped = false;
    listenOn(element, { invokeMethodAsync: method => told.push(method) });
    pressed({ key: "ArrowLeft", target: target ?? element, preventDefault: () => isStopped = true, ...event });
    return { isStopped, told };
}

/** An element that answers to selectors holding part. */
const elementLike = (part, rest = {}) => ({ matches: selector => selector.includes(part), ...rest });

test("the key back leaves an empty box or an option, and nothing with a further key or elsewhere", () => {
    const watch = (element, listener) => watchEdge(element, "ArrowLeft", listener);
    const box = elementLike("type=text", boxOf(""));

    assert.deepEqual(press(watch, box), { isStopped: true, told: ["LeftAsync"] });
    assert.deepEqual(press(watch, elementLike("role=option")), { isStopped: true, told: ["LeftAsync"] });
    assert.deepEqual(press(watch, box, { shiftKey: true }), { isStopped: false, told: [] });
    assert.deepEqual(press(watch, box, { key: "ArrowRight" }), { isStopped: false, told: [] });
    assert.deepEqual(press(watch, elementLike("nothing")), { isStopped: false, told: [] });
});

test("a list keeps its keys from the browser but not those that step the number of a box inside it", () => {
    const prevent = element => preventKeyDefaults(element, ["ArrowLeft"]);
    const textBox = { matches: selector => selector.split(", ").includes("input") };
    const numberBox = { matches: selector => selector.split(", ").some(part => ["input", "input[type=number]"].includes(part)) };

    assert.equal(press(prevent, null).isStopped, true);
    assert.equal(press(prevent, elementLike("button")).isStopped, true);
    assert.equal(press(prevent, textBox).isStopped, true);
    assert.equal(press(prevent, numberBox).isStopped, false);
});
