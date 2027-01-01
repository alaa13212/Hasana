import assert from "node:assert/strict";
import { test } from "node:test";

globalThis.IntersectionObserver = class {
};
const { watchNearing } = await import("../../wwwroot/js/nearing.js");

test("nothing is watched where there is no element", () => assert.equal(watchNearing(null, {}), null));
