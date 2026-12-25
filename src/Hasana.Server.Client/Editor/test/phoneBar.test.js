import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { keepOverBar, PhoneBar } from "../../wwwroot/js/phoneBar.js";

const BAR_HEIGHT = 50;
const WINDOW_HEIGHT = 500;
const BAR_ID = "bar";

/** What runs when the page adds or takes away a part of the field. */
let redraw;
let bar;
let leaving;

globalThis.MutationObserver = class {
    constructor(run) {
        redraw = run;
    }

    observe() {}

    disconnect() {}
};
globalThis.ResizeObserver = class {
    observe() {}

    disconnect() {}
};
globalThis.innerHeight = WINDOW_HEIGHT;
globalThis.visualViewport = Object.assign(new EventTarget(), { offsetTop: 0, height: WINDOW_HEIGHT });
globalThis.getComputedStyle = ({ overflowY = "visible", position = "static" }) => ({ overflowY, position });
globalThis.document = {
    activeElement: null,
    hasFocus: () => true,
    getElementById: () => bar,
    documentElement: { style: { setProperty() {}, removeProperty() {} } },
};

beforeEach(() => {
    leaving?.abort();
    bar = null;
    document.activeElement = null;
});

test("a bar that comes while the person writes, as when the phone is turned, shows at once and goes again", () => {
    const { field, text } = listen();
    document.activeElement = text;
    field.dispatchEvent(new Event("focusin"));

    bar = barOf();
    redraw();
    assert.equal(bar.isShown, true);

    const old = bar;
    old.isConnected = false;
    bar = null;
    redraw();
    bar = barOf();
    redraw();
    assert.equal(bar.isShown, true);
});

test("a bar that comes while the person does not write stays hidden", () => {
    listen();

    bar = barOf();
    redraw();

    assert.equal(bar.isShown, false);
});

test("the page scrolls a line that the bar covers over it, and a text box that ends over the bar does not scroll", () => {
    const page = scrollerOf(null);
    const comment = scrollerOf(page, 300);
    show();

    keepOverBar(comment, { top: 380, bottom: 400 });
    assert.deepEqual([page.scrollTop, comment.scrollTop], [0, 0]);

    page.most = 35;
    keepOverBar(comment, { top: 470, bottom: 490 });
    assert.deepEqual([page.scrollTop, comment.scrollTop], [35, 10]);
});

test("a text box never scrolls the line out at its top", () => {
    const text = scrollerOf(null, 425);
    show();

    keepOverBar(text, { top: 440, bottom: 460 });

    assert.equal(text.scrollTop, 10);
});

test("the page behind a dialog does not scroll", () => {
    const page = scrollerOf(null);
    const dialog = Object.assign(scrollerOf(page), { position: "fixed" });
    show();

    keepOverBar(dialog, { top: 470, bottom: 490 });

    assert.deepEqual([page.scrollTop, dialog.scrollTop], [0, 45]);
});

test("the button after the text comes over the bar with the line when it is near, and not when it is far", () => {
    const page = scrollerOf(null);
    show();

    keepOverBar(page, { top: 380, bottom: 400 }, { getBoundingClientRect: () => ({ bottom: 480 }) });
    assert.equal(page.scrollTop, 35);

    page.scrollTop = 0;
    keepOverBar(page, { top: 100, bottom: 120 }, { getBoundingClientRect: () => ({ bottom: 480 }) });
    assert.equal(page.scrollTop, 0);
});

test("nothing scrolls while no bar shows", () => {
    const page = scrollerOf(null);

    keepOverBar(page, { top: 470, bottom: 490 });

    assert.equal(page.scrollTop, 0);
});

/** A field with a text box, whose bar the page has not drawn yet. */
function listen() {
    const field = new EventTarget();
    const text = {};
    leaving = new AbortController();
    new PhoneBar({ closest: () => field, contains: element => element === text }, BAR_ID, () => {}).listen(leaving.signal);
    return { field, text };
}

function show() {
    const { text } = listen();
    document.activeElement = text;
    bar = barOf();
    redraw();
}

function barOf() {
    return {
        isShown: false,
        isConnected: true,
        offsetHeight: BAR_HEIGHT,
        style: {},
        contains: () => false,
        showPopover() {
            this.isShown = true;
        },
        hidePopover() {
            this.isShown = false;
        },
    };
}

/** An element that starts at start in the window and scrolls at most as far as most says. */
function scrollerOf(parentElement, start = 0) {
    let top = 0;
    return {
        parentElement,
        overflowY: "auto",
        most: Infinity,
        getBoundingClientRect: () => ({ top: start }),
        get scrollTop() {
            return top;
        },
        set scrollTop(value) {
            top = Math.min(value, this.most);
        },
    };
}
