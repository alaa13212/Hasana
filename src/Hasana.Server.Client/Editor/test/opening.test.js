import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { scrollToOpening } from "../../wwwroot/js/elements.js";

const HEIGHT = 500;

let observers;

beforeEach(() => {
    observers = [];
    globalThis.document = new EventTarget();
    globalThis.ResizeObserver = class {
        constructor(told) {
            this.told = told;
            this.elements = [];
            observers.push(this);
        }

        observe(element) {
            this.elements.push(element);
        }

        disconnect() {
            this.elements = [];
        }
    };
    globalThis.MutationObserver = class {
        disconnect() {}

        observe() {}
    };
});

/** A box that scrolls weeks of these heights and opens on the one at a place. */
function show(heights, place) {
    const box = Object.assign(new EventTarget(), { scrollTop: 0, clientTop: 0, clientHeight: HEIGHT, dataset: { opensOn: "opening" }, getBoundingClientRect: () => ({ top: 0 }) });
    box.children = heights.map((height, at) => ({
        height,
        isConnected: true,
        getBoundingClientRect: () => ({ top: box.children.slice(0, at).reduce((sum, week) => sum + week.height, 0) - box.scrollTop }),
        get previousElementSibling() {
            return box.children[at - 1];
        },
    }));
    Object.defineProperty(box, "scrollHeight", { get: () => box.children.reduce((sum, week) => sum + week.height, 0) });
    box.scrollTo = ({ top }) => box.scrollTop = Math.min(top, box.scrollHeight - HEIGHT);
    document.getElementById = id => id === "opening" ? box.children[place] : box;
    scrollToOpening("box");
    return box;
}

function grow(week, height) {
    week.height = height;
    observers.filter(observer => observer.elements.includes(week)).forEach(observer => observer.told());
}

test("a week opened at the top stays there while the ones before it grow", () => {
    const box = show([1000, 800, 600], 1);
    assert.equal(box.scrollTop, 1000);

    grow(box.children[0], 1400);

    assert.equal(box.scrollTop, 1400);
});

for (const act of ["wheel", "touchstart", "pointerdown", "keydown"]) {
    test(`a week no longer stays at the top after a ${act}`, () => {
        const box = show([1000, 800, 600], 1);

        document.dispatchEvent(new Event(act));
        grow(box.children[0], 1400);

        assert.equal(box.scrollTop, 1000);
    });
}

test("a week no longer stays at the top once the box is scrolled without any act, as a screen reader does", () => {
    const box = show([1000, 800, 600], 1);

    box.scrollTop = 1200;
    box.dispatchEvent(new Event("scroll"));
    grow(box.children[1], 1400);

    assert.equal(box.scrollTop, 1200);
});

test("a week stays at the top through the scrolls that opening it and a changed height bring", () => {
    const box = show([1000, 800, 600], 1);
    box.dispatchEvent(new Event("scroll"));

    box.children[0].height = 1200;
    box.scrollTop = 1100;
    box.dispatchEvent(new Event("scroll"));
    grow(box.children[0], 1400);

    assert.equal(box.scrollTop, 1400);
});

test("a week that has gone holds nothing in its place", () => {
    const box = show([1000, 800, 600], 1);

    box.children[1].isConnected = false;
    grow(box.children[0], 1400);
    box.children[1].isConnected = true;
    grow(box.children[0], 1600);

    assert.equal(box.scrollTop, 1000);
});
