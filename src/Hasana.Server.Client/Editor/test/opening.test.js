import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

const SITE = "https://hasana.example";
const SOURCE = "../../wwwroot/js/opening.js";
const PAGE = "/projects/1?task=5";
const STATE = "SignInService/GetState";
const QUEUES = "InboxService/GetQueues";
const TASKS = "MyWorkService/GetMyTasks";
const UNANSWERED = "unanswered";
let loads = 0;
let kept;
let asked;
let answers;
let listeners;

/** The browser's database of copies, which a page leaves for the next one. */
const database = {
    transaction() {
        const transaction = {};
        const ask = value => {
            const request = { result: value };
            queueMicrotask(() => request.onsuccess?.());
            return request;
        };
        transaction.objectStore = () => ({
            get: key => ask(kept.get(key)),
            put: record => ask(void kept.set(record.key, record)),
            index: () => ({ getAllKeys: () => ask([...kept.keys()]) }),
        });
        setImmediate(() => transaction.oncomplete());
        return transaction;
    },
};

/** A socket to the server; the test opens it. */
class FakeSocket extends EventTarget {}

/** Lets everything asked for so far be answered. */
async function settle() {
    for (let turn = 0; turn < 20; turn++)
        await new Promise(resolve => setImmediate(resolve));
}

/** Opens a page of the app at the address in a browser window of its own. */
async function open(path = PAGE) {
    asked = [];
    listeners = new Map();
    globalThis.document = { baseURI: `${SITE}/` };
    globalThis.location = new URL(path, SITE);
    globalThis.window = {
        fetch: async (address, options) => {
            const route = String(address).replace(`${SITE}/api/v1/`, "");
            asked.push(route);
            options?.signal?.throwIfAborted();
            const answer = answers.get(route) ?? { result: [] };
            if (answer === UNANSWERED)
                return await new Promise((_, reject) => options.signal.addEventListener("abort", () => reject(options.signal.reason)));

            return answer instanceof Response ? answer.clone() : Response.json(answer);
        },
        WebSocket: FakeSocket,
        addEventListener: (name, listener) => listeners.set(name, listener),
        removeEventListener: name => listeners.delete(name),
    };
    await import(`${SOURCE}?load=${loads++}`);
    await settle();
}

/** Calls Hasana as the app does. */
function call(route, body = "[]", language = "en", signal = undefined) {
    return window.fetch(`${SITE}/api/v1/${route}`, { headers: { "Accept-Language": language }, body: new TextEncoder().encode(body), signal });
}

/** Ends the opening of the page, which notes what it read. */
async function endOpening() {
    mock.timers.tick(8000);
    await settle();
}

/** Opens the page once, reads on it and closes it. */
async function visit(path = PAGE, ...routes) {
    await open(path);
    for (const route of [STATE, QUEUES, ...routes])
        await call(route);

    await endOpening();
}

beforeEach(() => {
    mock.timers.reset();
    mock.timers.enable({ apis: ["setTimeout"] });
    kept = new Map([["owner", { key: "owner", text: "7" }]]);
    answers = new Map([[STATE, { result: { person: { id: 7 } } }]]);
    globalThis.indexedDB = {
        open() {
            const request = { result: database };
            queueMicrotask(() => request.onsuccess());
            return request;
        },
    };
});

test("a page opened again asks at once for what it read, and the app's reads take those answers", async () => {
    answers.set(TASKS, { result: ["early"] });
    await visit(PAGE, TASKS);

    await open();
    assert.deepEqual(asked, [STATE, QUEUES, TASKS]);

    assert.deepEqual(await (await call(TASKS)).json(), { result: ["early"] });
    assert.deepEqual((await (await call(STATE)).json()).result.person, { id: 7 });
    assert.equal(asked.length, 3);
});

test("an answer is handed over once, and only for the same question in the same language", async () => {
    await visit(PAGE, TASKS);

    await open();
    await call(TASKS, "[1]");
    await call(TASKS, "[]", "ar");
    assert.equal(asked.length, 5);
    await call(TASKS);
    assert.equal(asked.length, 5);
    await call(TASKS);
    assert.equal(asked.length, 6);
});

test("nothing of a person is asked for while somebody else or nobody is signed in", async () => {
    await visit(PAGE, TASKS);

    answers.set(STATE, { result: { person: { id: 8 } } });
    await open();
    assert.deepEqual(asked, [STATE]);

    answers.set(STATE, { result: { person: null } });
    await open();
    assert.deepEqual(asked, [STATE]);

    kept.delete("owner");
    await open();
    assert.deepEqual(asked, []);
});

test("what one person read is not noted once the copies belong to another", async () => {
    await open();
    await call(STATE);
    await call(QUEUES);
    kept.set("owner", { key: "owner", text: "8" });
    await endOpening();

    assert.deepEqual([...kept.keys()], ["owner"]);
});

test("a page not opened before asks for what the pages before it had in common", async () => {
    await visit("/", TASKS);
    await visit("/inbox", "InboxService/GetItems");

    await open("/people");

    assert.deepEqual(asked, [STATE, QUEUES]);
});

test("no answer is handed over after a change, once live updates connect or when it is old", async t => {
    await visit(PAGE, TASKS);

    await open();
    await call("TaskService/CompleteTask");
    await call(TASKS);
    assert.equal(asked.filter(route => route === TASKS).length, 2);

    await open();
    new window.WebSocket(`${SITE}/live`).dispatchEvent(new Event("open"));
    await call(TASKS);
    assert.equal(asked.filter(route => route === TASKS).length, 2);

    await open();
    const now = performance.now() + 15000;
    t.mock.method(performance, "now", () => now);
    await call(TASKS);
    assert.equal(asked.filter(route => route === TASKS).length, 2);
});

test("a read that was refused early is asked for again", async () => {
    await visit(PAGE, TASKS);
    answers.set(TASKS, new Response("", { status: 502 }));
    await open();
    answers.set(TASKS, { result: ["now"] });

    assert.deepEqual(await (await call(TASKS)).json(), { result: ["now"] });
});

test("a read that the app gives up is given up", async () => {
    await visit(PAGE, TASKS);
    await open();

    await assert.rejects(call(TASKS, "[]", "en", AbortSignal.abort()), { name: "AbortError" });

    answers.set(TASKS, UNANSWERED);
    await open();
    const leaving = new AbortController();
    const waiting = call(TASKS, "[]", "en", leaving.signal);
    leaving.abort();
    await assert.rejects(waiting, { name: "AbortError" });
});

test("a page that changed something, that a secret link opened or that the person was already using is not noted", async () => {
    await visit(PAGE, "TaskService/CompleteTask");
    assert.equal(kept.size, 1);

    await open("/invite/secret");
    await call(STATE);
    await endOpening();
    assert.equal(kept.size, 1);

    await visit(PAGE, TASKS);
    const noted = kept.get(`opening ${encodeURIComponent(PAGE)}`);
    await open();
    await call(STATE);
    await call(QUEUES);
    listeners.get("pointerdown")();
    await call("TeamService/GetTeams");
    await endOpening();
    assert.deepEqual(kept.get(`opening ${encodeURIComponent(PAGE)}`), noted);
});

test("the page's requests are its own again once it has opened", async () => {
    await open();
    const { fetch, WebSocket } = window;
    await call(STATE);
    await endOpening();

    assert.notEqual(window.fetch, fetch);
    assert.notEqual(window.WebSocket, WebSocket);
    assert.equal(window.WebSocket, FakeSocket);
    assert.equal(listeners.size, 0);
});
