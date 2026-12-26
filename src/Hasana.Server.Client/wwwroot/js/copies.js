/** The copies of what a person read that this device keeps, by key in the browser's own database. */
const DATABASE = "hasana-copies";
const STORE = "copies";
const BY_TIME = "at";
const OWNER = "owner";

/** How many copies stay before the oldest go. */
export const MAX_COUNT = 400;

let opening = null;

/** The text marked under the key; null for none. */
export async function find(key) {
    const kept = await run("readonly", store => store.get(key));
    return kept?.text ?? null;
}

/** The label and the answer of the copy under the key; null for none. */
export async function findCopy(key) {
    const kept = await run("readonly", store => store.get(key));
    if (!kept)
        return null;

    return kept.answer ? { label: kept.label, answer: kept.answer } : splitText(kept.text);
}

/** The label of the copy under each key; null for none. */
export async function labels(keys) {
    const requests = await run("readonly", store => ({ result: keys.map(key => store.get(key)) }));
    return requests.map(request => request.result?.label ?? null);
}

/** Keeps a copy of the owner's under its key while the copies belong to that owner, and drops the oldest past the most that stay. */
export async function keep({ key, label, answer, owner }) {
    await run("readwrite", store => {
        const held = store.get(OWNER);
        held.onsuccess = () => {
            if (held.result?.text === owner)
                store.put({ key, label, answer, at: Date.now() });
        };
        return null;
    });
    const keys = await list();
    if (keys.length > MAX_COUNT)
        await remove(keys.slice(MAX_COUNT));
}

/** Keeps a text about the copies under the key, which is no copy itself. */
export function mark(key, text) {
    return run("readwrite", store => store.put({ key, text }));
}

/** The key of every copy, newest first. */
export async function list() {
    const keys = await run("readonly", store => store.index(BY_TIME).getAllKeys());
    return keys.reverse();
}

export function remove(keys) {
    return run("readwrite", store => {
        keys.forEach(key => store.delete(key));
        return null;
    });
}

export function clear() {
    return run("readwrite", store => store.clear());
}

/** The label and the answer of a copy kept as one text, as earlier versions of this script did. */
function splitText(text) {
    try {
        const { At, Version, Json } = JSON.parse(text);
        return { label: JSON.stringify({ At, Version }), answer: new TextEncoder().encode(Json) };
    } catch {
        return null;
    }
}

/** Does the work on the copies and answers what its request found, once the browser has stored it. */
async function run(mode, work) {
    const transaction = begin(await open(), mode);
    return await new Promise((resolve, reject) => {
        const request = work(transaction.objectStore(STORE));
        transaction.oncomplete = () => resolve(request?.result ?? null);
        transaction.onabort = transaction.onerror = () => reject(transaction.error);
    });
}

/** A transaction on the copies; a database that takes none any more is opened anew next time. */
function begin(database, mode) {
    try {
        return database.transaction(STORE, mode);
    } catch (error) {
        opening = null;
        throw error;
    }
}

function open() {
    return opening ??= new Promise((resolve, reject) => {
        const request = indexedDB.open(DATABASE, 1);
        request.onupgradeneeded = () => request.result.createObjectStore(STORE, { keyPath: "key" }).createIndex(BY_TIME, BY_TIME);
        request.onsuccess = () => {
            request.result.onclose = () => opening = null;
            resolve(request.result);
        };
        request.onerror = () => {
            opening = null;
            reject(request.error);
        };
    });
}
