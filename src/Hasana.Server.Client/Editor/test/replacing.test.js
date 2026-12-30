import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { followReplacing } from "../../wwwroot/Hasana.Server.Client.lib.module.js";

const HREF = "https://hasana.example/search?q=rig&task=22";

let visits = [];
const blazor = { navigateTo: (address, options) => visits.push([address, options]) };

beforeEach(() => visits = []);

/** Clicks a link, with what the click is made with, and says whether the browser is left to follow it itself. */
async function click(isReplacing, how = {}) {
    let isLeft = true;
    const target = { closest: () => isReplacing ? { href: HREF } : null };
    followReplacing(blazor, { target, button: 0, preventDefault: () => isLeft = false, ...how });
    await new Promise(resolve => setTimeout(resolve));
    return isLeft;
}

test("a plain click on a link that replaces a step takes the place of the page in the history", async () => {
    assert.equal(await click(true), false);
    assert.deepEqual(visits, [[HREF, { replaceHistoryEntry: true, historyEntryState: "replaced" }]]);
});

test("a click that opens a new tab, and any other link, stay the browser's", async () => {
    assert.equal(await click(true, { ctrlKey: true }), true);
    assert.equal(await click(true, { metaKey: true }), true);
    assert.equal(await click(true, { shiftKey: true }), true);
    assert.equal(await click(false), true);
    assert.deepEqual(visits, []);
});
