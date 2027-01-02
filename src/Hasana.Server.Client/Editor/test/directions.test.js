import assert from "node:assert/strict";
import { test } from "node:test";
import { directionOfName } from "../src/directions.js";

test("a name runs the way its first letter does, past the number of a task", () => {
    assert.equal(directionOfName("#4 كتابة إعلان الإطلاق"), "rtl");
    assert.equal(directionOfName("حملة Spring"), "rtl");
    assert.equal(directionOfName("#2 Sketch the banner حملة"), "ltr");
});

test("a name without a letter runs left to right", () => {
    assert.equal(directionOfName("2027"), "ltr");
});
