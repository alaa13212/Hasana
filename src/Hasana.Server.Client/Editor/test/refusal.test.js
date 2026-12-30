import assert from "node:assert/strict";
import { test } from "node:test";
import { goToRefusal, leaveRefusal } from "../../wwwroot/js/elements.js";

/** An element of the page that notes in `heard` when it takes focus. */
function element(heard, name, { id = "", tag = "input", place = 0, isShown = true } = {}) {
    return {
        id, place, isContentEditable: false,
        checkVisibility: () => isShown,
        closest: () => null,
        contains: other => other?.id === id && other.place === place,
        compareDocumentPosition: other => other.place > place ? 4 : 2,
        focus: () => heard.push(name),
        getBoundingClientRect: () => ({ left: 0, top: place, width: 0, height: 0 }),
        matches: selector => selector.split(", ").includes(tag),
        querySelectorAll: () => [],
        scrollIntoView: () => heard.push(`scroll to ${name}`),
    };
}

/** Goes to the first refusal of a form with these answers and refusals while `active` has the focus. */
function go(shown) {
    show(shown);
    goToRefusal("form");
}

/** Shows a form with these answers and refusals while `active` has the focus. */
function show({ answers = [], refusals = [], described = {}, active = null, classes = [], covered = [] }) {
    const form = {
        classList: { contains: name => classes.includes(name) },
        contains: other => answers.includes(other) || refusals.includes(other),
        querySelectorAll: selector => selector === "[data-refusal]" ? refusals : answers,
        querySelector: selector => Object.entries(described).find(([id]) => selector.includes(`"${id}"`))?.[1] ?? null,
    };
    globalThis.CSS = { escape: text => text };
    globalThis.Node = { DOCUMENT_POSITION_FOLLOWING: 4 };
    globalThis.document = { activeElement: active, body: {}, elementFromPoint: (_, y) => [...answers, ...refusals].find(shown => shown.place === y && !covered.includes(shown)) ?? null, getElementById: id => id === "form" ? form : answers.find(answer => answer.id === id) ?? null };
}

test("focus goes to the answer the first refusal in sight describes", () => {
    const heard = [];
    const [name, team] = [element(heard, "name", { place: 1 }), element(heard, "team", { id: "team", tag: "button", place: 3 })];
    const hidden = element(heard, "hidden", { id: "x-refusal", isShown: false });
    const refusals = [hidden, element(heard, "name refusal", { id: "name-refusal", place: 2 }), element(heard, "team refusal", { id: "team-refusal", place: 4 })];

    go({ answers: [name, team], refusals, described: { "name-refusal": name } });
    go({ answers: [name, team], refusals: refusals.slice(2) });

    assert.deepEqual(heard, ["name", "team"]);
});

test("a refusal that names no control goes to the last one before it", () => {
    const heard = [];
    const answers = [1, 2, 4].map(place => element(heard, `answer ${place}`, { place }));

    go({ answers, refusals: [element(heard, "refusal", { id: "options-refusal", place: 3 })] });

    assert.deepEqual(heard, ["answer 2"]);
});

test("the refusal of the whole form takes the focus itself", () => {
    const heard = [];
    go({ answers: [element(heard, "name")], refusals: [element(heard, "refusal", { place: 5 })] });
    assert.deepEqual(heard, ["refusal"]);
});

test("who writes elsewhere by now, or has left a form that saves by itself, keeps the focus", () => {
    const heard = [];
    const refusals = [element(heard, "refusal")];

    go({ refusals, active: element(heard, "another answer") });
    go({ refusals, active: element(heard, "a button", { tag: "button" }), classes: ["autosave"] });
    assert.deepEqual(heard, []);

    go({ refusals, active: element(heard, "a button", { tag: "button" }) });
    assert.deepEqual(heard, ["refusal"]);
});

test("a click on a blank part of the page is no way back into a form that saves by itself", () => {
    const heard = [];
    const refusals = [element(heard, "refusal")];

    go({ refusals, active: element(heard, "page", { tag: "body" }), classes: ["autosave"] });
    assert.deepEqual(heard, []);

    go({ refusals, active: element(heard, "page", { tag: "body" }) });
    assert.deepEqual(heard, ["refusal"]);
});

test("focus leaves a refusal for the submit button, or the first answer when none shows", () => {
    const heard = [];
    const name = element(heard, "name", { place: 1 });
    const submit = isShown => ({ ...element(heard, "submit", { place: 3, isShown }), matches: selector => selector.includes("button") || selector === "[type='submit']" });
    const refusal = { ...element(heard, "refusal", { place: 2 }), matches: selector => selector === "[data-refusal]" };

    show({ answers: [name, submit(true)], refusals: [refusal], active: refusal });
    leaveRefusal("form");
    show({ answers: [name, submit(false)], refusals: [refusal], active: refusal });
    leaveRefusal("form");
    assert.deepEqual(heard, ["submit", "name"]);

    show({ answers: [name, submit(true)], refusals: [refusal], active: name });
    leaveRefusal("form");
    show({ answers: [name, submit(true)], refusals: [refusal], active: element(heard, "elsewhere", { place: 9 }) });
    leaveRefusal("form");
    assert.deepEqual(heard, ["submit", "name"]);
});

test("only what is out of sight, or under something, is scrolled to", () => {
    const heard = [];
    const name = element(heard, "name", { id: "name", place: 1 });
    const refusal = element(heard, "refusal", { id: "name-refusal", place: 2 });

    go({ answers: [name], refusals: [refusal] });
    go({ answers: [name], refusals: [refusal], covered: [name] });

    assert.deepEqual(heard, ["name", "name", "scroll to name"]);
});

test("of several entries under one refusal, the first left empty takes the focus", () => {
    const heard = [];
    const entries = ["Web", "", ""].map((value, index) => ({ ...element(heard, `option ${index}`, { place: index + 1 }), value }));
    const options = { ...element(heard, "options", { id: "options", tag: "fieldset" }), querySelectorAll: () => entries };

    go({ answers: [options, ...entries], refusals: [element(heard, "refusal", { id: "options-refusal", place: 5 })] });

    assert.deepEqual(heard, ["option 1"]);
});
