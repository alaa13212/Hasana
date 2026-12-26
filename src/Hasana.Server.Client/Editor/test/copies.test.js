import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";

const SOURCE = "../../wwwroot/js/copies.js";
const ANSWER = new TextEncoder().encode("{}");
let kept;
let database;
let openings = 0;
let loads = 0;

/** A request that succeeds with the value a moment later. */
function ask(transaction, answer) {
    const request = {};
    transaction.waiting++;
    queueMicrotask(() => {
        request.result = answer();
        request.onsuccess?.();
        transaction.waiting--;
        finish(transaction);
    });
    return request;
}

function finish(transaction) {
    queueMicrotask(() => transaction.waiting === 0 && !transaction.isOver && (transaction.isOver = true, transaction.oncomplete()));
}

/** The one table of the browser's database, with its index of the records that have a time. */
function openStore(transaction) {
    return {
        get: key => ask(transaction, () => kept.get(key)),
        put: record => ask(transaction, () => void kept.set(record.key, { ...record, order: kept.size + openings++ })),
        delete: key => ask(transaction, () => void kept.delete(key)),
        clear: () => ask(transaction, () => kept.clear()),
        index: () => ({
            getAllKeys: () => ask(transaction, () => [...kept.values()].filter(({ at }) => at !== undefined).sort((one, other) => one.at - other.at || one.order - other.order).map(({ key }) => key)),
        }),
    };
}

function openDatabase() {
    return {
        isClosed: false,
        transaction() {
            if (this.isClosed)
                throw new Error("The connection is closed.");

            const transaction = { waiting: 0, objectStore: () => openStore(transaction) };
            setTimeout(() => finish(transaction));
            return transaction;
        },
    };
}

beforeEach(() => {
    kept = new Map();
    globalThis.indexedDB = {
        open() {
            const request = {};
            queueMicrotask(() => {
                request.result = database = openDatabase();
                request.onsuccess();
            });
            return request;
        },
    };
});

/** The script as a page that just opened has it. */
function load() {
    return import(`${SOURCE}?load=${loads++}`);
}

test("the oldest copies go past the most that stay, and what tells of the copies never does", async () => {
    const copies = await load();
    await copies.mark("owner", "1");
    await copies.mark("answered", "today");
    for (let count = 0; count <= copies.MAX_COUNT; count++)
        await copies.keep({ key: `task-${count}`, label: "today", answer: ANSWER, owner: "1" });

    assert.equal((await copies.list()).length, copies.MAX_COUNT);
    assert.equal(await copies.findCopy("task-0"), null);
    assert.deepEqual(await copies.findCopy("task-1"), { label: "today", answer: ANSWER });
    assert.equal(await copies.find("owner"), "1");
    assert.equal(await copies.find("answered"), "today");
});

test("a copy of somebody the copies do not belong to is not kept", async () => {
    const copies = await load();
    await copies.keep({ key: "task", label: "today", answer: ANSWER, owner: "1" });
    await copies.mark("owner", "2");
    await copies.keep({ key: "task", label: "today", answer: ANSWER, owner: "1" });

    assert.deepEqual(await copies.list(), []);
});

test("a copy kept as one text by an earlier version is found like any other, and one that is broken counts as none", async () => {
    const copies = await load();
    kept.set("task", { key: "task", text: JSON.stringify({ At: "2027-03-01", Json: '{"name":"هدى"}', Version: "one" }), label: "today", at: 1 });
    kept.set("broken", { key: "broken", text: "not JSON", at: 2 });

    const { label, answer } = await copies.findCopy("task");

    assert.deepEqual(JSON.parse(label), { At: "2027-03-01", Version: "one" });
    assert.equal(new TextDecoder().decode(answer), '{"name":"هدى"}');
    assert.equal(await copies.findCopy("broken"), null);
    assert.deepEqual(await copies.list(), ["broken", "task"]);
    await copies.remove(["task"]);
    assert.equal(await copies.findCopy("task"), null);
});

test("a connection that closed is opened anew", async () => {
    const copies = await load();
    await copies.mark("owner", "1");
    database.isClosed = true;
    await assert.rejects(copies.find("owner"));

    assert.equal(await copies.find("owner"), "1");
    database.onclose();
    database.isClosed = true;
    assert.equal(await copies.find("owner"), "1");
});
