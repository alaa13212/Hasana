import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";

const HEIGHT = 1000;

globalThis.IntersectionObserver = class {
    observe() {}

    unobserve() {}
};
globalThis.Node = { DOCUMENT_POSITION_FOLLOWING: 4 };
const { watchNearing } = await import("../../wwwroot/js/nearing.js");

let page;
let handles;

beforeEach(() => {
    handles?.forEach(handle => handle.remove());
    handles = [];
    page = new EventTarget();
    globalThis.document = { visibilityState: "hidden" };
    globalThis.addEventListener = page.addEventListener.bind(page);
    globalThis.removeEventListener = page.removeEventListener.bind(page);
    globalThis.innerHeight = HEIGHT;
    globalThis.innerWidth = HEIGHT;
});

/** An element this far down the window, watched, which notes its name each time it is told of and does more then. */
function watch(name, top, told, more = () => {}) {
    const element = {
        top,
        height: 100,
        getBoundingClientRect: () => ({ top: element.top, bottom: element.top + element.height, height: element.height, left: 0, right: HEIGHT }),
        compareDocumentPosition: other => element.top < other.top ? Node.DOCUMENT_POSITION_FOLLOWING : 0,
    };
    element.handle = watchNearing(element, {
        invokeMethodAsync: async () => {
            told.push(name);
            await more(element);
        },
    });
    handles.push(element.handle);
    return element;
}

const goFar = element => element.top = 10 * HEIGHT;

/** Waits until all that is near was told of. */
const settle = () => new Promise(resolve => setTimeout(resolve, 5));

test("what is in the window is told of before what is only near it, and what is far is not", async () => {
    const told = [];
    watch("far", 5000, told, goFar);
    watch("near", 1300, told, goFar);
    watch("second", 500, told, goFar);
    watch("first", 100, told, goFar);

    await settle();

    assert.deepEqual(told, ["first", "second", "near"]);
});

test("an element is told of again while it stays near, one time after another", async () => {
    const told = [];
    let running = 0;
    watch("rows", 500, told, async element => {
        assert.equal(++running, 1);
        await settle();
        running--;
        element.top += 500;
    });

    await new Promise(resolve => setTimeout(resolve, 100));

    assert.deepEqual(told, ["rows", "rows"]);
});

test("an element scrolled near is told of then", async () => {
    const told = [];
    const element = watch("rows", 5000, told, goFar);
    await settle();
    assert.deepEqual(told, []);

    element.top = 800;
    page.dispatchEvent(new Event("scroll"));
    await settle();

    assert.deepEqual(told, ["rows"]);
});

test("an element that is not shown is not told of", async () => {
    const told = [];
    const element = watch("rows", 5000, told, goFar);

    Object.assign(element, { top: 0, height: 0 });
    page.dispatchEvent(new Event("scroll"));
    await settle();

    assert.deepEqual(told, []);
});

test("an element no longer watched is not told of", async () => {
    const told = [];
    const element = watch("rows", 5000, told, goFar);
    await settle();

    element.handle.remove();
    element.top = 0;
    page.dispatchEvent(new Event("scroll"));
    await settle();

    assert.deepEqual(told, []);
});

test("a listener that fails is told no more and keeps no other from being told", async () => {
    const told = [];
    watch("broken", 100, told, () => Promise.reject(new Error("gone")));
    watch("rows", 500, told, goFar);

    await settle();

    assert.deepEqual(told, ["broken", "rows"]);
});

test("nothing is watched where there is no element", () => assert.equal(watchNearing(null, {}), null));
