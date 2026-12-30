import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { goToPlace } from "../../wwwroot/js/page.js";

let onStep = null;
let isOffered = true;
const moves = [];

globalThis.history = { state: null, replaceState: state => history.state = state, go: steps => moves.push(steps) };
globalThis.window = { addEventListener: (_, heard) => onStep = heard, dispatchEvent: () => isOffered };
await import("../../wwwroot/js/history.js");

beforeEach(() => {
    isOffered = true;
    moves.length = 0;
});

/** The state Blazor reads after a step to an entry with this one, and whether it hears of the step. */
function step(state) {
    let isHeard = true;
    onStep({ state, stopImmediatePropagation: () => isHeard = false });
    return [state?.userState, isHeard];
}

test("the first page of a tab has a place in the history", () => {
    assert.deepEqual(history.state, { _index: 0 });
});

test("a step says which place it leads to, unless the page there keeps a state of its own", () => {
    assert.deepEqual(step({ _index: 2 }), ["step:2", true]);
    assert.deepEqual(step({ _index: 3, userState: "replaced" }), ["step:3", true]);
    assert.deepEqual(step({ _index: 4, userState: "step:9" }), ["step:4", true]);
    assert.deepEqual(step({ _index: 5, userState: "to-provider" }), ["to-provider", true]);
    assert.deepEqual(step(null), [undefined, true]);
});

test("a step that is kept from Blazor stays as it is", () => {
    isOffered = false;
    assert.deepEqual(step({ _index: 2 }), [undefined, false]);
});

test("a page goes to another place by the steps between, and nowhere for its own", () => {
    history.state = { _index: 5 };

    assert.equal(goToPlace(3), true);
    assert.equal(goToPlace(5), false);
    assert.deepEqual(moves, [-2]);
});
