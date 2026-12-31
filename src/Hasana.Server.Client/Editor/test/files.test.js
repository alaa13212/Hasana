import assert from "node:assert/strict";
import { test } from "node:test";
import { take, watchDrops } from "../../wwwroot/js/files.js";
import { take as takeAgain } from "../../wwwroot/js/files.js?retry=1";

test("picked files are taken off their input, each under a key no other copy of the script gives", () => {
    const source = { files: [{ name: "hero.png", size: 5 }, { name: "plan.pdf", size: 7 }], value: "hero.png" };

    const taken = take(source);

    assert.deepEqual(taken.map(({ name, size }) => [name, size]), [["hero.png", 5], ["plan.pdf", 7]]);
    assert.equal(source.value, "");
    const again = takeAgain({ files: [{ name: "hero.png", size: 5 }], value: "hero.png" });
    assert.equal(new Set([...taken, ...again].map(({ key }) => key)).size, 3);
});

/** An element that takes files, and matches :disabled when it is. */
function area(isDisabled = false) {
    const classes = new Set();
    return Object.assign(new EventTarget(), {
        dataset: {},
        matches: () => isDisabled,
        classList: { toggle: (name, isOn) => isOn ? classes.add(name) : classes.delete(name), remove: name => classes.delete(name), contains: name => classes.has(name) },
    });
}

/** Moves a file over, or lets it go on, element of owner inside box, and answers the event. */
function drag(box, type, owner, types = ["Files"]) {
    const event = Object.assign(new Event(type, { cancelable: true }), { dataTransfer: { types, files: [{ name: "hero.png", size: 5 }] } });
    Object.defineProperty(event, "target", { value: { closest: () => owner } });
    box.dispatchEvent(event);
    return event;
}

test("a part of the page takes the files dropped on it, save on what takes its own, until it is let go", t => {
    const told = [];
    const box = area();
    t.after(() => delete globalThis.document);
    globalThis.document = { getElementById: () => box };
    const watch = watchDrops("task-pane", { invokeMethodAsync: (name, files) => told.push([name, files.map(file => file.name)]) });

    drag(box, "dragover", box);
    assert.ok(box.classList.contains("is-dropping"));
    assert.ok(!drag(box, "dragover", area()).defaultPrevented);
    assert.ok(!box.classList.contains("is-dropping"));
    drag(box, "drop", area());
    assert.ok(!drag(box, "drop", box, ["Files", "text/html"]).defaultPrevented);
    assert.deepEqual(told, []);

    assert.ok(drag(box, "drop", box).defaultPrevented);
    watch.remove();
    drag(box, "drop", box);

    assert.deepEqual(told, [["DroppedAsync", ["hero.png"]]]);
});

test("a disabled part of the page refuses the files dropped on it", t => {
    const box = area(true);
    t.after(() => delete globalThis.document);
    globalThis.document = { getElementById: () => box };
    watchDrops("comment-box", { invokeMethodAsync: () => assert.fail("told") });

    assert.equal(drag(box, "dragover", box).dataTransfer.dropEffect, "none");
    assert.ok(drag(box, "drop", box).defaultPrevented);
});
