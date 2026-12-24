import assert from "node:assert/strict";
import { mock, test } from "node:test";
import { gather } from "../../wwwroot/js/asking.js";

const LIMIT_MS = 100;

mock.method(console, "error", () => {});

test("ids asked for at once go in one call, and each gets its own answer", async () => {
    const calls = [];
    const stateOf = gather(LIMIT_MS, async ids => {
        calls.push(ids);
        return { 1: "scanning" };
    });

    assert.deepEqual(await Promise.all([stateOf(1), stateOf(2)]), ["scanning", null]);
    assert.equal(await stateOf(1), "scanning");
    assert.deepEqual(calls, [[1, 2], [1]]);
});

test("a call that fails, or never answers, tells nothing of its ids", async () => {
    assert.equal(await gather(LIMIT_MS, () => Promise.reject(new Error("offline")))(1), null);
    assert.equal(await gather(LIMIT_MS, () => { throw new Error("gone"); })(1), null);
    assert.equal(await gather(LIMIT_MS, () => new Promise(() => {}))(1), null);
});
