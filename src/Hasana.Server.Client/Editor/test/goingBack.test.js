import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { goBackTo } from "../../wwwroot/js/page.js";

const SITE = "https://hasana.example";

let backCount = 0;

beforeEach(() => {
    backCount = 0;
    globalThis.document = { baseURI: `${SITE}/` };
    globalThis.history = { back: () => backCount++ };
});

/** Opens the pages one after another in one tab, the last of them now. */
function open(...paths) {
    const entries = paths.map((path, index) => ({ url: `${SITE}${path}`, index }));
    globalThis.window = { navigation: { canGoBack: entries.length > 1, currentEntry: entries.at(-1), entries: () => entries } };
}

test("a page goes back to the one it was opened from, whatever that one's address holds besides its path", () => {
    open("/goals", "/goals/5?show=closed", "/goals/5/status-updates/new");

    assert.equal(goBackTo("/goals/5"), true);
    assert.equal(backCount, 1);
});

test("a page opened from another one, or first in its tab, does not go back", () => {
    open("/goals/5", "/inbox", "/goals/5/status-updates/new");
    assert.equal(goBackTo("/goals/5"), false);

    open("/goals/5/status-updates/new");
    assert.equal(goBackTo("/goals/5"), false);

    globalThis.window = {};
    assert.equal(goBackTo("/goals/5"), false);
    assert.equal(backCount, 0);
});
