import assert from "node:assert/strict";
import { test } from "node:test";
import { take } from "../../wwwroot/js/files.js";
import { take as takeAgain } from "../../wwwroot/js/files.js?retry=1";

test("picked files are taken off their input, each under a key no other copy of the script gives", () => {
    const source = { files: [{ name: "hero.png", size: 5 }, { name: "plan.pdf", size: 7 }], value: "hero.png" };

    const taken = take(source);

    assert.deepEqual(taken.map(({ name, size }) => [name, size]), [["hero.png", 5], ["plan.pdf", 7]]);
    assert.equal(source.value, "");
    const again = takeAgain({ files: [{ name: "hero.png", size: 5 }], value: "hero.png" });
    assert.equal(new Set([...taken, ...again].map(({ key }) => key)).size, 3);
});
