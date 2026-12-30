import assert from "node:assert/strict";
import test from "node:test";
import { showMenu } from "../../wwwroot/js/elements.js";

const WIDTH = 1280;
const HEIGHT = 800;
const EDGE_PX = 8;

test("a menu over the page stands below what opened it, or above it when only that side has the room", () => {
    const below = open({ top: 100, bottom: 130 }, 400);
    assert.deepEqual([below.top, below.classes.has("is-above")], [136, false]);

    const above = open({ top: 600, bottom: 630 }, 400);
    assert.deepEqual([above.bottom, above.classes.has("is-above")], [594, true]);
});

test("a menu over the page with room on neither side is whole in the window, and moves up as it grows", () => {
    const menu = open({ top: 300, bottom: 330 }, 500);
    assert.equal(menu.bottom, HEIGHT - EDGE_PX);

    menu.grow(600);

    assert.deepEqual([menu.top, menu.bottom], [HEIGHT - EDGE_PX - 600, HEIGHT - EDGE_PX]);
});

test("a menu over the page that grows under the pointer stays where it is and scrolls, and is whole again once the pointer leaves", () => {
    const menu = open({ top: 300, bottom: 330 }, 500);
    const top = menu.top;

    menu.point(true);
    menu.grow(520);
    assert.deepEqual([menu.top, menu.maxHeight], [top, 500]);

    menu.point(false);
    assert.deepEqual([menu.bottom, menu.maxHeight], [HEIGHT - EDGE_PX, null]);
});

test("a menu over the page knows how wide what opened it is", () => {
    assert.equal(open({ top: 100, bottom: 130, left: 40, right: 340 }, 400).openerSize, "300px");
});

test("a menu over the page starts where what opened it does, from the right in Arabic, and stays in the window", () => {
    assert.equal(open({ top: 100, bottom: 130, left: 40, right: 140 }, 400).left, 40);
    assert.equal(open({ top: 100, bottom: 130, left: 600, right: 700 }, 400, "rtl").left, 440);
    assert.equal(open({ top: 100, bottom: 130, left: 1200, right: 1270 }, 400).left, WIDTH - 260 - EDGE_PX);
});

test("a menu over the page that widens as its options arrive stays whole in the window, in English and Arabic", () => {
    const english = open({ top: 100, bottom: 130, left: 1000, right: 1030 }, 400);
    assert.equal(english.left, 1000);
    english.widen(320);
    assert.deepEqual([english.left, english.right], [WIDTH - EDGE_PX - 320, WIDTH - EDGE_PX]);

    const arabic = open({ top: 100, bottom: 130, left: 250, right: 280 }, 400, "rtl");
    assert.deepEqual([arabic.left, arabic.right], [20, 280]);
    arabic.widen(320);
    assert.deepEqual([arabic.left, arabic.right], [EDGE_PX, EDGE_PX + 320]);
});

test("a menu over the page that shrinks after it was moved stands at what opened it again, in English and Arabic", () => {
    const english = open({ top: 300, bottom: 330, left: 1000, right: 1030 }, 400);
    english.widen(320);
    english.grow(500);
    assert.deepEqual([english.left, english.top], [WIDTH - EDGE_PX - 320, HEIGHT - EDGE_PX - 500]);
    english.widen(200);
    english.grow(100);
    assert.deepEqual([english.left, english.top, english.classes.has("is-above")], [1000, 336, false]);

    const arabic = open({ top: 600, bottom: 630, left: 250, right: 280 }, 400, "rtl");
    arabic.widen(320);
    assert.equal(arabic.left, EDGE_PX);
    arabic.widen(200);
    arabic.grow(100);
    assert.deepEqual([arabic.right, arabic.bottom, arabic.classes.has("is-above")], [280, 594, true]);
});

test("a menu over the page that shrinks under the pointer stands at what opened it again once the pointer leaves", () => {
    const menu = open({ top: 100, bottom: 130, left: 1000, right: 1030 }, 400);
    menu.widen(320);
    const moved = menu.left;

    menu.point(true);
    menu.widen(200);
    assert.equal(menu.left, moved);

    menu.point(false);
    assert.equal(menu.left, 1000);
});

test("a menu over the page that widens under the pointer stays where it is and is narrowed to the window until the pointer leaves", () => {
    const menu = open({ top: 100, bottom: 130, left: 1000, right: 1030 }, 400);

    menu.point(true);
    menu.widen(320);
    assert.deepEqual([menu.left, menu.maxWidth], [1000, WIDTH - EDGE_PX - 1000]);

    menu.point(false);
    assert.deepEqual([menu.right, menu.maxWidth], [WIDTH - EDGE_PX, null]);
});

test("the backdrop of a menu over the page is shown before the menu, which stands on it", () => {
    assert.deepEqual(open({ top: 100, bottom: 130 }, 400).shown, ["backdrop", "menu"]);
});

/** Shows a menu this high for an opener at this place, and says where it stands. */
function open(opener, height, direction = "ltr") {
    const classes = new Set();
    const shown = [];
    const style = { setProperty: (name, value) => style[name] = value };
    const listeners = {};
    let isPointedAt = false;
    let resize = null;
    const menu = {
        popover: "manual",
        style,
        isConnected: true,
        offsetWidth: 260,
        offsetHeight: height,
        matches: selector => selector === ":hover" && isPointedAt,
        addEventListener: (name, tell) => listeners[name] = tell,
        hasAttribute: () => false,
        showPopover: () => shown.push("menu"),
        previousElementSibling: { showPopover: () => shown.push("backdrop") },
        parentElement: { getBoundingClientRect: () => ({ left: 0, right: 100, ...opener }) },
        classList: { contains: name => classes.has(name), remove: name => classes.delete(name), toggle: (name, isOn) => isOn ? classes.add(name) : classes.delete(name) }
    };
    globalThis.window = new EventTarget();
    globalThis.document = Object.assign(new EventTarget(), { getElementById: () => menu, documentElement: { clientWidth: WIDTH, clientHeight: HEIGHT } });
    globalThis.getComputedStyle = () => ({ direction });
    globalThis.ResizeObserver = class {
        constructor(tell) {
            resize = tell;
        }

        observe() {}
    };
    showMenu("menu");
    return {
        classes,
        shown,
        openerSize: style["--opener-size"],
        get left() {
            return style.left ? parseFloat(style.left) : WIDTH - parseFloat(style.right) - menu.offsetWidth;
        },
        get right() {
            return this.left + menu.offsetWidth;
        },
        get top() {
            return style.top ? parseFloat(style.top) : HEIGHT - parseFloat(style.bottom) - menu.offsetHeight;
        },
        get bottom() {
            return this.top + menu.offsetHeight;
        },
        get maxHeight() {
            return style.maxHeight ? parseFloat(style.maxHeight) : null;
        },
        get maxWidth() {
            return style.maxWidth ? parseFloat(style.maxWidth) : null;
        },
        point(isOn) {
            isPointedAt = isOn;
            if (!isOn)
                listeners.pointerleave();
        },
        grow(size) {
            menu.offsetHeight = size;
            resize();
        },
        widen(size) {
            menu.offsetWidth = size;
            resize();
        }
    };
}
